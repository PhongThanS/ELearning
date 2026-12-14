using ELearning.Domain.Enums;
using ELearning.Domain.Exams;

namespace ELearning.UnitTests.Exams;

/// <summary>Chọn câu cho đề luyện cá nhân (D-64): rải đều từ dễ đến khó.</summary>
public class PracticeQuestionPickerTests
{
    private static List<int?> Pick(params int?[] levels) =>
        [.. PracticeQuestionPicker.Pick(levels, l => (QuestionDifficulty?)l, 5, new Random(1))];

    [Fact]
    public void Takes_evenly_spaced_levels_when_there_are_more_levels_than_questions() =>
        Pick(10, 9, 8, 7, 6, 5, 4, 3, 2, 1).Should().Equal(1, 3, 6, 8, 10);

    [Fact]
    public void Rotates_through_levels_and_orders_easy_to_hard() =>
        Pick(2, 2, 2, 2, 1, 3).Should().Equal(1, 2, 2, 2, 3);

    [Fact]
    public void Fills_with_unrated_questions_last() =>
        Pick(null, null, 4, null, null, null).Should().Equal(4, null, null, null, null);

    [Fact]
    public void Returns_what_is_available_when_the_bank_is_small()
    {
        Pick(3, 1).Should().Equal(1, 3);
        Pick().Should().BeEmpty();
    }
}
