using ELearning.Application.Exams;
using ELearning.Domain.Enums;
using FluentValidation.TestHelper;

namespace ELearning.UnitTests.Exams;

public class MatrixDrawValidatorTests
{
    private readonly MatrixDrawRequestValidator _validator = new();

    [Fact]
    public void Valid_static_request_passes()
    {
        var request = new MatrixDrawRequest(
            CategoryId: Guid.NewGuid(),
            Tag: null,
            QuestionType: QuestionType.SingleChoice,
            Level1Count: 2,
            Level2Count: 1,
            Level3Count: 1,
            ScorePerQuestion: 2.5m,
            Mode: MatrixDrawMode.Static
        );

        var result = _validator.TestValidate(request);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Zero_total_count_fails()
    {
        var request = new MatrixDrawRequest(
            CategoryId: Guid.NewGuid(),
            Tag: null,
            QuestionType: null,
            Level1Count: 0,
            Level2Count: 0,
            Level3Count: 0,
            ScorePerQuestion: 1m,
            Mode: MatrixDrawMode.Static
        );

        var result = _validator.TestValidate(request);
        result.ShouldHaveValidationErrorFor("totalCount");
    }

    [Fact]
    public void Negative_counts_fail()
    {
        var request = new MatrixDrawRequest(
            CategoryId: null,
            Tag: null,
            QuestionType: null,
            Level1Count: -1,
            Level2Count: 2,
            Level3Count: 0,
            ScorePerQuestion: 1m,
            Mode: MatrixDrawMode.Static
        );

        var result = _validator.TestValidate(request);
        result.ShouldHaveValidationErrorFor(r => r.Level1Count);
    }

    [Fact]
    public void Level4_counts_toward_total_and_cannot_be_negative()
    {
        var onlyLevel4 = new MatrixDrawRequest(null, null, null, 0, 0, 0, 1m, MatrixDrawMode.Static, Level4Count: 2);
        var negative = onlyLevel4 with { Level4Count = -1 };

        _validator.TestValidate(onlyLevel4).ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(negative).ShouldHaveValidationErrorFor(r => r.Level4Count);
    }

    [Fact]
    public void Level5_counts_toward_total_and_cannot_be_negative()
    {
        var onlyLevel5 = new MatrixDrawRequest(null, null, null, 0, 0, 0, 1m, MatrixDrawMode.Static, Level5Count: 3);
        var negative = onlyLevel5 with { Level5Count = -1 };

        onlyLevel5.TotalCount.Should().Be(3);
        _validator.TestValidate(onlyLevel5).ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(negative).ShouldHaveValidationErrorFor(r => r.Level5Count);
    }

    [Fact]
    public void Pool_mode_requires_score()
    {
        var request = new MatrixDrawRequest(
            CategoryId: Guid.NewGuid(),
            Tag: null,
            QuestionType: null,
            Level1Count: 2,
            Level2Count: 1,
            Level3Count: 1,
            ScorePerQuestion: null,
            Mode: MatrixDrawMode.Pool
        );

        var result = _validator.TestValidate(request);
        result.ShouldHaveValidationErrorFor(r => r.ScorePerQuestion);
    }

    /// <summary>D-82: 0,2 và 1,33 hợp lệ; quy tắc bội số 0,25 đã bỏ. Null ở chế độ cố định = chưa có điểm.</summary>
    [Theory]
    [InlineData(0.01, true)]
    [InlineData(0.2, true)]
    [InlineData(1.33, true)]
    [InlineData(null, true)]
    [InlineData(0.0, false)]
    [InlineData(1.333, false)]
    [InlineData(100.01, false)]
    public void Score_follows_the_exam_rule_for_the_request_and_each_topic(double? score, bool valid)
    {
        var request = new MatrixDrawRequest(
            CategoryId: Guid.NewGuid(),
            Tag: null,
            QuestionType: null,
            Level1Count: 2,
            Level2Count: 1,
            Level3Count: 1,
            ScorePerQuestion: (decimal?)score,
            Mode: MatrixDrawMode.Static
        );
        var byTopic = request with
        {
            ScorePerQuestion = null,
            Topics = [new MatrixTopicItem(Guid.NewGuid(), Level1Count: 1, Level2Count: 0, Level3Count: 0, ScorePerQuestion: (decimal?)score)],
        };

        _validator.TestValidate(request).IsValid.Should().Be(valid);
        _validator.TestValidate(byTopic).IsValid.Should().Be(valid);
    }

    [Fact]
    public void Valid_multi_topic_request_passes()
    {
        var request = new MatrixDrawRequest(
            CategoryId: null,
            Tag: null,
            QuestionType: null,
            Level1Count: 0,
            Level2Count: 0,
            Level3Count: 0,
            ScorePerQuestion: 0.5m,
            Mode: MatrixDrawMode.Static,
            Topics:
            [
                new MatrixTopicItem(Guid.NewGuid(), Level1Count: 3, Level2Count: 2, Level3Count: 1),
                new MatrixTopicItem(Guid.NewGuid(), Level1Count: 2, Level2Count: 1, Level3Count: 1)
            ]
        );

        var result = _validator.TestValidate(request);
        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Multi_topic_zero_total_fails()
    {
        var request = new MatrixDrawRequest(
            CategoryId: null,
            Tag: null,
            QuestionType: null,
            Level1Count: 0,
            Level2Count: 0,
            Level3Count: 0,
            ScorePerQuestion: 1m,
            Mode: MatrixDrawMode.Static,
            Topics:
            [
                new MatrixTopicItem(Guid.NewGuid(), Level1Count: 0, Level2Count: 0, Level3Count: 0)
            ]
        );

        var result = _validator.TestValidate(request);
        result.ShouldHaveValidationErrorFor("totalCount");
    }
}
