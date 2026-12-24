using System.Text.Json;
using ELearning.Application.Admin;
using ELearning.Application.Audit;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Common.Options;
using ELearning.Domain.Accounting;
using ELearning.Domain.Attendance;
using ELearning.Domain.Enums;
using ELearning.Domain.Settings;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.Accounting;

public interface IAccountingService
{
    Task<Result<AccountingOverviewDto>> GetOverviewAsync(int year, int month, CancellationToken ct);

    Task<Result<TuitionHistoryDto>> GetHistoryAsync(Guid studentId, int year, int month, CancellationToken ct);

    Task<Result<TuitionHistoryDto>> UpdateProfileAsync(Guid studentId, int year, int month, UpdateTuitionProfileRequest request, CancellationToken ct);

    Task<Result<TuitionParentDto>> UpdateParentAsync(Guid studentId, UpdateTuitionParentRequest request, CancellationToken ct);

    Task<Result<TuitionHistoryDto>> UpdatePaymentAsync(
        Guid studentId, int year, int month, UpdateTuitionPaymentRequest request, int viewYear, int viewMonth, CancellationToken ct);

    Task<Result<TuitionLevelsDto>> UpdateLevelsAsync(UpdateTuitionLevelsRequest request, CancellationToken ct);

    Task<Result<LedgerEntryDto>> CreateLedgerEntryAsync(CreateLedgerEntryRequest request, CancellationToken ct);

    Task<Result<ExportFile>> ExportAsync(int year, int month, CancellationToken ct);
}

