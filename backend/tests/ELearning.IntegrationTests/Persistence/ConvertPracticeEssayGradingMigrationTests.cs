using System.Runtime.CompilerServices;
using ELearning.Domain.Attempts;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Grading;
using ELearning.Domain.Identity;
using ELearning.Domain.Questions;
using ELearning.Domain.Results;
using ELearning.Infrastructure.Persistence;
using ELearning.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using ConvertPracticeEssayGrading = ELearning.Infrastructure.Persistence.Migrations.ConvertPracticeEssayGrading;

namespace ELearning.IntegrationTests.Persistence;

/// <summary>
/// D-94: chuyển đề luyện cũ sang giáo viên chấm tự luận, gồm bài đã nộp, và quay lại. Điểm sau mỗi bước được so với GradingEngine.
/// Dùng database riêng vì đổi schema.
/// </summary>
public sealed class ConvertPracticeEssayGradingMigrationTests : IAsyncLifetime
{
    private const string Previous = "20261223150650_ExamSlugs";
    private const string Id = "20261224051331_ConvertPracticeEssayGrading";
    private const string ScriptWithOldCode = "essay-conversion-revert-with-old-code.sql";
    private const string ScriptKeepNewCode = "essay-conversion-revert-keep-new-code.sql";
    private static readonly DateTime Now = new(2026, 12, 24, 1, 0, 0, DateTimeKind.Utc);

    private readonly SqlServerTestDatabase _database = new();
    private readonly HashSet<Guid> _archived = [];
    private Guid _userId;
    private int _sequence;

    public async Task InitializeAsync()
    {
        await _database.InitializeAsync();
        await MigrateAsync(Previous);
        await using var context = _database.CreateContext();
        var user = new User("convert_user", "convert@test.vn", "Người thử", Now);
        context.Users.Add(user);
        await context.SaveChangesAsync();
        _userId = user.Id;
    }

    public Task DisposeAsync() => _database.DisposeAsync();

    // ----- Chuyển đổi -----

    [Fact]
    public async Task Up_recalculates_blank_partial_voided_and_answered_essays()
    {
        var exam = await CreateExamAsync([Choice(6), Essay(3), Essay(1)]);
        var answered = await SubmitAsync(exam, [Right, Text("bài 1"), Images(2)]);
        var partial = await SubmitAsync(exam, [Right, Text("bài 1"), Blank]);
        var blank = await SubmitAsync(exam, [Right, Blank, Blank]);
        var voided = await CreateExamAsync([Choice(6), Essay(4)]);
        var voidedBlank = await SubmitAsync(voided, [Right, Blank]);
        var voidedAnswered = await SubmitAsync(voided, [Wrong, Text("bài")]);
        await VoidAsync(voided, 2);
        (await ResultAsync(blank)).Should().Be(new Row(1, 1, 6, 6, 100, true, 0));

        await MigrateAsync(null);

        (await ResultAsync(answered)).Should().Be(new Row(3, 1, 6, 10, 60, null, 2));
        (await ResultAsync(partial)).Should().Be(new Row(3, 1, 6, 10, 60, null, 1));
        (await ResultAsync(blank)).Should().Be(new Row(3, 1, 6, 10, 60, false, 0), "bỏ trống tự luận: tính ngay, từ Đạt thành Chưa đạt");
        (await ResultAsync(voidedBlank)).Should().Be(new Row(2, 2, 10, 10, 100, true, 0), "câu hủy trọn điểm kể cả khi bỏ trống");
        (await ResultAsync(voidedAnswered)).Should().Be(new Row(2, 1, 4, 10, 40, false, 0));
        (await VersionAsync(exam)).Should().Be(("MANUAL", 10m));
        await AssertMatchesEngineAsync();
    }

