using ELearning.Application.Attempts;
using ELearning.Domain.Attempts;
using ELearning.Domain.Common;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Questions;
using ELearning.UnitTests.TestHelpers;

namespace ELearning.UnitTests.Attempts;

public class AttemptDomainTests
{
    private static readonly DateTime Now = new(2026, 9, 29, 8, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);
    private static readonly Guid Admin = Guid.NewGuid();

    [Fact]
    public void Expiry_is_start_plus_duration_capped_by_end_at()
    {
        NewAttempt(duration: 60, endAt: null).ExpiredAt.Should().Be(Now.AddMinutes(60));
        NewAttempt(duration: 60, endAt: Now.AddMinutes(12)).ExpiredAt.Should().Be(Now.AddMinutes(12));
    }

    [Fact]
    public void Expiry_is_capped_by_the_students_own_close_time()
    {
        NewAttempt(duration: 60, endAt: Now.AddMinutes(40), closeAt: Now.AddMinutes(12)).ExpiredAt.Should().Be(Now.AddMinutes(12));
        NewAttempt(duration: 60, closeAt: Now.AddMinutes(90)).ExpiredAt.Should().Be(Now.AddMinutes(60));
    }

    [Fact]
    public void Grace_period_boundaries()
    {
        var attempt = NewAttempt(duration: 1);

        attempt.AcceptsAnswers(Now.AddSeconds(60 + 29), Grace).Should().BeTrue();
        attempt.AcceptsAnswers(Now.AddSeconds(60 + 30), Grace).Should().BeTrue();
        attempt.AcceptsAnswers(Now.AddSeconds(60 + 31), Grace).Should().BeFalse();
        attempt.IsExpired(Now.AddSeconds(60 + 31), Grace).Should().BeTrue();
    }

    [Fact]
    public void Late_student_submit_is_recorded_as_time_expired_at_deadline()
    {
        var attempt = NewAttempt(duration: 1);

        attempt.Submit(Now.AddMinutes(5), Grace, SubmitReason.Student, null);

        attempt.Status.Should().Be(AttemptStatus.AutoSubmitted);
        attempt.SubmitReason.Should().Be(SubmitReason.TimeExpired);
        attempt.SubmittedAt.Should().Be(attempt.ExpiredAt);
    }

    [Fact]
    public void Finished_attempt_cannot_be_submitted_or_extended_again()
    {
        var attempt = NewAttempt(duration: 30);
        attempt.Submit(Now.AddMinutes(1), Grace, SubmitReason.Student, null);

        var submit = () => attempt.Submit(Now.AddMinutes(2), Grace, SubmitReason.Student, null);
        var extend = () => attempt.Extend(5);

        submit.Should().Throw<DomainException>().Which.Code.Should().Be(DomainErrorCodes.AttemptNotInProgress);
        extend.Should().Throw<DomainException>();
    }

    [Fact]
    public void Extension_moves_deadline_and_accumulates()
    {
        var attempt = NewAttempt(duration: 30);

        attempt.Extend(10);
        attempt.Extend(5);

        attempt.ExpiredAt.Should().Be(Now.AddMinutes(45));
        attempt.TimeExtensionMinutes.Should().Be(15);
        var tooLong = () => attempt.Extend(ExamAttempt.MaxExtensionMinutes + 1);
        tooLong.Should().Throw<DomainException>();
    }

    [Fact]
    public void Answer_apply_ignores_stale_client_seq()
    {
        var answer = NewAttempt(duration: 30).Questions.First().Answer;

        answer.Apply(["B"], null, null, true, 5, Now).Should().BeTrue();
        answer.Apply(["A"], null, null, false, 4, Now).Should().BeFalse();
        answer.Apply([], null, null, false, 6, Now).Should().BeTrue();

        answer.SelectedOptions.Should().BeEmpty();
        answer.IsAnswered.Should().BeFalse("gửi rỗng = xóa câu trả lời");
        answer.ClientSeq.Should().Be(6);
        answer.SaveCount.Should().Be(2);
    }

    [Theory]
    [InlineData(ScoreVisibility.Immediate, ReviewPolicy.AfterSubmit, false, 1, 1, true, true)]
    [InlineData(ScoreVisibility.Immediate, ReviewPolicy.Never, false, 1, 1, true, false)]
    [InlineData(ScoreVisibility.Hidden, ReviewPolicy.AfterSubmit, false, 1, 1, false, false)]
    [InlineData(ScoreVisibility.AfterExamEnd, ReviewPolicy.AfterExamEnd, false, 1, 1, false, false)]
    [InlineData(ScoreVisibility.AfterExamEnd, ReviewPolicy.AfterExamEnd, true, 1, 1, true, true)]
    [InlineData(ScoreVisibility.Immediate, ReviewPolicy.AfterLastAttempt, false, 1, 3, true, false)]
    [InlineData(ScoreVisibility.Immediate, ReviewPolicy.AfterLastAttempt, false, 3, 3, true, true)]
    [InlineData(ScoreVisibility.Immediate, ReviewPolicy.AfterLastAttempt, true, 1, 3, true, true)]
    public void Result_policy_matrix(
        ScoreVisibility score, ReviewPolicy review, bool ended, int used, int allowed, bool scoreVisible, bool reviewAvailable)
    {
        DateTime? endAt = ended ? Now.AddMinutes(-1) : Now.AddHours(1);

        var result = ResultPolicy.Evaluate(AttemptStatus.Submitted, score, review, endAt, used, allowed, Now);

        result.ScoreVisible.Should().Be(scoreVisible);
        result.ReviewAvailable.Should().Be(reviewAvailable);
    }

