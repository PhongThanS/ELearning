using ELearning.Domain.Common;
using ELearning.Domain.Enums;

namespace ELearning.Domain.Accounting;

/// <summary>
/// Hồ sơ học phí của một học viên (D-72): mức chiết khấu (CK) và ghi chú. Mức 1–3 tra số tiền trong cấu hình
/// <c>Accounting.DiscountLevels</c>; mức 0 là miễn học phí. Chưa có dòng nào thì coi là mức 1.
/// </summary>
public sealed class TuitionProfile
{
    public const int MaxNoteLength = 500;
    public const int DefaultLevel = 1;

    private TuitionProfile()
    {
    }

    public TuitionProfile(Guid studentId)
    {
        StudentId = studentId;
        DiscountLevel = DefaultLevel;
    }

    public Guid StudentId { get; private set; }

    /// <summary>0 = miễn học phí, 1–3 = mức chiết khấu.</summary>
    public int DiscountLevel { get; private set; }

    public string? Note { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public static bool IsValidLevel(int level) => level is >= 0 and <= 3;

    public void Update(int discountLevel, string? note, Guid updatedBy, DateTime now)
    {
        if (!IsValidLevel(discountLevel))
        {
            throw new DomainException(DomainErrorCodes.InvalidTuition, "Mức chiết khấu phải từ 0 đến 3.");
        }

        DiscountLevel = discountLevel;
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }
}

/// <summary>
/// Học phí một tháng của một học viên (D-72). Không có dòng = chưa thu theo mức CK; dòng có <see cref="FeeOverride"/>
/// là học phí sửa tay riêng cho tháng đó. Không xóa cứng: đổi lại "Chưa thu" thì xóa ngày thu, hình thức, người thu.
/// </summary>
public sealed class TuitionPayment : Entity
{
    public const int MaxNoteLength = 500;
    public const int MaxMethodLength = 50;
    public const decimal MaxFee = 100_000_000m;

    private TuitionPayment()
    {
    }

    public TuitionPayment(Guid studentId, int year, int month)
    {
        StudentId = studentId;
        Year = year;
        Month = month;
    }

    public Guid StudentId { get; private set; }

    public int Year { get; private set; }

    public int Month { get; private set; }

    /// <summary>Học phí sửa tay của tháng này (null = theo mức CK).</summary>
    public decimal? FeeOverride { get; private set; }

    public bool IsPaid { get; private set; }

    public DateOnly? PaidDate { get; private set; }

    public string? Method { get; private set; }

    public string? Note { get; private set; }

    public Guid? RecordedBy { get; private set; }

    public DateTime UpdatedAt { get; private set; }

    public void Update(bool isPaid, decimal? feeOverride, DateOnly? paidDate, string? method, string? note, DateOnly today, Guid recordedBy, DateTime now)
    {
        if (feeOverride is < 0 or > MaxFee)
        {
            throw new DomainException(DomainErrorCodes.InvalidTuition, "Học phí phải từ 0 đến 100.000.000 đ.");
        }

        FeeOverride = feeOverride is null ? null : decimal.Round(feeOverride.Value, 0);
        IsPaid = isPaid;
        PaidDate = isPaid ? paidDate ?? today : null;
        Method = isPaid ? Clean(method) ?? "Tiền mặt" : null;
        Note = Clean(note);
        RecordedBy = isPaid ? recordedBy : null;
        UpdatedAt = now;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>Một phiếu thu hoặc chi trong sổ thu – chi (D-72). Chỉ thêm, không sửa / xóa (D-16).</summary>
public sealed class LedgerEntry : Entity
{
    public const int MaxContentLength = 300;
    public const decimal MaxAmount = 100_000_000_000m;

    private LedgerEntry()
    {
    }

    public LedgerEntry(DateOnly entryDate, LedgerKind kind, string content, decimal amount, Guid createdBy, DateTime createdAt)
    {
        if (string.IsNullOrWhiteSpace(content) || content.Trim().Length > MaxContentLength)
        {
            throw new DomainException(DomainErrorCodes.InvalidTuition, $"Nội dung phiếu bắt buộc, tối đa {MaxContentLength} ký tự.");
        }

        if (amount <= 0 || amount > MaxAmount)
        {
            throw new DomainException(DomainErrorCodes.InvalidTuition, "Số tiền phải lớn hơn 0.");
        }

        EntryDate = entryDate;
        Kind = kind;
        Content = content.Trim();
        Amount = decimal.Round(amount, 0);
        CreatedBy = createdBy;
        CreatedAt = createdAt;
    }

    public DateOnly EntryDate { get; private set; }

    public LedgerKind Kind { get; private set; }

    public string Content { get; private set; } = null!;

    public decimal Amount { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTime CreatedAt { get; private set; }
}
