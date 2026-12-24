using ELearning.Domain.Enums;

namespace ELearning.Application.Accounting;

/// <summary>Số tiền học phí của các mức chiết khấu 1–3 (mức 0 = miễn phí), cấu hình toàn hệ thống (D-72).</summary>
public sealed record TuitionLevelsDto(decimal Level1, decimal Level2, decimal Level3);

public sealed record AccountingSummaryDto(
    decimal Due, decimal Collected, decimal Outstanding, decimal Expense, decimal LedgerIncome, int StudentCount, int DebtorCount);

public sealed record AccountingClassDto(string Code, string Name, int StudentCount, int PaidCount, decimal Due, decimal Collected);

/// <summary>
/// <c>Note</c> là ghi chú chung của học viên; <c>PaidDate</c>, <c>Method</c>, <c>PaymentNote</c> là của tháng đang xem. Lưu học phí là ghi đè
/// cả bản ghi nên giao diện phải gửi lại ba giá trị này khi chỉ sửa số tiền hay trạng thái.
/// </summary>
public sealed record AccountingStudentDto(
    Guid Id,
    string FullName,
    string UserName,
    IReadOnlyList<string> ClassCodes,
    int DiscountLevel,
    decimal Fee,
    bool FeeOverridden,
    bool IsPaid,
    IReadOnlyList<int> OwedMonths,
    string? Note,
    DateOnly? PaidDate,
    string? Method,
    string? PaymentNote);

public sealed record LedgerEntryDto(Guid Id, DateOnly Date, LedgerKind Kind, string Content, decimal Amount, string? CreatedByName);

public sealed record AccountingOverviewDto(
    int Year,
    int Month,
    TuitionLevelsDto Levels,
    AccountingSummaryDto Summary,
    IReadOnlyList<AccountingClassDto> Classes,
    IReadOnlyList<AccountingStudentDto> Students,
    IReadOnlyList<LedgerEntryDto> Ledger);

public sealed record TuitionMonthDto(
    int Year,
    int Month,
    decimal Fee,
    decimal? FeeOverride,
    bool IsPaid,
    DateOnly? PaidDate,
    string? Method,
    string? Note);

/// <summary>
/// <c>ParentName</c>, <c>ParentPhone</c> lấy từ <c>StudentContacts</c>, dùng chung với trang Người dùng, Điểm danh và tin Zalo (D-97).
/// Chỉ trả ở đây, không đưa vào danh sách cả tháng hay file Excel.
/// </summary>
public sealed record TuitionHistoryDto(
    Guid StudentId,
    string FullName,
    string UserName,
    IReadOnlyList<string> ClassCodes,
    int DiscountLevel,
    string? Note,
    string? ParentName,
    string? ParentPhone,
    TuitionLevelsDto Levels,
    IReadOnlyList<TuitionMonthDto> Months);

public sealed record UpdateTuitionProfileRequest(int DiscountLevel, string? Note);

/// <summary>Sửa từng phần liên hệ phụ huynh (D-97): không gửi hoặc <c>null</c> = giữ nguyên, chuỗi rỗng = xóa.</summary>
public sealed record UpdateTuitionParentRequest(string? ParentName, string? ParentPhone);

public sealed record TuitionParentDto(Guid StudentId, string? ParentName, string? ParentPhone);

public sealed record UpdateTuitionPaymentRequest(bool IsPaid, decimal? FeeOverride, DateOnly? PaidDate, string? Method, string? Note);

public sealed record UpdateTuitionLevelsRequest(decimal Level1, decimal Level2, decimal Level3);

public sealed record CreateLedgerEntryRequest(DateOnly Date, LedgerKind Kind, string Content, decimal Amount);

/// <summary>Xuất Excel kế toán tháng (D-76): mỗi tab của trang Kế toán một sheet.</summary>
public interface IAccountingExporter
{
    byte[] Export(AccountingOverviewDto overview);
}
