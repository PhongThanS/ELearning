using ELearning.Domain.Classes;
using ELearning.Domain.Common;

namespace ELearning.UnitTests.Classes;

/// <summary>Đọc link mời Zoom (D-109).</summary>
public class ClassroomZoomRoomTests
{
    [Theory]
    [InlineData("https://zoom.us/j/12345678901?pwd=AbC.1-2_3", "12345678901", "AbC.1-2_3")]
    [InlineData("https://us05web.zoom.us/j/84512345678?pwd=x1&from=addon", "84512345678", "x1")]
    [InlineData("  https://us02web.zoom.us/j/845123456  ", "845123456", null)]
    [InlineData("https://zoom.us/wc/join/84512345678", "84512345678", null)]
    [InlineData("845 1234 5678", "84512345678", null)]
    [InlineData("845-1234-5678", "84512345678", null)]
    public void Reads_meeting_number_and_token(string link, string number, string? token) =>
        ClassroomZoomRoom.Parse(link).Should().Be((number, token));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345678")]
    [InlineData("http://zoom.us/j/12345678901")]
    [InlineData("https://zoom.us.evil.com/j/12345678901")]
    [InlineData("https://evilzoom.us/j/12345678901")]
    [InlineData("https://meet.google.com/abc-defg-hij")]
    [InlineData("https://zoom.us/my/thaytoan")]
    [InlineData("javascript:alert(1)")]
    public void Rejects_anything_that_is_not_a_zoom_meeting(string? link) => ClassroomZoomRoom.Parse(link).Should().BeNull();

    [Fact]
    public void Join_url_is_always_rebuilt_on_zoom()
    {
        var room = new ClassroomZoomRoom(Guid.NewGuid());
        room.Update("https://us05web.zoom.us/j/84512345678?pwd=x1", " 123456 ", Guid.NewGuid(), DateTime.UnixEpoch);

        room.JoinUrl.Should().Be("https://zoom.us/j/84512345678?pwd=x1");
        room.Passcode.Should().Be("123456");
        room.JoinPasscode.Should().Be("x1");

        room.Update("84512345678", "123456", Guid.NewGuid(), DateTime.UnixEpoch);
        room.JoinPasscode.Should().Be("123456", "chỉ nhập số phòng thì dùng mật mã gõ tay");
    }

    [Fact]
    public void Bad_link_or_long_passcode_is_rejected()
    {
        var room = new ClassroomZoomRoom(Guid.NewGuid());
        var badLink = () => room.Update("https://example.com", null, Guid.NewGuid(), DateTime.UnixEpoch);
        var longPasscode = () => room.Update("84512345678", new string('1', 33), Guid.NewGuid(), DateTime.UnixEpoch);

        badLink.Should().Throw<DomainException>();
        longPasscode.Should().Throw<DomainException>();
    }
}
