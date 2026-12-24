using System.Text;
using ELearning.Domain.Common;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;

namespace ELearning.UnitTests.Exams;

/// <summary>Địa chỉ trang đề theo tên (D-91, docs/02-nghiep-vu.md mục 4.9).</summary>
public class ExamSlugTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 8, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("Đề HK2 Toán 12 THPT Số 1 Ngô Gia Tự - Đắk Lắk 2025-2026", "De-HK2-Toan-12-THPT-So-1-Ngo-Gia-Tu-Dak-Lak-2025-2026")]
    [InlineData("  Đề   thi — Chương 1: Hàm số (Đề 2)  ", "De-thi-Chuong-1-Ham-so-De-2")]
    [InlineData("Mục tiêu 6,5+ & 7.0", "Muc-tieu-6-5-7-0")]
    [InlineData("Ôn x² + y²", "On-x2-y2")]
    [InlineData("đ Đ ð Ð Ɖ", "d-D-d-D-D")]
    [InlineData("🎯🎯", "KT-15-P1")]
    [InlineData("Assigned", "de-Assigned")]
    [InlineData("SECTIONS", "de-SECTIONS")]
    [InlineData("Sections 2", "Sections-2")]
    [InlineData("01a2a26e-3231-7b3b-b2c1-3e85eb6cc0df", "de-01a2a26e-3231-7b3b-b2c1-3e85eb6cc0df")]
    [InlineData("01a2a26e32317b3bb2c13e85eb6cc0df", "de-01a2a26e32317b3bb2c13e85eb6cc0df")]
    public void Name_becomes_a_readable_address(string name, string expected) =>
        ExamSlug.Create(name, "KT_15.P1").Should().Be(expected);

    [Fact]
    public void Composed_and_decomposed_names_give_the_same_address()
    {
        const string name = "Đề kiểm tra Tiếng Việt lớp 5 – Ưu tiên";

        ExamSlug.Create(name.Normalize(NormalizationForm.FormD), "X")
            .Should().Be(ExamSlug.Create(name.Normalize(NormalizationForm.FormC), "X")).And.Be("De-kiem-tra-Tieng-Viet-lop-5-Uu-tien");
    }

    [Fact]
    public void Name_and_code_without_usable_characters_fall_back_to_a_fixed_address() =>
        ExamSlug.Create("🎯", "___").Should().Be("de-thi");

    [Fact]
    public void Long_names_are_cut_at_a_word_end()
    {
        var words = string.Join(' ', Enumerable.Repeat("chương", 50))[..300];
        var exact = new string('a', 100);

        var slug = ExamSlug.Create(words, "X");

        slug.Length.Should().BeLessThanOrEqualTo(100);
        slug.Split('-').Should().OnlyContain(w => w == "chuong");
        ExamSlug.Create(new string('a', 300), "X").Should().Be(exact);
        ExamSlug.Create(exact + " b", "X").Should().Be(exact, "từ thứ nhất dừng đúng ở 100 ký tự");
        ExamSlug.Create("ab " + new string('c', 300), "X").Should().Be("ab");
    }

    [Fact]
    public void Duplicate_address_takes_the_smallest_free_number_ignoring_case()
    {
        ExamSlug.MakeUnique("De-1", new HashSet<string>()).Should().Be("De-1");
        ExamSlug.MakeUnique("De-1", new HashSet<string> { "de-1" }).Should().Be("De-1-2");
        ExamSlug.MakeUnique("De-1", new HashSet<string> { "de-1", "de-1-2", "de-1-4" }).Should().Be("De-1-3");
        ExamSlug.MakeUnique("De-1", new HashSet<string> { "de-1-2" }).Should().Be("De-1");
    }

    [Theory]
    [InlineData("De-thi-1", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("đề", false)]
    [InlineData("a b", false)]
    [InlineData("a%", false)]
    [InlineData("a\0", false)]
    public void Only_ascii_letters_digits_and_dashes_are_looked_up(string? value, bool valid) =>
        ExamSlug.IsValid(value).Should().Be(valid);

    [Fact]
    public void Address_length_is_limited()
    {
        ExamSlug.IsValid(new string('a', ExamSlug.MaxLength)).Should().BeTrue();
        ExamSlug.IsValid(new string('a', ExamSlug.MaxLength + 1)).Should().BeFalse();
    }

    [Fact]
    public void Address_is_set_once_after_publishing_and_never_for_personal_practice()
    {
        var by = Guid.NewGuid();
        var details = new ExamDetails("Đề", null, null, null, null, 1, AccessMode.Public, RetakeScoringPolicy.Highest);
        var settings = new VersionSettings(60, null, ScoreVisibility.Immediate, ReviewPolicy.Never);
        var exam = Exam.Create("A", details, settings, by, Now);
        var personal = Exam.CreatePersonalPractice("B", "Luyện tập", settings, by, Now);
        personal.MarkPublished(by, Now);

        exam.Invoking(e => e.SetSlug("De")).Should().Throw<DomainException>("đề nháp chưa có địa chỉ");
        personal.Invoking(e => e.SetSlug("De")).Should().Throw<DomainException>();
        exam.MarkPublished(by, Now);
        exam.SetSlug("De");
        exam.Invoking(e => e.SetSlug("Khac")).Should().Throw<DomainException>();

        (exam.Slug, exam.NormalizedSlug).Should().Be(("De", "de"));
    }
}