    [Fact]
    public async Task Up_uses_drawn_questions_for_results_and_rules_for_the_version()
    {
        var exam = await CreateExamAsync([Choice(2)], [new Pool(QuestionType.Essay, 1, 3m, [Essay(3), Essay(3)]), new Pool(null, 2, 1m, [Essay(1), Choice(1), Choice(1)])]);
        for (var i = 0; i < 12; i++)
        {
            await SubmitAsync(exam, null, new Random(i));
        }

        await MigrateAsync(null);

        (await VersionAsync(exam)).Should().Be(("MANUAL", 7m));
        await using var context = _database.CreateContext();
        var version = await context.ExamVersions.Include(v => v.Questions).Include(v => v.PoolRules).SingleAsync(v => v.ExamId == exam);
        version.MaxScore.Should().Be(version.EffectiveMaxScore);
        await AssertMatchesEngineAsync();
    }

    [Fact]
    public async Task Up_matches_the_grading_engine_on_mixed_data_and_leaves_everything_else_alone()
    {
        var random = new Random(94);
        var converted = new List<Guid>();
        for (var e = 0; e < 6; e++)
        {
            var exam = await CreateExamAsync(
                [Choice(0.25m), FillIn(1.1m), Choice(3), Essay(2.35m), Essay(1), FillIn(0.7m)], pass: e == 0 ? null : 55, archive: e == 5);
            converted.Add(exam);
            for (var i = 0; i < 8; i++)
            {
                await SubmitAsync(exam, null, random, cancel: i == 7);
            }

            if (e % 2 == 0)
            {
                await VoidAsync(exam, 5);
            }
        }

        var running = await SubmitAsync(converted[0], null, random, submit: false);
        // Ngoài phạm vi: đề tính điểm NONE, đề luyện cá nhân, đề luyện không có tự luận, đề luyện đã là MANUAL
        await SubmitAsync(await CreateExamAsync([Choice(1), Essay(1)], kind: ExamKind.Graded), null, random);
        await SubmitAsync(await CreateExamAsync([Choice(1), Essay(1)], personal: true), null, random);
        await SubmitAsync(await CreateExamAsync([Choice(1), FillIn(1)]), null, random);
        await SubmitAsync(await CreateExamAsync([Choice(1), Essay(1)], mode: EssayGradingMode.Manual), null, random);
        await AssertMatchesEngineAsync();
        var before = await SnapshotAsync();

        await MigrateAsync(null);

        await AssertMatchesEngineAsync();
        var after = await SnapshotAsync();
        foreach (var table in new[] { "ExamQuestions", "AttemptQuestions", "AttemptAnswerImages", "AttemptAnswerOptions", "SubmissionEmails", "ExamResultHistory", "ExamAttempts", "Exams" })
        {
            after[table].Should().Equal(before[table], $"{table} không được đổi");
        }

        (await QueryAsync($"""SELECT "Id"::text FROM "ExamVersions" WHERE "EssayGradingMode" = 'MANUAL' AND "ExamId" = ANY(@ids)""", converted))
            .Should().HaveCount(6);
        var changed = Changed(before, after, "ExamVersions");
        changed.Should().HaveCount(6, "chỉ các phiên bản trong phạm vi");
        // Mọi thay đổi ở câu trả lời / kết quả đều thuộc phiên bản đã chuyển, và câu trả lời chỉ là câu tự luận
        (await ScalarAsync("""
            SELECT COUNT(*) FROM "AttemptAnswers" aa JOIN "AttemptQuestions" aq ON aq."Id" = aa."AttemptQuestionId"
            JOIN "ExamQuestions" q ON q."Id" = aq."ExamQuestionId"
            WHERE aa."Id" = ANY(@ids) AND (q."QuestionType" <> 'ESSAY' OR q."ExamVersionId" NOT IN (SELECT "ExamVersionId" FROM "EssayConversionVersions"))
            """, Changed(before, after, "AttemptAnswers"))).Should().Be(0);
        (await ScalarAsync("""
            SELECT COUNT(*) FROM "ExamResults" WHERE "Id" = ANY(@ids) AND "ExamVersionId" NOT IN (SELECT "ExamVersionId" FROM "EssayConversionVersions")
            """, Changed(before, after, "ExamResults"))).Should().Be(0);
        (await ScalarAsync("""
            SELECT COUNT(*) FROM "AttemptAnswers" aa JOIN "AttemptQuestions" aq ON aq."Id" = aa."AttemptQuestionId" WHERE aq."AttemptId" = ANY(@ids) AND aa."Score" IS NOT NULL
            """, [running])).Should().Be(0, "lượt đang làm không đổi");
        (await QueryAsync("""SELECT "EntityId"::text FROM "AuditLogs" WHERE "Action" = 'ESSAY_GRADING_CONVERTED' AND "EntityName" = 'ExamVersion' AND "UserId" IS NULL"""))
            .Should().BeEquivalentTo(changed.Select(c => c.ToString()), "mỗi phiên bản đúng một dòng audit");
    }

