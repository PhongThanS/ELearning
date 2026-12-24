namespace ELearning.Domain.Enums;

/// <summary>Cách tính điểm câu tự luận của một phiên bản đề (D-80).</summary>
public enum EssayGradingMode
{
    /// <summary>Không tính điểm, không chấm tay (D-70). Mặc định của phiên bản có trước D-80; đề luyện cá nhân luôn dùng (D-93).</summary>
    None = 1,

    /// <summary>Giáo viên chấm tay; điểm câu tự luận nằm trong tổng điểm của đề.</summary>
    Manual = 2,
}