/// <summary>
/// Kế toán học phí (D-72, docs/02-nghiep-vu.md mục 5.7). Học phí tháng = số tiền của mức CK (mức 0 = miễn phí), hoặc số
/// sửa tay của tháng đó. Chưa có bản ghi thu = chưa thu. Một học viên học nhiều lớp chỉ đóng một lần; mọi tổng tiền
/// tính theo học viên, riêng bảng "theo lớp" tính theo từng lớp. Tháng nợ tính từ đầu năm học (tháng 9) hoặc tháng vào lớp
/// đầu tiên (nếu muộn hơn) đến tháng đang xem.
/// </summary>
internal sealed class AccountingService(
    IAppDbContext db, IAuditService audit, ICurrentUser currentUser, TimeProvider time, IAccountingExporter exporter,
    IOptions<AppOptions> appOptions) : IAccountingService
{
    public const string LevelsSettingKey = "Accounting.DiscountLevels";
    public const int SchoolYearStartMonth = 9;
    public const decimal MaxLevelFee = 100_000_000m;

    private static readonly TuitionLevelsDto FallbackLevels = new(1_600_000m, 1_300_000m, 1_100_000m);

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    /// <summary>Ngày theo giờ nghiệp vụ: trước 7 giờ sáng giờ Việt Nam thì ngày UTC còn là hôm trước.</summary>
    private DateOnly BusinessDate(DateTime utc) => DateOnly.FromDateTime(
        TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById(appOptions.Value.BusinessTimeZone)));

    public async Task<Result<AccountingOverviewDto>> GetOverviewAsync(int year, int month, CancellationToken ct)
    {
        if (ValidatePeriod(year, month) is { } invalid)
        {
            return invalid;
        }

        var levels = await GetLevelsAsync(ct);
        var roster = await LoadRosterAsync(ct);
        var ids = roster.Select(r => r.Id).ToList();
        var profiles = await db.TuitionProfiles.AsNoTracking().Where(p => ids.Contains(p.StudentId)).ToDictionaryAsync(p => p.StudentId, ct);
        var from = SchoolYearStart(year, month);
        var payments = await db.TuitionPayments.AsNoTracking()
            .Where(p => ids.Contains(p.StudentId) && (p.Year * 12 + p.Month) >= from.Year * 12 + from.Month && (p.Year * 12 + p.Month) <= year * 12 + month)
            .ToListAsync(ct);
        var byStudent = payments.GroupBy(p => p.StudentId).ToDictionary(g => g.Key, g => g.ToDictionary(p => (p.Year, p.Month)));

        var students = new List<AccountingStudentDto>(roster.Count);
        foreach (var r in roster.OrderBy(r => r.ClassCodes[0], StringComparer.OrdinalIgnoreCase).ThenBy(r => LastName(r.FullName), StringComparer.CurrentCulture).ThenBy(r => r.FullName))
        {
            var level = profiles.TryGetValue(r.Id, out var p) ? p.DiscountLevel : TuitionProfile.DefaultLevel;
            byStudent.TryGetValue(r.Id, out var own);
            var current = own?.GetValueOrDefault((year, month));
            var fee = FeeOf(level, current, levels);
            var overridden = level != 0 && current?.FeeOverride is not null;
            var paid = level != 0 && current?.IsPaid == true;
            var owed = level == 0 ? [] : OwedMonths(BusinessDate(r.JoinedAt), year, month, level, own, levels);
            students.Add(new AccountingStudentDto(
                r.Id, r.FullName, r.UserName, r.ClassCodes, level, fee, overridden, paid || level == 0, owed, p?.Note,
                current?.PaidDate, current?.Method, current?.Note));
        }

        var byId = students.ToDictionary(s => s.Id);
        var classes = roster.SelectMany(r => r.Classes.Select(c => (Class: c, Student: byId[r.Id])))
            .GroupBy(x => x.Class.Id)
            .Select(g =>
            {
                var list = g.Select(x => x.Student).ToList();
                var payable = list.Where(s => s.DiscountLevel != 0).ToList();
                return new AccountingClassDto(
                    g.First().Class.Code, g.First().Class.Name, list.Count,
                    list.Count(s => s.IsPaid), payable.Sum(s => s.Fee), payable.Where(s => s.IsPaid).Sum(s => s.Fee));
            })
            .OrderBy(c => c.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var due = students.Where(s => s.DiscountLevel != 0).Sum(s => s.Fee);
        var got = students.Where(s => s.DiscountLevel != 0 && s.IsPaid).Sum(s => s.Fee);
        var ledger = await ListLedgerAsync(year, month, ct);
        var summary = new AccountingSummaryDto(
            due, got, due - got,
            ledger.Where(e => e.Kind == LedgerKind.Expense).Sum(e => e.Amount),
            ledger.Where(e => e.Kind == LedgerKind.Income).Sum(e => e.Amount),
            students.Count, students.Count(s => s.OwedMonths.Count > 0));
        return new AccountingOverviewDto(year, month, levels, summary, classes, students, ledger);
    }

    public async Task<Result<TuitionHistoryDto>> GetHistoryAsync(Guid studentId, int year, int month, CancellationToken ct)
    {
        if (ValidatePeriod(year, month) is { } invalid)
        {
            return invalid;
        }

        var student = (await LoadRosterAsync(ct)).FirstOrDefault(r => r.Id == studentId);
        if (student is null)
        {
            return Error.NotFound(ErrorCodes.UserNotFound, "Không tìm thấy học viên trong các lớp đang hoạt động.");
        }

        return await BuildHistoryAsync(student, year, month, ct);
    }

    public async Task<Result<TuitionHistoryDto>> UpdateProfileAsync(
        Guid studentId, int year, int month, UpdateTuitionProfileRequest request, CancellationToken ct)
    {
        if (ValidatePeriod(year, month) is { } invalid)
        {
            return invalid;
        }

        if (!TuitionProfile.IsValidLevel(request.DiscountLevel))
        {
            return Error.Validation("LEVEL_INVALID", "Mức chiết khấu phải từ 0 đến 3.", "discountLevel");
        }

        if (request.Note?.Length > TuitionProfile.MaxNoteLength)
        {
            return Error.Validation("NOTE_TOO_LONG", $"Ghi chú tối đa {TuitionProfile.MaxNoteLength} ký tự.", "note");
        }

        var student = (await LoadRosterAsync(ct)).FirstOrDefault(r => r.Id == studentId);
        if (student is null)
        {
            return Error.NotFound(ErrorCodes.UserNotFound, "Không tìm thấy học viên trong các lớp đang hoạt động.");
        }

        var profile = await db.TuitionProfiles.SingleOrDefaultAsync(p => p.StudentId == studentId, ct);
        var old = profile is null ? null : new { profile.DiscountLevel, profile.Note };
        if (profile is null)
        {
            profile = new TuitionProfile(studentId);
            db.TuitionProfiles.Add(profile);
        }

        profile.Update(request.DiscountLevel, request.Note, currentUser.RequiredUserId, Now);
        audit.Write(AuditActions.TuitionProfileUpdated, "TuitionProfile", studentId, old, new { profile.DiscountLevel, profile.Note });
        await db.SaveChangesAsync(ct);
        return await BuildHistoryAsync(student, year, month, ct);
    }

    /// <summary>
    /// Sửa tên, SĐT phụ huynh trong <c>StudentContacts</c> (D-97). Trường không gửi thì giữ nguyên, nên hai ô tự lưu không ghi đè nhau;
    /// không có gì đổi thì không ghi. Audit chỉ giữ ba số cuối của số điện thoại.
    /// </summary>
    public async Task<Result<TuitionParentDto>> UpdateParentAsync(Guid studentId, UpdateTuitionParentRequest request, CancellationToken ct)
    {
        var errors = new List<Error>();
        if (request.ParentName?.Trim().Length > StudentContact.MaxParentNameLength)
        {
            errors.Add(Error.Validation("PARENT_NAME_TOO_LONG", $"Tên phụ huynh tối đa {StudentContact.MaxParentNameLength} ký tự.", "parentName"));
        }

        if (!string.IsNullOrWhiteSpace(request.ParentPhone) && !StudentContact.IsValidPhone(request.ParentPhone.Trim()))
        {
            errors.Add(Error.Validation(
                "PHONE_INVALID", "Số điện thoại phụ huynh không hợp lệ (8–20 ký tự: chữ số, +, khoảng trắng, dấu chấm, gạch ngang).", "parentPhone"));
        }

        if (errors.Count > 0)
        {
            return Result<TuitionParentDto>.Failure(errors);
        }

        if (!await IsOnRosterAsync(studentId, ct))
        {
            return Error.NotFound(ErrorCodes.UserNotFound, "Không tìm thấy học viên trong các lớp đang hoạt động.");
        }

        var contact = await db.StudentContacts.SingleOrDefaultAsync(c => c.UserId == studentId, ct);
        var name = request.ParentName is null ? contact?.ParentName : NullIfBlank(request.ParentName);
        var phone = request.ParentPhone is null ? contact?.ParentPhone : NullIfBlank(request.ParentPhone);
        if (name == contact?.ParentName && phone == contact?.ParentPhone)
        {
            return new TuitionParentDto(studentId, name, phone);
        }

        var old = new { contact?.ParentName, ParentPhone = MaskPhone(contact?.ParentPhone) };
        if (contact is null)
        {
            contact = new StudentContact(studentId);
            db.StudentContacts.Add(contact);
        }

        contact.Update(name, phone, contact.StudentPhone, currentUser.RequiredUserId, Now);
        audit.Write(AuditActions.StudentContactUpdated, "User", studentId, old,
            new { contact.ParentName, ParentPhone = MaskPhone(contact.ParentPhone), source = "ACCOUNTING" });
        await db.SaveChangesAsync(ct);
        return new TuitionParentDto(studentId, contact.ParentName, contact.ParentPhone);
    }

    public async Task<Result<TuitionHistoryDto>> UpdatePaymentAsync(
        Guid studentId, int year, int month, UpdateTuitionPaymentRequest request, int viewYear, int viewMonth, CancellationToken ct)
    {
        if ((ValidatePeriod(year, month) ?? ValidatePeriod(viewYear, viewMonth)) is { } invalid)
        {
            return invalid;
        }

        if (request.FeeOverride is < 0 or > TuitionPayment.MaxFee)
        {
            return Error.Validation("FEE_INVALID", "Học phí phải từ 0 đến 100.000.000 đ.", "feeOverride");
        }

        if (request.Note?.Length > TuitionPayment.MaxNoteLength || request.Method?.Length > TuitionPayment.MaxMethodLength)
        {
            return Error.Validation("NOTE_TOO_LONG", "Ghi chú hoặc hình thức thu quá dài.", "note");
        }

        var student = (await LoadRosterAsync(ct)).FirstOrDefault(r => r.Id == studentId);
        if (student is null)
        {
            return Error.NotFound(ErrorCodes.UserNotFound, "Không tìm thấy học viên trong các lớp đang hoạt động.");
        }

        var payment = await db.TuitionPayments.SingleOrDefaultAsync(p => p.StudentId == studentId && p.Year == year && p.Month == month, ct);
        var old = payment is null ? null : new { payment.IsPaid, payment.FeeOverride, payment.PaidDate };
        if (payment is null)
        {
            payment = new TuitionPayment(studentId, year, month);
            db.TuitionPayments.Add(payment);
        }

        var now = Now;
        payment.Update(request.IsPaid, request.FeeOverride, request.PaidDate, request.Method, request.Note,
            BusinessDate(now), currentUser.RequiredUserId, now);
        audit.Write(AuditActions.TuitionPaymentUpdated, "TuitionPayment", studentId, old,
            new { year, month, payment.IsPaid, payment.FeeOverride, payment.PaidDate, payment.Method });
        await db.SaveChangesAsync(ct);
        return await BuildHistoryAsync(student, viewYear, viewMonth, ct);
    }

    public async Task<Result<TuitionLevelsDto>> UpdateLevelsAsync(UpdateTuitionLevelsRequest request, CancellationToken ct)
    {
        var values = new[] { request.Level1, request.Level2, request.Level3 };
        if (values.Any(v => v < 0 || v > MaxLevelFee))
        {
            return Error.Validation("LEVEL_FEE_INVALID", "Học phí mỗi mức phải từ 0 đến 100.000.000 đ.", "level1");
        }

        var levels = new TuitionLevelsDto(decimal.Round(request.Level1, 0), decimal.Round(request.Level2, 0), decimal.Round(request.Level3, 0));
        var json = JsonSerializer.Serialize(levels, JsonSerializerOptions.Web);
        var setting = await db.SystemSettings.SingleOrDefaultAsync(s => s.Key == LevelsSettingKey, ct);
        var old = await GetLevelsAsync(ct);
        if (setting is null)
        {
            db.SystemSettings.Add(new SystemSetting(LevelsSettingKey, json, "Học phí theo mức chiết khấu 1–3 (D-72)", Now, currentUser.RequiredUserId));
        }
        else
        {
            setting.UpdateValue(json, Now, currentUser.RequiredUserId);
        }

        audit.Write(AuditActions.TuitionLevelsUpdated, "TuitionLevels", oldValue: old, newValue: levels);
        await db.SaveChangesAsync(ct);
        return levels;
    }

    public async Task<Result<LedgerEntryDto>> CreateLedgerEntryAsync(CreateLedgerEntryRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.Kind))
        {
            return Error.Validation("KIND_INVALID", "Loại phiếu không hợp lệ.", "kind");
        }

        if (string.IsNullOrWhiteSpace(request.Content) || request.Content.Trim().Length > LedgerEntry.MaxContentLength)
        {
            return Error.Validation("CONTENT_INVALID", $"Nội dung bắt buộc, tối đa {LedgerEntry.MaxContentLength} ký tự.", "content");
        }

        if (request.Amount <= 0 || request.Amount > LedgerEntry.MaxAmount)
        {
            return Error.Validation("AMOUNT_INVALID", "Số tiền phải lớn hơn 0.", "amount");
        }

        var entry = new LedgerEntry(request.Date, request.Kind, request.Content, request.Amount, currentUser.RequiredUserId, Now);
        db.LedgerEntries.Add(entry);
        audit.Write(AuditActions.LedgerEntryCreated, "LedgerEntry", entry.Id, newValue: new { request.Date, request.Kind, entry.Content, entry.Amount });
        await db.SaveChangesAsync(ct);
        var name = await db.Users.AsNoTracking().Where(u => u.Id == entry.CreatedBy).Select(u => u.FullName).SingleOrDefaultAsync(ct);
        return new LedgerEntryDto(entry.Id, entry.EntryDate, entry.Kind, entry.Content, entry.Amount, name);
    }

    /// <summary>File Excel lấy đúng số liệu của trang Kế toán nên tổng luôn khớp màn hình; không chứa lương (D-67, D-72).</summary>
    public async Task<Result<ExportFile>> ExportAsync(int year, int month, CancellationToken ct)
    {
        var overview = await GetOverviewAsync(year, month, ct);
        if (overview.IsFailure)
        {
            return Result<ExportFile>.Failure(overview.Errors);
        }

        var content = exporter.Export(overview.Value);
        audit.Write(AuditActions.AccountingExported, "Accounting", newValue: new { year, month });
        await db.SaveChangesAsync(ct);
        return new ExportFile(
            $"ke-toan-{year}-{month:00}.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", content);
    }

    private async Task<TuitionHistoryDto> BuildHistoryAsync(RosterStudent student, int year, int month, CancellationToken ct)
    {
        var levels = await GetLevelsAsync(ct);
        var profile = await db.TuitionProfiles.AsNoTracking().SingleOrDefaultAsync(p => p.StudentId == student.Id, ct);
        var level = profile?.DiscountLevel ?? TuitionProfile.DefaultLevel;
        var parent = await db.StudentContacts.AsNoTracking().Where(c => c.UserId == student.Id)
            .Select(c => new { c.ParentName, c.ParentPhone }).SingleOrDefaultAsync(ct);
        var from = SchoolYearStart(year, month);
        var payments = await db.TuitionPayments.AsNoTracking()
            .Where(p => p.StudentId == student.Id && (p.Year * 12 + p.Month) >= from.Year * 12 + from.Month && (p.Year * 12 + p.Month) <= year * 12 + month)
            .ToDictionaryAsync(p => (p.Year, p.Month), ct);
        var months = new List<TuitionMonthDto>();
        for (var (y, m) = from; y * 12 + m <= year * 12 + month; (y, m) = m == 12 ? (y + 1, 1) : (y, m + 1))
        {
            payments.TryGetValue((y, m), out var p);
            months.Add(new TuitionMonthDto(y, m, FeeOf(level, p, levels), p?.FeeOverride, p?.IsPaid == true, p?.PaidDate, p?.Method, p?.Note));
        }

        return new TuitionHistoryDto(
            student.Id, student.FullName, student.UserName, student.ClassCodes, level, profile?.Note, parent?.ParentName, parent?.ParentPhone, levels, months);
    }

    private async Task<List<LedgerEntryDto>> ListLedgerAsync(int year, int month, CancellationToken ct)
    {
        var from = new DateOnly(year, month, 1);
        var to = from.AddMonths(1);
        return await db.LedgerEntries.AsNoTracking()
            .Where(e => e.EntryDate >= from && e.EntryDate < to)
            .OrderByDescending(e => e.EntryDate).ThenByDescending(e => e.CreatedAt)
            .Take(500)
            .Select(e => new LedgerEntryDto(
                e.Id, e.EntryDate, e.Kind, e.Content, e.Amount,
                db.Users.Where(u => u.Id == e.CreatedBy).Select(u => u.FullName).FirstOrDefault()))
            .ToListAsync(ct);
    }

    /// <summary>Học viên đang hoạt động của các lớp đang hoạt động (kèm các lớp và tháng vào lớp sớm nhất).</summary>
    private async Task<List<RosterStudent>> LoadRosterAsync(CancellationToken ct)
    {
        var rows = await (
            from cs in db.ClassroomStudents.AsNoTracking()
            join c in db.Classrooms.AsNoTracking() on cs.ClassroomId equals c.Id
            join u in db.Users.AsNoTracking() on cs.UserId equals u.Id
            where c.IsActive && u.IsActive && u.AnonymizedAt == null
            select new { u.Id, u.FullName, u.UserName, ClassId = c.Id, c.Code, c.Name, cs.JoinedAt })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.Id)
            .Select(g => new RosterStudent(
                g.Key, g.First().FullName, g.First().UserName,
                g.Select(x => new RosterClass(x.ClassId, x.Code, x.Name)).DistinctBy(x => x.Id).OrderBy(x => x.Code, StringComparer.OrdinalIgnoreCase).ToList(),
                g.Min(x => x.JoinedAt)))
            .ToList();
    }

    /// <summary>Cùng điều kiện với <see cref="LoadRosterAsync"/>, chỉ hỏi một học viên.</summary>
    private Task<bool> IsOnRosterAsync(Guid studentId, CancellationToken ct) => (
        from cs in db.ClassroomStudents.AsNoTracking()
        join c in db.Classrooms.AsNoTracking() on cs.ClassroomId equals c.Id
        join u in db.Users.AsNoTracking() on cs.UserId equals u.Id
        where cs.UserId == studentId && c.IsActive && u.IsActive && u.AnonymizedAt == null
        select cs.UserId).AnyAsync(ct);

    private static string? NullIfBlank(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? MaskPhone(string? phone) => phone is null ? null : $"***{string.Concat(phone.Where(char.IsAsciiDigit))[^3..]}";

    private async Task<TuitionLevelsDto> GetLevelsAsync(CancellationToken ct)
    {
        var raw = await db.SystemSettings.AsNoTracking().Where(s => s.Key == LevelsSettingKey).Select(s => s.Value).SingleOrDefaultAsync(ct);
        if (raw is not null)
        {
            try
            {
                return JsonSerializer.Deserialize<TuitionLevelsDto>(raw, JsonSerializerOptions.Web) ?? FallbackLevels;
            }
            catch (JsonException)
            {
                // Giá trị hỏng: dùng mặc định
            }
        }

        return FallbackLevels;
    }

    private static decimal LevelFee(int level, TuitionLevelsDto levels) => level switch
    {
        1 => levels.Level1,
        2 => levels.Level2,
        3 => levels.Level3,
        _ => 0m,
    };

    private static decimal FeeOf(int level, TuitionPayment? payment, TuitionLevelsDto levels) =>
        level == 0 ? 0m : payment?.FeeOverride ?? LevelFee(level, levels);

    /// <summary>Các tháng (số tháng) từ đầu năm học / tháng vào lớp đến tháng đang xem mà chưa thu và học phí &gt; 0.</summary>
    private static List<int> OwedMonths(
        DateOnly joinedAt, int year, int month, int level, Dictionary<(int Year, int Month), TuitionPayment>? own, TuitionLevelsDto levels)
    {
        var start = SchoolYearStart(year, month);
        var join = (Year: joinedAt.Year, Month: joinedAt.Month);
        if (join.Year * 12 + join.Month > start.Year * 12 + start.Month)
        {
            start = join;
        }

        var owed = new List<int>();
        for (var (y, m) = start; y * 12 + m <= year * 12 + month; (y, m) = m == 12 ? (y + 1, 1) : (y, m + 1))
        {
            var p = own?.GetValueOrDefault((y, m));
            if (p?.IsPaid != true && FeeOf(level, p, levels) > 0)
            {
                owed.Add(m);
            }
        }

        return owed;
    }

    private static (int Year, int Month) SchoolYearStart(int year, int month) =>
        month >= SchoolYearStartMonth ? (year, SchoolYearStartMonth) : (year - 1, SchoolYearStartMonth);

    private static string LastName(string fullName) => fullName.Trim().Split(' ')[^1];

    private static Error? ValidatePeriod(int year, int month) =>
        year is < 2000 or > 2100 || month is < 1 or > 12
            ? Error.Validation("PERIOD_INVALID", "Tháng không hợp lệ.", "month")
            : null;

    private sealed record RosterClass(Guid Id, string Code, string Name);

    private sealed record RosterStudent(Guid Id, string FullName, string UserName, List<RosterClass> Classes, DateTime JoinedAt)
    {
        public List<string> ClassCodes { get; } = Classes.Select(c => c.Code).ToList();
    }
}