    [Fact]
    public async Task Up_leaves_published_versions_with_a_zero_score_essay_and_converts_drafts()
    {
        var zero = await CreateExamAsync([Choice(1), Essay(1), Essay(null)]);
        await SubmitAsync(zero, [Right, Text("bài"), Text("bài")]);
        var draft = await CreateExamAsync([Choice(1), Essay(null)], publish: false);
        var before = await SnapshotAsync();

        await MigrateAsync(null);

        var after = await SnapshotAsync();
        after["ExamResults"].Should().Equal(before["ExamResults"]);
        after["AttemptAnswers"].Should().Equal(before["AttemptAnswers"]);
        (await VersionAsync(zero)).Should().Be(("NONE", 1m));
        (await VersionAsync(draft)).Should().Be(("MANUAL", null));

        await using var context = _database.CreateContext();
        var exam = await context.Exams.Include(e => e.Versions).ThenInclude(v => v.Questions).SingleAsync(e => e.Id == draft);
        var version = exam.Versions.Single();
        version.ValidateForPublish(exam, true, Now).Should().Contain(i => i.Code == "SCORE_MISSING");
        version.SetQuestionScore(version.Questions.Single(q => q.QuestionType == QuestionType.Essay).Id, 2);
        version.ValidateForPublish(exam, true, Now).Should().NotContain(i => i.Code == "SCORE_MISSING" || i.Code == "MAX_SCORE_ZERO");
    }

    [Fact]
    public async Task Up_waits_for_a_submission_in_flight_and_converts_it()
    {
        var exam = await CreateExamAsync([Choice(1), Essay(1)]);
        var attemptId = await SubmitAsync(exam, [Right, Text("bài")], submit: false);

        await using var context = _database.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync();
        var versionId = await context.ExamVersions.Where(v => v.ExamId == exam).Select(v => v.Id).SingleAsync();
        // Đúng câu lệnh và khóa của AttemptLock.LockAnswerKeyAsync
        var key = $"answer-key:{versionId}";
        await context.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({key}, 0))");

        var migration = Task.Run(() => MigrateAsync(null));
        await WaitForBlockedLockAsync();
        await GradeAsync(context, attemptId);
        migration.IsCompleted.Should().BeFalse("migration phải chờ lượt đang nộp");
        await transaction.CommitAsync();
        await migration;

