using System.ComponentModel.DataAnnotations;

namespace ELearning.Application.LiveRooms;

/// <summary>
/// Nhúng Zoom vào trang web (D-109). Section "Zoom"; lấy từ ứng dụng Meeting SDK trên Zoom App Marketplace.
/// ClientSecret đặt bằng biến môi trường <c>Zoom__ClientSecret</c>, không commit. Để trống = chỉ mở được bằng ứng dụng Zoom.
/// </summary>
public sealed class ZoomOptions
{
    public const string SectionName = "Zoom";

    public string ClientId { get; init; } = "";

    public string ClientSecret { get; init; } = "";

    /// <summary>Hiệu lực chữ ký vào phòng; Zoom yêu cầu từ 30 phút tới 48 giờ.</summary>
    [Range(1, 48)]
    public int SignatureHours { get; init; } = 4;

    public bool IsConfigured => ClientId.Trim().Length > 0 && ClientSecret.Trim().Length > 0;
}