    [Fact]
    public void Result_policy_hides_everything_for_unfinished_attempts()
    {
        foreach (var status in new[] { AttemptStatus.InProgress, AttemptStatus.Cancelled })
        {
            ResultPolicy.Evaluate(status, ScoreVisibility.Immediate, ReviewPolicy.AfterSubmit, null, 1, 1, Now)
                .Should().Be(new ResultVisibility(false, false, null));
        }
    }

    [Fact]
    public void Review_available_at_points_to_end_at_when_waiting()
    {
        var endAt = Now.AddHours(2);

        ResultPolicy.Evaluate(AttemptStatus.Submitted, ScoreVisibility.Immediate, ReviewPolicy.AfterExamEnd, endAt, 1, 1, Now)
            .ReviewAvailableAt.Should().Be(endAt);
        ResultPolicy.Evaluate(AttemptStatus.Submitted, ScoreVisibility.Immediate, ReviewPolicy.Never, endAt, 1, 1, Now)
            .ReviewAvailableAt.Should().BeNull();
    }

    [Theory]
    [InlineData(ReviewPolicy.AfterExamEnd, -1, false, true, null)]
    [InlineData(ReviewPolicy.AfterExamEnd, -1, true, false, null)]
    [InlineData(ReviewPolicy.AfterExamEnd, 30, false, false, 30)]
    [InlineData(ReviewPolicy.AfterExamEnd, null, false, false, null)]
    [InlineData(ReviewPolicy.AfterLastAttempt, -1, true, false, null)]
    [InlineData(ReviewPolicy.AfterSubmit, null, true, true, null)]
    public void Review_after_end_waits_for_last_close_and_running_attempts(
        ReviewPolicy policy, int? lastCloseMinutes, bool inProgress, bool available, int? availableMinutes)
    {
        var window = new ReviewWindow(lastCloseMinutes is { } m ? Now.AddMinutes(m) : null, inProgress);

        var result = ResultPolicy.EvaluateAny(
            AttemptStatus.Submitted, ScoreVisibility.Immediate, [policy], Now.AddMinutes(-5), window, usedAttempts: 1, allowedAttempts: 2, Now);

        result.ReviewAvailable.Should().Be(available);
        result.ReviewAvailableAt.Should().Be(availableMinutes is { } at ? Now.AddMinutes(at) : null);
    }

    [Fact]
    public void Review_available_at_is_the_later_of_score_time_and_last_close()
    {
        ResultPolicy.EvaluateAny(
                AttemptStatus.Submitted, ScoreVisibility.AfterExamEnd, [ReviewPolicy.AfterExamEnd], Now.AddMinutes(60),
                new ReviewWindow(Now.AddMinutes(10), false), 1, 1, Now)
            .ReviewAvailableAt.Should().Be(Now.AddMinutes(60));
    }

    [Fact]
    public void Shuffle_keeps_every_question_inside_its_own_part()
    {
        var exam = Exam.Create(
            "EX",
            new ExamDetails("Đề", null, null, null, null, 1, AccessMode.Public, RetakeScoringPolicy.Highest),
            new VersionSettings(60, null, ScoreVisibility.Immediate, ReviewPolicy.Never, ShuffleQuestions: true),
            Admin,
            Now.AddDays(-1)).WithId();
        var version = exam.Versions.Single();
        typeof(ExamVersion).GetProperty(nameof(ExamVersion.ExamId))!.SetValue(version, exam.Id);
        QuestionType[] types =
        [
            QuestionType.SingleChoice, QuestionType.SingleChoice, QuestionType.MultipleChoice, QuestionType.SingleChoice,
            QuestionType.TrueFalse, QuestionType.TrueFalse, QuestionType.TrueFalse,
            QuestionType.FillIn, QuestionType.FillIn, QuestionType.FillIn,
        ];
        for (var i = 0; i < types.Length; i++)
        {
            version.AddQuestion(QuestionOfType(types[i], i), null, Now)!.WithId();
        }

        version.Publish(Admin, Now);
        var original = version.Questions.OrderBy(q => q.QuestionOrder).ToList();
        var partOf = original.ToDictionary(
            q => q.Id,
            q => q.QuestionType == QuestionType.MultipleChoice ? QuestionType.SingleChoice : q.QuestionType);
        var shuffledSomething = false;

        for (var seed = 0; seed < 20; seed++)
        {
            var attempt = ExamAttempt.Start(exam, version, Guid.NewGuid(), 1, Now, null, null, new Random(seed));
            var drawn = attempt.Questions.OrderBy(q => q.QuestionOrder).Select(q => q.ExamQuestionId).ToList();

            drawn.Should().BeEquivalentTo(original.Select(q => q.Id));
            drawn.Select(id => partOf[id]).Should().Equal(original.Select(q => partOf[q.Id]));
            shuffledSomething |= !drawn.SequenceEqual(original.Select(q => q.Id));
        }

        shuffledSomething.Should().BeTrue();
    }