        (await ResultAsync(attemptId)).Should().Be(new Row(2, 1, 1, 2, 50, null, 1));
    }

    // ----- Quay lại -----

    [Theory]
    [InlineData(null)]
    [InlineData(ScriptWithOldCode)]
    [InlineData(ScriptKeepNewCode)]
    public async Task Revert_restores_every_old_value(string? script)
    {
        var random = new Random(7);
        var exam = await CreateExamAsync([Choice(3), Essay(2), FillIn(1.5m)]);
        var archived = await CreateExamAsync([Choice(3), Essay(2)], archive: true);
        await CreateExamAsync([Choice(1), Essay(null)], publish: false);
        for (var i = 0; i < 6; i++)
        {
            await SubmitAsync(exam, null, random, cancel: i == 5);
            await SubmitAsync(archived, null, random);
        }

        var before = await SnapshotAsync();
        await MigrateAsync(null);
        (await SnapshotAsync())["ExamResults"].Should().NotEqual(before["ExamResults"]);

        await RevertAsync(script);

        var after = await SnapshotAsync();
        foreach (var table in before.Keys)
        {
            after[table].Should().Equal(before[table], $"{table} phải về đúng như trước");
        }

        (await QueryAsync("""SELECT table_name::text FROM information_schema.tables WHERE table_name LIKE 'EssayConversion%'""")).Should().BeEmpty();
        (await ScalarAsync("""SELECT COUNT(*) FROM "AuditLogs" WHERE "Action" = 'ESSAY_GRADING_REVERTED'""")).Should().Be(3);

        // Chạy lại script lần nữa không lỗi và không đổi gì
        if (script is not null)
        {
            await RunScriptAsync(script);
        }

        // Lần khởi động sau: chỉ cách giữ code mới là không chuyển lại
        await MigrateAsync(null);
        (await VersionAsync(exam)).Mode.Should().Be(script == ScriptKeepNewCode ? "NONE" : "MANUAL");
    }

    [Fact]
    public async Task Revert_after_teachers_worked_keeps_their_grades_and_converting_again_reuses_them()
    {
        var exam = await CreateExamAsync([Choice(6), Essay(4), Choice(2)]);
        var graded = await SubmitAsync(exam, [Right, Text("bài"), Right]);
        var draft = await CreateExamAsync([Choice(1), Essay(1)], publish: false);
        var corrected = await CreateExamAsync([Choice(6), Essay(4), Choice(2)]);
        var regraded = await SubmitAsync(corrected, [Right, Text("bài"), Wrong]);
        var before = await ResultAsync(graded);

        await MigrateAsync(null);
        await GradeManuallyAsync(graded, 2.5m, "Thiếu kết luận");
        (await ResultAsync(graded)).Should().Be(new Row(3, 2, 10.5m, 12, 87.5m, true, 0));
        await GradeManuallyAsync(regraded, 4m, "Tốt");
        await VoidAsync(corrected, 3);
        var later = await SubmitAsync(exam, [Right, Text("bài mới"), Wrong]);
        (await ResultAsync(later)).Pending.Should().Be(1);
        await PublishAsync(draft);
        var fromDraft = await SubmitAsync(draft, [Right, Text("bài")]);
        await AssertMatchesEngineAsync();

        await RevertAsync(null);

        (await ResultAsync(graded)).Should().Be(before, "trả đúng điểm cũ dù đã chấm");
        (await ResultAsync(regraded)).Should().Be(new Row(2, 2, 8, 8, 100, true, 0), "đáp án đã đổi nên tính lại theo NONE");
        (await ResultAsync(later)).Should().Be(new Row(2, 1, 6, 8, 75, true, 0), "bài nộp sau khi chuyển tính lại theo NONE");
        (await VersionAsync(exam)).Should().Be(("NONE", 8m));
        (await VersionAsync(draft)).Should().Be(("MANUAL", 2m), "bản nháp đã phát hành sau chuyển đổi thì giữ");
        (await ResultAsync(fromDraft)).Pending.Should().Be(1);
        await AssertMatchesEngineAsync();
        (await QueryAsync("""
            SELECT "ManualScore" || '|' || "ManualComment" || '|' || ("ManualGradedBy" IS NOT NULL) || '|' || ("ManualGradedAt" IS NOT NULL)
            FROM "AttemptAnswers" WHERE "ManualScore" IS NOT NULL ORDER BY "ManualScore"
            """)).Should().Equal("2.50|Thiếu kết luận|true|true", "4.00|Tốt|true|true");

        await MigrateAsync(null);
        (await ResultAsync(graded)).Should().Be(new Row(3, 2, 10.5m, 12, 87.5m, true, 0), "câu đã chấm không quay về chờ chấm");
        (await ResultAsync(later)).Pending.Should().Be(1);
        await AssertMatchesEngineAsync();
    }

    [Fact]
    public async Task Revert_keeps_a_result_that_has_no_scored_question_without_essays()
    {
        // Quy tắc pool không chọn loại câu có thể bốc toàn tự luận: theo NONE thì tổng điểm bằng 0, không ghi được
        var exam = await CreateExamAsync([], [new Pool(null, 1, 2m, [Essay(2), Essay(2)])]);
        await MigrateAsync(null);
        var attemptId = await SubmitAsync(exam, [Text("bài")]);

        await RevertAsync(null);

        (await ResultAsync(attemptId)).Should().Be(new Row(1, 0, 0, 2, 0, null, 1));
    }

    [Fact]
    public async Task Revert_ignores_backup_rows_whose_exam_was_deleted()
    {
        var kept = await CreateExamAsync([Choice(1), Essay(1)]);
        var attemptId = await SubmitAsync(kept, [Right, Blank]);
        await MigrateAsync(null);
        await ExecuteAsync("""
            INSERT INTO "EssayConversionVersions" VALUES (gen_random_uuid(), 'PUBLISHED', 'NONE', 1, now());
            INSERT INTO "EssayConversionResults" VALUES (gen_random_uuid(), gen_random_uuid(), 1, 1, 1, 1, 100, TRUE, 0, 1, now());
            INSERT INTO "EssayConversionAnswers" VALUES (gen_random_uuid(), gen_random_uuid(), 0, FALSE, now());
            """);

        await RevertAsync(null);

        (await ResultAsync(attemptId)).Should().Be(new Row(1, 1, 1, 1, 100, true, 0));
    }

    [Theory]
    [InlineData(ScriptWithOldCode)]
    [InlineData(ScriptKeepNewCode)]
    public void Scripts_contain_the_same_sql_as_the_migration(string script)
    {
        static string Normalize(string text) => text.ReplaceLineEndings("\n").Trim();

        var text = Normalize(File.ReadAllText(ScriptPath(script)));

        text.Should().Contain(Normalize(ConvertPracticeEssayGrading.RevertSql));
        text.Contains(Id, StringComparison.Ordinal).Should().Be(script == ScriptWithOldCode);
    }

    // ----- Dựng dữ liệu -----

    private sealed record Spec(QuestionType Type, decimal? Score);

    private sealed record Pool(QuestionType? Type, int DrawCount, decimal Score, Spec[] Candidates);

    private sealed record Reply(string[] Options, string? Text = null, int Images = 0);

    private sealed record Row(int TotalQuestion, int Correct, decimal Total, decimal Max, decimal Percentage, bool? Passed, int Pending);

    private static readonly Reply Right = new(["B"]);
    private static readonly Reply Wrong = new(["A"]);
    private static readonly Reply Blank = new([]);

    private static Reply Text(string text) => new([], text);

    private static Reply Images(int count) => new([], null, count);

    private static Spec Choice(decimal score) => new(QuestionType.SingleChoice, score);

    private static Spec FillIn(decimal score) => new(QuestionType.FillIn, score);

    private static Spec Essay(decimal? score) => new(QuestionType.Essay, score);

    private Question NewQuestion(QuestionType type)
    {
        var number = ++_sequence;
        var isNumber = type == QuestionType.FillIn;
        List<OptionData> options = type == QuestionType.SingleChoice
            ? [new OptionData("A", "Sai", false), new OptionData("B", "Đúng", true)]
            : [];
        return Question.Create(
            $"QC-{number}",
            new QuestionData(null, $"Câu {number}", ContentFormat.Plain, type, isNumber ? AnswerDataType.Number : null, isNumber ? 5 : null, isNumber ? 0 : null,
                false, false, null, options, []),
            _userId,
            Now);
    }

    private async Task<Guid> CreateExamAsync(
        Spec[] specs, Pool[]? pools = null, ExamKind kind = ExamKind.Practice, bool personal = false,
        EssayGradingMode mode = EssayGradingMode.None, decimal? pass = 65, bool publish = true, bool archive = false)
    {
        await using var context = _database.CreateContext();
        var code = $"EX-CONVERT-{++_sequence}";
        var settings = new VersionSettings(60, pass, ScoreVisibility.Immediate, ReviewPolicy.AfterSubmit, EssayGradingMode: mode);
        var exam = personal
            ? Exam.CreatePersonalPractice(code, "Đề thử", settings, _userId, Now)
            : Exam.Create(code, new ExamDetails("Đề thử", null, null, null, null, 1, AccessMode.Public, RetakeScoringPolicy.Highest, Kind: kind), settings, _userId, Now);
        context.Exams.Add(exam);
        var version = exam.Versions.Single();
        foreach (var spec in specs)
        {
            var question = NewQuestion(spec.Type);
            context.Questions.Add(question);
            version.AddQuestion(question, spec.Score, Now);
        }

        foreach (var pool in pools ?? [])
        {
            var candidates = pool.Candidates.Select(c => NewQuestion(c.Type)).ToList();
            context.Questions.AddRange(candidates);
            version.AddPoolRule(new PoolRuleCriteria([], [], [], pool.Type), pool.DrawCount, pool.Score, candidates, Now);
        }

        await context.SaveChangesAsync();
        version.EssayGradingMode.Should().Be(mode);
        if (publish)
        {
            version.Publish(_userId, Now);
            await context.SaveChangesAsync();
        }

        if (archive)
        {
            // Chỉ bắt đầu lượt thi được ở bản đang phát hành nên việc lưu trữ để tới SnapshotAsync, sau khi các lượt đã nộp
            _archived.Add(exam.Id);
        }

        return exam.Id;
    }

    private async Task PublishAsync(Guid examId)
    {
        await using var context = _database.CreateContext();
        (await context.ExamVersions.Include(v => v.Questions).Include(v => v.PoolRules).SingleAsync(v => v.ExamId == examId)).Publish(_userId, Now);
        await context.SaveChangesAsync();
    }

    /// <param name="replies">Trả lời theo thứ tự câu; null = ngẫu nhiên theo <paramref name="random"/>.</param>
    private async Task<Guid> SubmitAsync(Guid examId, Reply[]? replies, Random? random = null, bool submit = true, bool cancel = false)
    {
        await using var context = _database.CreateContext();
        var exam = await context.Exams.Include(e => e.Versions).ThenInclude(v => v.Questions).ThenInclude(q => q.Options)
            .Include(e => e.Versions).ThenInclude(v => v.PoolRules).SingleAsync(e => e.Id == examId);
        var version = exam.Versions.Single();
        // Mỗi lượt một học viên: chỉ được một lượt đang làm cho mỗi đề
        var user = new User($"hv{++_sequence}", $"hv{_sequence}@test.vn", "Học viên", Now);
        context.Users.Add(user);
        await context.SaveChangesAsync();
        var attempt = ExamAttempt.Start(exam, version, user.Id, 1, Now, null, null, random);
        context.ExamAttempts.Add(attempt);
        await context.SaveChangesAsync();

        foreach (var (question, index) in attempt.Questions.OrderBy(q => q.QuestionOrder).Select((q, i) => (q, i)))
        {
            var type = version.Questions.Single(q => q.Id == question.ExamQuestionId).QuestionType;
            var reply = replies?[index] ?? RandomReply(type, random!);
            question.Answer.Apply(reply.Options, reply.Text, type == QuestionType.FillIn && reply.Text is { } t ? decimal.Parse(t) : null, false, 1, Now);
            if (reply.Images > 0)
            {
                question.Answer.SetImageCount(reply.Images, Now);
                for (var i = 0; i < reply.Images; i++)
                {
                    context.Add(new AttemptAnswerImage(question.Answer.Id, i + 1, Guid.NewGuid().ToString("N"), "image/png", 10, Now));
                }
            }
        }

        await context.SaveChangesAsync();
        if (submit)
        {
            await GradeAsync(context, attempt.Id);
        }

        if (cancel)
        {
            attempt.Cancel(_userId, "Làm lại", Now);
            await context.SaveChangesAsync();
        }

        return attempt.Id;
    }

    private static Reply RandomReply(QuestionType type, Random random) => type switch
    {
        QuestionType.Essay => random.Next(4) switch { 0 => Blank, 1 => Images(1), 2 => new Reply([], "bài làm", 1), _ => Text("bài làm") },
        QuestionType.FillIn => random.Next(3) switch { 0 => Blank, 1 => Text("5"), _ => Text("6") },
        _ => random.Next(3) switch { 0 => Blank, 1 => Right, _ => Wrong },
    };

    // ----- Chấm như GradingService (Application không mở cho dự án test này) -----

    private static async Task<AttemptScore> GradeCoreAsync(ELearningDbContext context, ExamAttempt attempt, bool write)
    {
        var version = await context.ExamVersions.AsNoTracking().SingleAsync(v => v.Id == attempt.ExamVersionId);
        var questions = await context.ExamQuestions.AsNoTracking().Include(q => q.Options).Include(q => q.AcceptedAnswers)
            .Where(q => q.ExamVersionId == version.Id).ToDictionaryAsync(q => q.Id);
        var graded = new List<(GradingResult Result, bool IsAnswered)>();
        foreach (var item in attempt.Questions)
        {
            var answer = item.Answer.ToStudentAnswer();
            var result = GradingEngine.Default.Grade(GradingQuestion.From(questions[item.ExamQuestionId], version.EssayGradingMode), answer);
            if (write)
            {
                item.Answer.Grade(result, Now);
            }
            else
            {
                (item.Answer.Score, item.Answer.IsCorrect).Should().Be((result.Score, result.IsCorrect), $"điểm từng câu của lượt {attempt.Id}");
            }

            graded.Add((result, answer.IsAnswered));
        }

        return AttemptScore.Calculate(graded, version.PassPercentage);
    }

    private static Task<ExamAttempt> LoadAsync(ELearningDbContext context, Guid attemptId) =>
        context.ExamAttempts.Include(a => a.Questions).ThenInclude(q => q.Answer).ThenInclude(a => a.SelectedOptions).SingleAsync(a => a.Id == attemptId);

    private static async Task GradeAsync(ELearningDbContext context, Guid attemptId)
    {
        var attempt = await LoadAsync(context, attemptId);
        attempt.Submit(Now.AddMinutes(10), TimeSpan.Zero, SubmitReason.Student, null);
        context.ExamResults.Add(ExamResult.Create(attempt, await GradeCoreAsync(context, attempt, write: true), Now));
        await context.SaveChangesAsync();
    }

    private async Task GradeManuallyAsync(Guid attemptId, decimal score, string comment)
    {
        await using var context = _database.CreateContext();
        var attempt = await LoadAsync(context, attemptId);
        var essayIds = await context.ExamQuestions.Where(q => q.ExamVersionId == attempt.ExamVersionId && q.QuestionType == QuestionType.Essay).Select(q => q.Id).ToListAsync();
        attempt.Questions.Single(q => essayIds.Contains(q.ExamQuestionId)).Answer.GradeManually(score, 4, comment, _userId, Now.AddHours(1));
        var result = await context.ExamResults.SingleAsync(r => r.AttemptId == attemptId);
        result.ApplyManualGrading(await GradeCoreAsync(context, attempt, write: true), Now.AddHours(1));
        await context.SaveChangesAsync();
    }

    /// <summary>Hủy câu rồi chấm lại mọi kết quả của phiên bản như AnswerKeyService.</summary>
    private async Task VoidAsync(Guid examId, int order)
    {
        await using var context = _database.CreateContext();
        var question = await context.ExamQuestions.SingleAsync(q => q.QuestionOrder == order && context.ExamVersions.Any(v => v.Id == q.ExamVersionId && v.ExamId == examId));
        question.Void(_userId, Now);
        var correction = AnswerKeyCorrection.Create(question.Id, AnswerKeyCorrectionType.Void, "{}", "{}", "Đề sai", _userId, Now);
        context.AnswerKeyCorrections.Add(correction);
        await context.SaveChangesAsync();
        foreach (var result in await context.ExamResults.Where(r => r.ExamId == examId).ToListAsync())
        {
            result.Regrade(await GradeCoreAsync(context, await LoadAsync(context, result.AttemptId), write: true), correction.Id, Now);
        }

        await context.SaveChangesAsync();
    }

    // ----- Kiểm -----

    /// <summary>AC-03: mọi kết quả trong database trùng với kết quả chấm bằng code, theo chế độ hiện tại của phiên bản.</summary>
    private async Task AssertMatchesEngineAsync()
    {
        await using var context = _database.CreateContext();
        var results = await context.ExamResults.AsNoTracking().ToListAsync();
        results.Should().NotBeEmpty();
        foreach (var r in results)
        {
            var score = await GradeCoreAsync(context, await LoadAsync(context, r.AttemptId), write: false);
            new AttemptScore(r.TotalQuestion, r.AnsweredCount, r.CorrectCount, r.TotalScore, r.MaxScore, r.Percentage, r.Passed, r.PendingManualCount)
                .Should().Be(score, $"kết quả của lượt {r.AttemptId}");
        }
    }

    private async Task<Row> ResultAsync(Guid attemptId)
    {
        await using var context = _database.CreateContext();
        var r = await context.ExamResults.AsNoTracking().SingleAsync(x => x.AttemptId == attemptId);
        return new Row(r.TotalQuestion, r.CorrectCount, r.TotalScore, r.MaxScore, r.Percentage, r.Passed, r.PendingManualCount);
    }

    private async Task<(string Mode, decimal? MaxScore)> VersionAsync(Guid examId)
    {
        await using var context = _database.CreateContext();
        var version = await context.ExamVersions.AsNoTracking().SingleAsync(v => v.ExamId == examId);
        return (version.EssayGradingMode == EssayGradingMode.Manual ? "MANUAL" : "NONE", version.MaxScore);
    }

    /// <summary>Mọi dòng của các bảng liên quan dạng JSON, xếp theo khóa. Bỏ RowVersion của phiên bản vì chủ ý ghi mới.</summary>
    private async Task<Dictionary<string, List<string>>> SnapshotAsync()
    {
        await ArchiveAsync();
        var snapshot = new Dictionary<string, List<string>>();
        foreach (var table in new[]
        {
            "Exams", "ExamVersions", "ExamQuestions", "ExamAttempts", "AttemptQuestions", "AttemptAnswers", "AttemptAnswerImages",
            "AttemptAnswerOptions", "ExamResults", "ExamResultHistory", "SubmissionEmails",
        })
        {
            var row = table == "ExamVersions" ? "to_jsonb(t) - 'RowVersion'" : "to_jsonb(t)";
            snapshot[table] = await QueryAsync($"""SELECT ({row})::text FROM "{table}" t ORDER BY 1""");
        }

        return snapshot;
    }

    private async Task ArchiveAsync()
    {
        await using var context = _database.CreateContext();
        var versions = await context.ExamVersions.Where(v => _archived.Contains(v.ExamId) && v.Status == ExamVersionStatus.Published).ToListAsync();
        versions.ForEach(v => v.Archive(Now));
        await context.SaveChangesAsync();
    }

    /// <summary>Id các dòng khác nhau giữa hai lần chụp.</summary>
    private static List<Guid> Changed(Dictionary<string, List<string>> before, Dictionary<string, List<string>> after, string table) =>
        [.. after[table].Except(before[table]).Select(json => System.Text.Json.JsonElement.Parse(json).GetProperty("Id").GetGuid())];

    private async Task MigrateAsync(string? target)
    {
        await using var context = _database.CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(target);
    }

    private Task RevertAsync(string? script) => script is null ? MigrateAsync(Previous) : RunScriptAsync(script);

    private async Task RunScriptAsync(string script) => await ExecuteAsync(await File.ReadAllTextAsync(ScriptPath(script)));

    private static string ScriptPath(string script, [CallerFilePath] string source = "") => Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(source)!, "../../../src/ELearning.Infrastructure/Persistence/Migrations/Scripts", script));

    private async Task WaitForBlockedLockAsync()
    {
        for (var i = 0; i < 200; i++)
        {
            if (await ScalarAsync("SELECT COUNT(*) FROM pg_locks l JOIN pg_database d ON d.oid = l.database WHERE d.datname = current_database() AND l.locktype = 'advisory' AND NOT l.granted") > 0)
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("Migration không chờ khóa đáp án.");
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<string>> QueryAsync(string sql, IEnumerable<Guid>? ids = null)
    {
        await using var connection = new NpgsqlConnection(_database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        if (ids is not null)
        {
            command.Parameters.AddWithValue("ids", ids.ToArray());
        }

        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(reader.GetString(0));
        }

        return rows;
    }

    private async Task<long> ScalarAsync(string sql, IEnumerable<Guid>? ids = null)
    {
        await using var connection = new NpgsqlConnection(_database.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        if (ids is not null)
        {
            command.Parameters.AddWithValue("ids", ids.ToArray());
        }

        return (long)(await command.ExecuteScalarAsync())!;
    }
}
