using ELearning.Domain.Enums;

namespace ELearning.Application.Accounting;

/// <summary>Số tiền học phí của các mức chiết khấu 1–3 (mức 0 = miễn phí), cấu hình toàn hệ thống (D-72).</summary>
public sealed record TuitionLevelsDto(decimal Level1, decimal Level2, decimal Level3);

public sealed record AccountingSummaryDto(
    decimal Due, decimal Collected, decimal Outstanding, decimal Expense, decimal LedgerIncome, int StudentCount, int DebtorCount);

public sealed record AccountingClassDto(string Code, string Name, int StudentCount, int PaidCount, decimal Due, decimal Collected);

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
    string? Note);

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

public sealed record TuitionHistoryDto(
    Guid StudentId,
    string FullName,
    string UserName,
    IReadOnlyList<string> ClassCodes,
    int DiscountLevel,
    string? Note,
    TuitionLevelsDto Levels,
    IReadOnlyList<TuitionMonthDto> Months);

public sealed record UpdateTuitionProfileRequest(int DiscountLevel, string? Note);

public sealed record UpdateTuitionPaymentRequest(bool IsPaid, decimal? FeeOverride, DateOnly? PaidDate, string? Method, string? Note);

public sealed record UpdateTuitionLevelsRequest(decimal Level1, decimal Level2, decimal Level3);

public sealed record CreateLedgerEntryRequest(DateOnly Date, LedgerKind Kind, string Content, decimal Amount);
