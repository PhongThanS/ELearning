using ELearning.Domain.Common;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Questions;
using ELearning.UnitTests.TestHelpers;

namespace ELearning.UnitTests.Exams;

public class ExamDomainTests
{
    private static readonly DateTime Now = new(2026, 9, 29, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Admin = Guid.NewGuid();

    [Fact]
    public void New_exam_is_draft_with_version_one()
    {
        var exam = NewExam();

        exam.Status.Should().Be(ExamStatus.Draft);
        exam.Versions.Should().ContainSingle().Which.Should().Match<ExamVersion>(v => v.VersionNumber == 1 && v.IsDraft);
    }

    [Fact]
    public void Publish_validation_lists_every_issue()
    {
        var exam = NewExam(maxAttempts: 3, accessMode: AccessMode.Assigned);
        var version = CreateVersion(exam, new VersionSettings(60, null, ScoreVisibility.AfterExamEnd, ReviewPolicy.AfterSubmit));

        var codes = version.ValidateForPublish(exam, hasAssignments: false, Now).Select(i => i.Code).ToList();

        codes.Should().Contain(["NO_QUESTIONS", "END_AT_REQUIRED", "REVIEW_AFTER_SUBMIT_WITH_RETAKES", "NO_ASSIGNMENTS"]);
    }

    [Fact]
    public void Publish_rejects_end_date_in_the_past()
    {
        var exam = NewExam(endAt: Now.AddMinutes(-1));
        var version = exam.Versions.Single();
        version.AddQuestion(NumberQuestion(), 1m, Now);

        version.ValidateForPublish(exam, hasAssignments: true, Now).Select(i => i.Code).Should().Contain("END_AT_IN_PAST");
    }

    [Fact]
    public void Student_close_time_prefers_direct_row_then_latest_class_and_never_passes_end_at()
    {
        var exam = NewExam(accessMode: AccessMode.Assigned, endAt: Now.AddHours(10));

        exam.CloseAtFor(Now.AddHours(1), [Now.AddHours(3)]).Should().Be(Now.AddHours(1));
        exam.CloseAtFor(null, [Now.AddHours(3), Now.AddHours(5)]).Should().Be(Now.AddHours(5));
        exam.CloseAtFor(null, [Now.AddHours(3), null]).Should().Be(Now.AddHours(10));
        exam.CloseAtFor(null, []).Should().Be(Now.AddHours(10));
        exam.CloseAtFor(Now.AddHours(20), []).Should().Be(Now.AddHours(10));
        NewExam(accessMode: AccessMode.Public, endAt: Now.AddHours(10)).CloseAtFor(Now.AddHours(1), []).Should().Be(Now.AddHours(10));
        NewExam(accessMode: AccessMode.Assigned).CloseAtFor(null, [Now.AddHours(3), null]).Should().BeNull();
    }

    [Fact]
    public void Last_close_time_is_the_latest_row_and_missing_when_a_row_never_closes()
    {
        var limited = NewExam(accessMode: AccessMode.Assigned, endAt: Now.AddHours(10));
        var unlimited = NewExam(accessMode: AccessMode.Assigned);

        limited.LastCloseAt([Now.AddHours(1), Now.AddHours(2)]).Should().Be(Now.AddHours(2));
        limited.LastCloseAt([Now.AddHours(1), null]).Should().Be(Now.AddHours(10));
        unlimited.LastCloseAt([Now.AddHours(1), Now.AddHours(2)]).Should().Be(Now.AddHours(2));
        unlimited.LastCloseAt([Now.AddHours(1), null]).Should().BeNull();
    }

    [Fact]
    public void Draft_version_text_is_not_revised_into_another_draft()
    {
        var version = NewExam().Versions.Single();

        var revise = () => version.ReviseText(2, new Dictionary<Guid, QuestionText>(), Admin, Now);

        revise.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public void Valid_version_publishes_and_becomes_immutable()
    {
        var exam = NewExam();
        var version = exam.Versions.Single();
        version.AddQuestion(NumberQuestion(), 2m, Now);
        version.AddQuestion(NumberQuestion(), 1m, Now);

        version.ValidateForPublish(exam, hasAssignments: true, Now).Should().BeEmpty();
        version.Publish(Admin, Now);
        exam.MarkPublished(Admin, Now);

        version.QuestionCount.Should().Be(2);
        version.MaxScore.Should().Be(3m);
        exam.Status.Should().Be(ExamStatus.Published);
        var modify = () => version.AddQuestion(NumberQuestion(), 1m, Now);
        modify.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCodes.VersionImmutable);
        var settings = () => version.UpdateSettings(version.Settings with { DurationMinutes = 10 });
        settings.Should().Throw<DomainException>();
    }

    [Fact]
    public void Snapshot_is_independent_from_the_bank_question()
    {
        var source = NumberQuestion();
        var version = NewExam().Versions.Single();
        var snapshot = version.AddQuestion(source, 1m, Now)!;

        source.Update(source.ToData() with { Content = "Nội dung đã sửa", CorrectAnswerNumber = 99 }, Admin, Now);

        snapshot.Content.Should().Be("2 + 2 = ?");
        snapshot.CorrectAnswerNumber.Should().Be(4);
        snapshot.SourceQuestionId.Should().Be(source.Id);
    }

    [Fact]
    public void Adding_the_same_bank_question_twice_is_ignored()
    {
        var source = NumberQuestion();
        var version = NewExam().Versions.Single();

        version.AddQuestion(source, 1m, Now).Should().NotBeNull();
        version.AddQuestion(source, 1m, Now).Should().BeNull();
        version.Questions.Should().ContainSingle();
    }

    [Fact]
    public void Reorder_requires_the_complete_list()
    {
        var version = NewExam().Versions.Single();
        var a = version.AddQuestion(NumberQuestion(), 1m, Now)!.WithId();
        var b = version.AddQuestion(NumberQuestion(), 1m, Now)!.WithId();

        var partial = () => version.Reorder([a.Id]);
        partial.Should().Throw<DomainException>();

        version.Reorder([b.Id, a.Id]);
        b.QuestionOrder.Should().Be(1);
        a.QuestionOrder.Should().Be(2);
    }

    [Fact]
    public void Copy_as_draft_duplicates_settings_and_questions()
    {
        var exam = NewExam();
        var v1 = exam.Versions.Single();
        v1.AddQuestion(NumberQuestion(), 3m, Now);
        v1.Publish(Admin, Now);

        var v2 = v1.CopyAsDraft(exam.Id, 2, Admin, Now);

        v2.IsDraft.Should().BeTrue();
        v2.Settings.Should().Be(v1.Settings);
        v2.Questions.Should().ContainSingle().Which.Score.Should().Be(3m);
        v2.Questions.Single().Should().NotBeSameAs(v1.Questions.Single());
    }

    [Fact]
    public void Exam_status_transitions_are_enforced()
    {
        var exam = NewExam();

        var closeDraft = () => exam.Close(Admin, Now);
        closeDraft.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCodes.InvalidStateTransition);

        exam.MarkPublished(Admin, Now);
        exam.Close(Admin, Now);
        exam.Status.Should().Be(ExamStatus.Closed);
        exam.Reopen(Admin, Now);
        exam.Status.Should().Be(ExamStatus.Published);
        var changeCode = () => exam.ChangeCode("NEW");
        changeCode.Should().Throw<DomainException>();
    }