    private static Question QuestionOfType(QuestionType type, int index)
    {
        var fillIn = type == QuestionType.FillIn;
        OptionData[] options = type switch
        {
            QuestionType.FillIn => [],
            QuestionType.TrueFalse => [new("A", "A", true), new("B", "B", false), new("C", "C", false), new("D", "D", true)],
            QuestionType.MultipleChoice => [new("A", "A", true), new("B", "B", true), new("C", "C", false)],
            _ => [new("A", "A", false), new("B", "B", true)],
        };
        return Question.Create(
            $"Q{index}",
            new QuestionData(null, $"Câu {index}", ContentFormat.Plain, type, fillIn ? AnswerDataType.Number : null,
                fillIn ? 4 : null, fillIn ? 0 : null, false, false, null, 1m, options, []),
            Admin,
            Now).WithId();
    }

    [Fact]
    public void Time_spent_only_grows_and_is_capped_by_elapsed_time()
    {
        var question = NewAttempt(duration: 30).Questions.First();
        question.TimeSpentSeconds.Should().BeNull("chưa ghi nhận");

        question.RecordTimeSpent(40, maxSeconds: 100).Should().BeTrue();
        question.RecordTimeSpent(25, maxSeconds: 100).Should().BeFalse("gửi lại giá trị cũ / nhỏ hơn không làm giảm");
        question.TimeSpentSeconds.Should().Be(40);

        question.RecordTimeSpent(5000, maxSeconds: 120).Should().BeTrue();
        question.TimeSpentSeconds.Should().Be(120, "không vượt quá thời gian đã trôi qua của lượt thi");
    }

    [Theory]
    [InlineData(QuestionType.TrueFalse, null, 600)]
    [InlineData(QuestionType.TrueFalse, QuestionDifficulty.Level1, 600)]
    [InlineData(QuestionType.FillIn, QuestionDifficulty.Level2, null)]
    [InlineData(QuestionType.FillIn, QuestionDifficulty.Level3, 300)]
    [InlineData(QuestionType.FillIn, QuestionDifficulty.Level4, 600)]
    [InlineData(QuestionType.FillIn, QuestionDifficulty.Level7, 600)]
    [InlineData(QuestionType.SingleChoice, QuestionDifficulty.Level1, 60)]
    [InlineData(QuestionType.MultipleChoice, QuestionDifficulty.Level2, 60)]
    [InlineData(QuestionType.SingleChoice, QuestionDifficulty.Level3, 300)]
    [InlineData(QuestionType.SingleChoice, QuestionDifficulty.Level4, 600)]
    [InlineData(QuestionType.SingleChoice, null, null)]
    [InlineData(QuestionType.Essay, QuestionDifficulty.Level4, null)]
    public void Slow_threshold_follows_question_type_and_level(QuestionType type, QuestionDifficulty? difficulty, int? expected) =>
        QuestionTimeLimits.SlowThresholdSeconds(type, difficulty).Should().Be(expected);

    private static ExamAttempt NewAttempt(int duration, DateTime? endAt = null, DateTime? closeAt = null)
    {
        var exam = Exam.Create(
            "EX",
            new ExamDetails("Đề", null, null, null, endAt, 1, AccessMode.Public, RetakeScoringPolicy.Highest),
            new VersionSettings(duration, null, ScoreVisibility.Immediate, ReviewPolicy.Never),
            Admin,
            Now.AddDays(-1)).WithId();
        var version = exam.Versions.Single();
        typeof(ExamVersion).GetProperty(nameof(ExamVersion.ExamId))!.SetValue(version, exam.Id);
        var question = Question.Create(
            "Q1",
            new QuestionData(null, "Chọn B", ContentFormat.Plain, QuestionType.SingleChoice, null, null, null, false, false, null, 1m,
                [new OptionData("A", "A", false), new OptionData("B", "B", true)], []),
            Admin,
            Now).WithId();
        version.AddQuestion(question, null, Now)!.WithId();
        version.Publish(Admin, Now);
        return ExamAttempt.Start(exam, version, Guid.NewGuid(), 1, Now, null, null, closeAt: closeAt);
    }
}
