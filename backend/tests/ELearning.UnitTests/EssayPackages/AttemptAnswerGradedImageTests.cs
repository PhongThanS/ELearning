using ELearning.Domain.Attempts;
using ELearning.Domain.Common;

namespace ELearning.UnitTests.EssayPackages;

/// <summary>Ảnh bài làm đã chữa (D-95).</summary>
public class AttemptAnswerGradedImageTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 5, 0, 0, DateTimeKind.Utc);

    private static AttemptAnswerGradedImage Create(int page = 1, string contentType = "image/png", int size = 100) =>
        new(Guid.CreateVersion7(), page, new string('a', AttemptAnswerImage.StorageKeyLength), contentType, size, Guid.CreateVersion7(), Now);

    [Theory]
    [InlineData(0, "image/png", 100)]
    [InlineData(11, "image/png", 100)]
    [InlineData(1, "image/gif", 100)]
    [InlineData(1, "image/png", 0)]
    [InlineData(1, "image/png", AttemptAnswerImage.MaxBytes + 1)]
    public void Invalid_images_are_rejected(int page, string contentType, int size) =>
        FluentActions.Invoking(() => Create(page, contentType, size)).Should().Throw<DomainException>();

    [Fact]
    public void Replacing_keeps_the_first_replacement_time()
    {
        var image = Create(page: 10);
        image.ReplacedAt.Should().BeNull();

        image.Replace(Now.AddHours(1));
        image.Replace(Now.AddHours(2));

        image.ReplacedAt.Should().Be(Now.AddHours(1));
    }
}