    [Fact]
    public void Assignments_are_replaced_as_a_set()
    {
        var exam = NewExam();
        var g1 = Guid.NewGuid();
        var g2 = Guid.NewGuid();
        var u1 = Guid.NewGuid();

        exam.SetAssignments([g1, g2], [u1], Admin, Now).Should().BeTrue();
        exam.SetAssignments([g2], [u1], Admin, Now).Should().BeTrue();
        exam.SetAssignments([g2], [u1], Admin, Now).Should().BeFalse();

        exam.Assignments.Select(a => a.GroupId ?? a.UserId).Should().BeEquivalentTo(new Guid?[] { g2, u1 });
    }

    [Theory]
    [InlineData(0.01, true)]
    [InlineData(0.2, true)]
    [InlineData(100, true)]
    [InlineData(0, false)]
    [InlineData(-0.2, false)]
    [InlineData(0.005, false)]
    [InlineData(0.125, false)]
    [InlineData(100.01, false)]
    public void Exam_score_allows_two_decimals_up_to_one_hundred(double score, bool valid) =>
        ExamScore.IsValid((decimal)score).Should().Be(valid);

    [Fact]
    public void Missing_score_is_one_publish_issue_with_the_positions_shown_in_the_builder()
    {
        var exam = NewExam();
        var version = exam.Versions.Single();
        var first = version.AddQuestion(NumberQuestion(), 1m, Now)!.WithId();
        version.AddQuestion(NumberQuestion(), 0.2m, Now)!.WithId();
        version.AddQuestion(NumberQuestion(), null, Now)!.WithId();
        version.RemoveQuestion(first.Id);

        var issues = version.ValidateForPublish(exam, hasAssignments: true, Now);

        version.MissingScorePositions().Should().Equal([2], "số thứ tự tính lại sau khi xóa câu đầu");
        issues.Should().ContainSingle().Which.Code.Should().Be("SCORE_MISSING");
    }

