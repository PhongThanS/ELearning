using ELearning.Domain.Questions;

namespace ELearning.UnitTests.Questions;

/// <summary>Tên ngân hàng nhỏ (D-81, docs/02-nghiep-vu.md mục 1.6).</summary>
public class QuestionSetTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 1, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("  Hàm số  bậc hai ", "de.md", "Hàm số bậc hai", "de.md")]
    [InlineData(null, "de-1.md", "de-1", "de-1.md")]
    [InlineData("  ", "C:\\de\\de-2.md", "de-2", "de-2.md")]
    [InlineData(null, "/home/gv/de-3.md", "de-3", "de-3.md")]
    [InlineData("A\u0000B\nC", null, "A B C", null)]
    [InlineData(null, ".md", "File nhập", ".md")]
    [InlineData(null, null, "File nhập", null)]
    public void Name_comes_from_the_title_then_the_file_then_the_fallback(string? title, string? file, string name, string? sourceFile)
    {
        var set = new QuestionSet(title, file, "File nhập", Guid.NewGuid(), Now);

        set.Name.Should().Be(name);
        set.SourceFileName.Should().Be(sourceFile);
    }

    [Fact]
    public void Long_names_are_cut_to_the_column_without_breaking_a_character()
    {
        var title = new string('a', QuestionSet.MaxNameLength - 1) + "\U0001F600";

        var set = new QuestionSet(title, new string('b', 400) + ".md", "File nhập", Guid.NewGuid(), Now);

        set.Name.Should().Be(new string('a', QuestionSet.MaxNameLength - 1));
        set.SourceFileName.Should().HaveLength(QuestionSet.MaxFileNameLength);
    }
}
