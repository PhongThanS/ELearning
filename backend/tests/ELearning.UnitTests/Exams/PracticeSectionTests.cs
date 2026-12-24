using ELearning.Domain.Common;
using ELearning.Domain.Exams;

namespace ELearning.UnitTests.Exams;

/// <summary>Mục của Phòng luyện (D-49): thêm / bỏ / sắp thứ tự đề.</summary>
public class PracticeSectionTests
{
    private static readonly Guid Admin = Guid.NewGuid();
    private static readonly DateTime Now = new(2026, 11, 29, 8, 0, 0, DateTimeKind.Utc);

    private static PracticeSection NewSection() => PracticeSection.Create("  Toán 12 ", " ", true, 0, null, Admin, Now);

    private static List<Guid> Order(PracticeSection section) =>
        section.Exams.OrderBy(e => e.SortOrder).Select(e => e.ExamId).ToList();

    [Fact]
    public void Child_section_keeps_its_parent()
    {
        var parent = NewSection();

        var child = PracticeSection.Create("Đề GK1", null, true, 0, parent.Id, Admin, Now);

        child.ParentId.Should().Be(parent.Id);
        parent.ParentId.Should().BeNull();
    }

    [Fact]
    public void New_exams_go_on_top_in_order_and_duplicates_are_ignored()
    {
        var section = NewSection();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();

        section.AddExams([a, b, a], Admin, Now).Should().Equal(a, b);
        var revision = section.Revision;
        section.AddExams([b, c], Admin, Now).Should().Equal(c);

        section.Name.Should().Be("Toán 12");
        section.Description.Should().BeNull();
        Order(section).Should().Equal(c, a, b);
        section.Exams.Select(e => e.SortOrder).Should().BeEquivalentTo([0, 1, 2]);
        section.Revision.Should().Be(revision + 1);
        section.AddExams([a], Admin, Now).Should().BeEmpty();
        section.Revision.Should().Be(revision + 1, "không đổi gì thì không tăng phiên bản");
    }

    [Fact]
    public void Removing_exams_renumbers_the_rest()
    {
        var section = NewSection();
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        section.AddExams([a, b, c], Admin, Now);

        section.RemoveExams([b, Guid.NewGuid()], Admin, Now).Should().Equal(b);

        Order(section).Should().Equal(a, c);
        section.Exams.Select(e => e.SortOrder).Should().BeEquivalentTo([0, 1]);
    }

    [Theory]
    [InlineData(1, "c,a,b")]
    [InlineData(2, "a,c,b")]
    [InlineData(3, "a,b,c")]
    [InlineData(0, "c,a,b")]
    [InlineData(99, "a,b,c")]
    public void Moving_an_exam_clamps_the_position(int position, string expected)
    {
        var section = NewSection();
        var ids = new Dictionary<string, Guid> { ["a"] = Guid.NewGuid(), ["b"] = Guid.NewGuid(), ["c"] = Guid.NewGuid() };
        section.AddExams(ids.Values.ToList(), Admin, Now);

        section.MoveExam(ids["c"], position, Admin, Now).Should().BeTrue();

        Order(section).Should().Equal(expected.Split(',').Select(k => ids[k]));
    }

    [Fact]
    public void Moving_an_unknown_exam_returns_false()
    {
        NewSection().MoveExam(Guid.NewGuid(), 1, Admin, Now).Should().BeFalse();
    }

    [Fact]
    public void Limits_are_enforced()
    {
        var section = NewSection();
        var tooMany = Enumerable.Range(0, PracticeSection.MaxExams + 1).Select(_ => Guid.NewGuid()).ToList();

        var add = () => section.AddExams(tooMany, Admin, Now);
        var blankName = () => PracticeSection.Create("   ", null, true, 0, null, Admin, Now);
        var longName = () => section.Update(new string('x', PracticeSection.MaxNameLength + 1), null, true, Admin, Now);

        add.Should().Throw<DomainException>();
        section.Exams.Should().BeEmpty();
        blankName.Should().Throw<DomainException>();
        longName.Should().Throw<DomainException>();
    }
}