    [Fact]
    public void All_scores_missing_does_not_also_report_a_zero_total()
    {
        var exam = NewExam();
        var version = exam.Versions.Single();
        version.AddQuestion(NumberQuestion(), null, Now)!.WithId();

        version.ValidateForPublish(exam, hasAssignments: true, Now).Select(i => i.Code).Should().Equal("SCORE_MISSING");
    }

    [Fact]
    public void Set_scores_changes_nothing_when_one_value_is_invalid()
    {
        var version = NewExam().Versions.Single();
        var a = version.AddQuestion(NumberQuestion(), 1m, Now)!.WithId();
        var b = version.AddQuestion(NumberQuestion(), 1m, Now)!.WithId();
        var none = new Dictionary<Guid, decimal>();

        var invalid = () => version.SetScores(new Dictionary<Guid, decimal> { [a.Id] = 0.5m, [b.Id] = 0m }, none);
        var unknown = () => version.SetScores(new Dictionary<Guid, decimal> { [a.Id] = 0.5m, [Guid.NewGuid()] = 1m }, none);

        invalid.Should().Throw<DomainException>();
        unknown.Should().Throw<DomainException>();
        (a.Score, b.Score).Should().Be((1m, 1m));
    }

    /// <summary>Trước đây tổng điểm của đề vẫn cộng tự luận bốc từ pool dù phiên bản NONE không chấm, học viên không thể đạt đủ.</summary>
    [Theory]
    [InlineData(EssayGradingMode.None, 1)]
    [InlineData(EssayGradingMode.Manual, 5)]
    public void Essay_pool_counts_in_the_total_only_when_graded_by_hand(EssayGradingMode mode, double total)
    {
        var version = CreateVersion(
            NewExam(), new VersionSettings(60, 50m, ScoreVisibility.Immediate, ReviewPolicy.Never, EssayGradingMode: mode));
        version.AddQuestion(NumberQuestion(), 1m, Now)!.WithId();

        version.AddPoolRule(new PoolRuleCriteria([], [], [], QuestionType.Essay), 2, 2m, [], Now);

        version.EffectiveMaxScore.Should().Be((decimal)total);
    }

    /// <summary>D-93: đề luyện giữ cách chấm tự luận đã chọn, đổi loại đề qua lại không tự về NONE.</summary>
    [Theory]
    [InlineData(EssayGradingMode.None)]
    [InlineData(EssayGradingMode.Manual)]
    public void Practice_exam_keeps_the_essay_grading_mode_when_created_and_when_the_kind_changes(EssayGradingMode mode)
    {
        var details = new ExamDetails(
            "Đề luyện", null, null, null, null, 1, AccessMode.Public, RetakeScoringPolicy.Highest, Kind: ExamKind.Practice);
        var settings = new VersionSettings(0, null, ScoreVisibility.Immediate, ReviewPolicy.AfterSubmit, EssayGradingMode: mode);

        var exam = Exam.Create("EX-L", details, settings, Admin, Now);
        var version = exam.Versions.Single();
        version.EssayGradingMode.Should().Be(mode);

        exam.UpdateDetails(details with { Kind = ExamKind.Graded }, Admin, Now);
        version.EssayGradingMode.Should().Be(mode);
        exam.UpdateDetails(details, Admin, Now);
        version.EssayGradingMode.Should().Be(mode);
    }

    [Fact]
    public void Personal_practice_never_waits_for_a_teacher()
    {
        var settings = new VersionSettings(
            15, null, ScoreVisibility.Immediate, ReviewPolicy.AfterSubmit, EssayGradingMode: EssayGradingMode.Manual);

        var exam = Exam.CreatePersonalPractice("LT-1", "Luyện tập", settings, Guid.NewGuid(), Now);

        exam.Versions.Single().EssayGradingMode.Should().Be(EssayGradingMode.None);
    }

    private static Exam NewExam(
        int maxAttempts = 1, AccessMode accessMode = AccessMode.Public, DateTime? endAt = null) =>
        Exam.Create(
            "EX-1",
            new ExamDetails("Đề thử", null, null, null, endAt, maxAttempts, accessMode, RetakeScoringPolicy.Highest),
            new VersionSettings(60, 50m, ScoreVisibility.Immediate, ReviewPolicy.Never),
            Admin,
            Now);

    private static ExamVersion CreateVersion(Exam exam, VersionSettings settings)
    {
        var version = exam.Versions.Single();
        version.UpdateSettings(settings);
        return version;
    }

    private static Question NumberQuestion() =>
        Question.Create(
            $"Q-{Guid.NewGuid():N}",
            new QuestionData(null, "2 + 2 = ?", ContentFormat.Plain, QuestionType.FillIn, AnswerDataType.Number, 4, 0, false, false,
                null, [], []),
            Admin,
            Now).WithId();
}
