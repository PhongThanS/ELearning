namespace ELearning.Application.Common;

internal static class VietnameseText
{
    /// <summary>
    /// Collation ICU có sẵn của PostgreSQL. Collation mặc định của image sắp theo mã ký tự nên "Âu", "Đặng", "Đỗ" đứng sau "Vũ";
    /// mọi truy vấn sắp theo họ tên dùng <c>EF.Functions.Collate</c> với giá trị này.
    /// </summary>
    public const string Collation = "vi-x-icu";
}
