using ELearning.Domain.Common;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Questions;
using ELearning.UnitTests.TestHelpers;

namespace ELearning.UnitTests.Exams;

/// <summary>Bốc câu không trùng nhóm biến thể (docs/02-nghiep-vu.md mục 4.8, D-106).</summary>
public class VariantGroupDrawTests
{
    private static readonly DateTime Now = new(2026, 12, 25, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Admin = Guid.NewGuid();
    private static readonly Guid X = Guid.NewGuid();
    private static readonly Guid Y = Guid.NewGuid();
    private static readonly Guid Z = Guid.NewGuid();

    /// <summary>Lớp thường như entity: hai câu không nhóm là hai đối tượng khác nhau.</summary>
    private sealed class Item(Guid? group)
    {
        public Guid? Group { get; } = group;
    }

    /// <summary>AC-31: bốc lần lượt sẽ có lúc lấy mất nhóm X mà chỗ thứ hai cần.</summary>
    [Fact]
    public void A_demand_never_takes_the_only_group_another_demand_can_use()
    {
        DrawDemand<Item>[] demands = [new([new(X), new(Y)], 1), new([new(X)], 1)];

        for (var seed = 0; seed < 1_000; seed++)
        {
            var picked = VariantGroupDraw.Pick(demands, i => i.Group, new HashSet<Guid>(), new Random(seed));

            picked[0].Should().ContainSingle().Which.Group.Should().Be(Y);
            picked[1].Should().ContainSingle().Which.Group.Should().Be(X);
        }
    }

    /// <summary>So với lời giải vét cạn trên nhiều bài nhỏ, kể cả bài không xếp đủ.</summary>
    [Fact]
    public void Picks_as_many_questions_as_an_exhaustive_search()
    {
        var random = new Random(20261225);
        for (var round = 0; round < 500; round++)
        {
            var groups = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
            var blocked = groups.Where(_ => random.Next(6) == 0).ToHashSet();
            var demands = Enumerable.Range(0, random.Next(1, 4))
                .Select(_ => new DrawDemand<Item>(
                    Enumerable.Range(0, random.Next(0, 6)).Select(_ => new Item(random.Next(4) == 0 ? null : groups[random.Next(5)])).ToList(),
                    random.Next(1, 4)))
                .ToArray();

            var picked = VariantGroupDraw.Pick(demands, i => i.Group, blocked, random);

            var all = picked.SelectMany(p => p).ToList();
            all.Should().HaveCount(Best(demands, blocked));
            all.Distinct(ReferenceEqualityComparer.Instance).Should().HaveCount(all.Count);
            all.Where(i => i.Group is not null).Select(i => i.Group!.Value).Should().OnlyHaveUniqueItems().And.NotIntersectWith(blocked);
            for (var d = 0; d < demands.Length; d++)
            {
                picked[d].Should().HaveCountLessThanOrEqualTo(demands[d].Count);
                picked[d].Should().OnlyContain(i => demands[d].Candidates.Any(c => ReferenceEquals(c, i)));
            }
        }
    }

    [Fact]
    public void A_group_with_many_questions_is_not_picked_more_often_than_a_single_question()
    {
        var alone = new Item(null);
        DrawDemand<Item>[] demands = [new([alone, .. Enumerable.Range(0, 9).Select(_ => new Item(X))], 1)];
        var random = new Random(1);

        var times = Enumerable.Range(0, 2_000).Count(_ => ReferenceEquals(
            VariantGroupDraw.Pick(demands, i => i.Group, new HashSet<Guid>(), random)[0][0], alone));

        times.Should().BeInRange(850, 1_150);
    }

    /// <summary>AC-30: ba quy tắc chồng nhóm và một câu cố định, vừa đủ câu khác nhóm.</summary>
    [Fact]
    public void Attempts_get_distinct_groups_and_the_full_score_when_rules_overlap()
    {
        var version = Version();
        version.AddQuestion(NewQuestion(Z), 2m, Now);
        AddRule(version, 2, 1m, X, X, Y, null, null, Z);
        AddRule(version, 1, 1.5m, X, X, Z);
        AddRule(version, 1, 0.5m, Y, null, X);
        version.PoolVariantShortage().Should().Be(0);
        var seen = new HashSet<string>();

        for (var seed = 0; seed < 1_000; seed++)
        {
            var drawn = version.DrawQuestions(new Random(seed));

            drawn.Should().HaveCount(5);
            drawn.Sum(q => q.Score).Should().Be(6m).And.Be(version.EffectiveMaxScore);
            drawn.Select(q => q.VariantGroupId).OfType<Guid>().Should().OnlyHaveUniqueItems();
            seen.Add(string.Join('|', drawn.Select(q => q.SourceQuestionId).Order()));
        }

        seen.Should().HaveCountGreaterThan(5, "vẫn bốc ngẫu nhiên");
    }

    /// <summary>AC-33: thiếu ở một quy tắc.</summary>
    [Fact]
    public void Publishing_reports_the_rule_that_lacks_distinct_groups()
    {
        var (exam, version) = NewExam();
        version.AddQuestion(NewQuestion(Z), 1m, Now);
        var rule = AddRule(version, 4, 1m, X, X, X, Y, Z);
        AddRule(version, 1, 1m, null, null);

        var issues = version.ValidateForPublish(exam, hasAssignments: true, Now);

        var issue = issues.Should().ContainSingle().Which;
        issue.Code.Should().Be("POOL_VARIANT_SHORTAGE");
        issue.Field.Should().Be($"poolRules[{rule.Id}]");
        issue.Message.Should().Contain("cần bốc 4 câu").And.Contain("chỉ có 2 câu").And.Contain("thiếu 2 câu");
        version.DistinctVariantCount(rule.Id).Should().Be(2);
        version.PoolVariantShortage().Should().Be(2);
    }

    /// <summary>AC-33: từng quy tắc đủ mà cả đề thiếu.</summary>
    [Fact]
    public void Publishing_reports_one_issue_when_only_the_whole_exam_lacks_groups()
    {
        var (exam, version) = NewExam();
        AddRule(version, 2, 1m, X, Y, X);
        AddRule(version, 1, 1m, X, Y);

        var issues = version.ValidateForPublish(exam, hasAssignments: true, Now);

        var issue = issues.Should().ContainSingle().Which;
        (issue.Code, issue.Field).Should().Be(("POOL_VARIANT_SHORTAGE", "poolRules"));
        issue.Message.Should().Contain("cần 3 câu").And.Contain("xếp được 2 câu").And.Contain("thiếu 1 câu");
    }

    [Fact]
    public void Too_few_candidates_are_still_reported_as_before()
    {
        var (exam, version) = NewExam();
        AddRule(version, 3, 1m, X, X);

        version.ValidateForPublish(exam, hasAssignments: true, Now).Should().ContainSingle().Which.Code.Should().Be("POOL_TOO_SMALL");
        version.Invoking(v => v.DrawQuestions(new Random(1))).Should().Throw<DomainException>();
        version.DrawQuestions(new Random(1), allowPartial: true).Should().HaveCount(2);
    }

    /// <summary>AC-34: đề phát hành từ trước không đủ nhóm thì vẫn đủ câu, và chỉ trùng nhóm ở phần thiếu.</summary>
    [Fact]
    public void Attempts_are_always_full_even_when_groups_run_out()
    {
        var version = Version();
        version.AddQuestion(NewQuestion(X), 1m, Now);
        AddRule(version, 3, 1m, X, X, Y, Y, null);

        for (var seed = 0; seed < 200; seed++)
        {
            var drawn = version.DrawQuestions(new Random(seed));

            drawn.Should().HaveCount(4);
            drawn.Select(q => q.SourceQuestionId).Should().OnlyHaveUniqueItems();
            drawn.Skip(1).Count(q => q.VariantGroupId is null).Should().Be(1);
            drawn.Skip(1).Count(q => q.VariantGroupId == Y).Should().BeGreaterThanOrEqualTo(1);
        }
    }

    /// <summary>AC-37.</summary>
    [Fact]
    public void Copies_and_text_revisions_keep_the_group()
    {
        var version = Version();
        version.AddQuestion(NewQuestion(X), 1m, Now);
        var revised = Publish(version).ReviseText(2, new Dictionary<Guid, QuestionText>(), Admin, Now);
        revised.Questions.Should().ContainSingle().Which.VariantGroupId.Should().Be(X);

        var withPool = Version();
        withPool.AddQuestion(NewQuestion(Z), 1m, Now);
        AddRule(withPool, 1, 1m, X, null);
        withPool.CopyAsDraft(Guid.NewGuid(), 1, Admin, Now).Questions.Select(q => q.VariantGroupId).Should().Equal(Z, X, null);
    }

    /// <summary>AC-35, AC-36: gắn nhóm sau đó không đổi bản chụp; chỉ "Làm mới" mới lấy lại.</summary>
    [Fact]
    public void Groups_are_snapshotted_until_the_rule_is_refreshed()
    {
        var version = Version();
        var (anchor, a, b) = (NewQuestion(null), NewQuestion(null), NewQuestion(null));
        version.AddQuestion(anchor, 1m, Now);
        var rule = version.AddPoolRule(new PoolRuleCriteria([], [], [], null), 2, 1m, [a, b], Now);
        SetGroup(a, X);
        SetGroup(anchor, X);

        version.PoolVariantShortage().Should().Be(0);
        version.RefreshPoolRule(rule.Id, [a, b], Now, new Dictionary<Guid, Guid?> { [anchor.Id] = X });

        version.FixedVariantGroups().Should().BeEquivalentTo([X]);
        version.PoolVariantShortage().Should().Be(1);
    }

    private static int Best(DrawDemand<Item>[] demands, HashSet<Guid> blocked)
    {
        // Mỗi chỗ cần n câu tách thành n chỗ cần một câu, rồi thử mọi cách
        var seats = demands.SelectMany(d => Enumerable.Repeat(d.Candidates, d.Count)).ToArray();
        int Fill(int seat, HashSet<object> used)
        {
            if (seat == seats.Length)
            {
                return 0;
            }

            var best = Fill(seat + 1, used);
            foreach (var key in seats[seat].Where(c => c.Group is not { } g || !blocked.Contains(g))
                         .Select(object (c) => c.Group is { } g ? g : c).Distinct().Where(k => !used.Contains(k)))
            {
                best = Math.Max(best, 1 + Fill(seat + 1, [.. used, key]));
            }

            return best;
        }

        return Fill(0, []);
    }

    private static ExamVersion Publish(ExamVersion version)
    {
        version.Publish(Admin, Now);
        return version;
    }

    private static ExamVersion Version() => NewExam().Version;

    private static (Exam Exam, ExamVersion Version) NewExam()
    {
        var exam = Exam.Create(
            "EX-1",
            new ExamDetails("Đề thử", null, null, null, null, 1, AccessMode.Public, RetakeScoringPolicy.Highest),
            new VersionSettings(60, 50m, ScoreVisibility.Immediate, ReviewPolicy.Never),
            Admin,
            Now);
        return (exam, exam.Versions.Single());
    }

    private static ExamPoolRule AddRule(ExamVersion version, int count, decimal score, params Guid?[] groups) =>
        version.AddPoolRule(new PoolRuleCriteria([], [], [], null), count, score, groups.Select(NewQuestion).ToList(), Now);

    private static Question NewQuestion(Guid? group)
    {
        var question = Question.Create(
            $"Q-{Guid.NewGuid():N}",
            new QuestionData(null, "2 + 2 = ?", ContentFormat.Plain, QuestionType.FillIn, AnswerDataType.Number, 4, 0, false, false, null, [], []),
            Admin,
            Now).WithId();
        SetGroup(question, group);
        return question;
    }

    /// <summary>Nhóm chỉ được ghi thẳng vào database để không đổi RowVersion, nên entity không có hàm gán.</summary>
    private static void SetGroup(Question question, Guid? group) =>
        typeof(Question).GetProperty(nameof(Question.VariantGroupId))!.SetValue(question, group);
}
