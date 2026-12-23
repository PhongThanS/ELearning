using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Identity;
using ELearning.Domain.Questions;
using ELearning.TestSupport;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ELearning.IntegrationTests.Persistence;

/// <summary>Lùi rồi tiến lại migration D-81 / D-82 trên dữ liệu có câu chưa cho điểm. Dùng database riêng vì đổi schema.</summary>
public sealed class QuestionSetsAndExamScoresMigrationTests : IAsyncLifetime
{
    private const string Previous = "20261222131445_AllowUntimedExamVersions";
    private readonly SqlServerTestDatabase _database = new();

    public Task InitializeAsync() => _database.InitializeAsync();

    public Task DisposeAsync() => _database.DisposeAsync();

    [Fact]
    public async Task Down_accepts_unscored_questions_and_up_keeps_every_existing_score()
    {
        var now = new DateTime(2026, 12, 23, 1, 0, 0, DateTimeKind.Utc);
        await using (var context = _database.CreateContext())
        {
            var user = new User("migration_user", "migration@test.vn", "Người tạo", now);
            context.Users.Add(user);
            var set = new QuestionSet("Đề thử", "de.md", "File nhập", user.Id, now);
            context.QuestionSets.Add(set);
            var exam = Exam.Create(
                "EX-MIGRATION",
                new ExamDetails("Đề thử", null, null, null, null, 1, AccessMode.Public, RetakeScoringPolicy.Highest),
                new VersionSettings(60, 50m, ScoreVisibility.Immediate, ReviewPolicy.Never),
                user.Id,
                now);
            context.Exams.Add(exam);
            decimal?[] scores = [null, 0.2m, 1.5m];
            for (var i = 0; i < scores.Length; i++)
            {
                var question = Question.Create(
                    $"QM-{i}",
                    new QuestionData(null, $"Câu {i}", ContentFormat.Plain, QuestionType.FillIn, AnswerDataType.Number, i, 0, false, false, null, [], []),
                    user.Id,
                    now);
                question.AssignToSet(set.Id);
                context.Questions.Add(question);
                exam.Versions.Single().AddQuestion(question, scores[i], now);
            }

            await context.SaveChangesAsync();
        }

        (await ScoresAsync()).Should().Equal(0m, 0.2m, 1.5m);

        await MigrateAsync(Previous);
        (await ScoresAsync()).Should().Equal([1m, 0.2m, 1.5m], "chỉ câu chưa có điểm được đổi thành 1 để ràng buộc cũ nhận");

        await MigrateAsync(null);
        (await ScoresAsync()).Should().Equal(1m, 0.2m, 1.5m);
        await using var after = _database.CreateContext();
        (await after.Questions.CountAsync(q => q.QuestionSetId == null)).Should().Be(3);
    }

    private async Task MigrateAsync(string? target)
    {
        await using var context = _database.CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(target);
    }

    private async Task<List<decimal>> ScoresAsync()
    {
        await using var context = _database.CreateContext();
        return await context.Database.SqlQuery<decimal>($"""SELECT "Score" AS "Value" FROM "ExamQuestions" ORDER BY "QuestionOrder" """).ToListAsync();
    }
}
