using ELearning.Application.Audit;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Application.Questions;
using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Shared;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.PracticeRoom;

public interface IPracticeRoomService
{
    Task<IReadOnlyList<PracticeSectionDto>> ListSectionsAsync(CancellationToken ct);

    Task<Result<PracticeSectionDto>> CreateAsync(CreatePracticeSectionRequest request, CancellationToken ct);

    Task<Result<PracticeSectionDto>> UpdateAsync(Guid sectionId, UpdatePracticeSectionRequest request, CancellationToken ct);

    Task<Result> DeleteAsync(Guid sectionId, CancellationToken ct);

    Task<Result<IReadOnlyList<PracticeSectionDto>>> ReorderSectionsAsync(ReorderPracticeSectionsRequest request, CancellationToken ct);

    Task<Result<PagedResult<PracticeRoomExamDto>>> ListExamsAsync(Guid sectionId, PracticeSectionExamQuery query, CancellationToken ct);

    /// <summary>Đề đã publish (đang mở hoặc đã đóng) để chọn thêm vào mục.</summary>
    Task<Result<PagedResult<PracticeRoomExamDto>>> ListCandidatesAsync(
        Guid sectionId, PracticeRoomCandidateQuery query, CancellationToken ct);

    Task<Result<PracticeSectionChangeDto>> AddExamsAsync(Guid sectionId, PracticeSectionExamIdsRequest request, CancellationToken ct);

    Task<Result<PracticeSectionChangeDto>> RemoveExamsAsync(Guid sectionId, PracticeSectionExamIdsRequest request, CancellationToken ct);

    Task<Result> MoveExamAsync(Guid sectionId, Guid examId, MovePracticeSectionExamRequest request, CancellationToken ct);
}

/// <summary>
/// Quản lý Phòng luyện (D-49, docs/02-nghiep-vu.md mục 4.6): các mục và đề trong từng mục.
/// Không đổi quyền dự thi, lượt thi hay điểm của đề.
/// </summary>
internal sealed class PracticeRoomService(
    IAppDbContext db,
    IAuditService audit,
    ICurrentUser currentUser,
    TimeProvider time,
    IValidator<CreatePracticeSectionRequest> createValidator,
    IValidator<UpdatePracticeSectionRequest> updateValidator,
    IValidator<PracticeSectionExamIdsRequest> examIdsValidator) : IPracticeRoomService
{
    private static readonly Error SectionNotFound =
        Error.NotFound(ErrorCodes.PracticeSectionNotFound, "Không tìm thấy mục của Phòng luyện.");

    private static readonly Error NameExists =
        Error.Conflict(ErrorCodes.PracticeSectionNameExists, "Đã có mục trùng tên.");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ----- Mục -----

    public async Task<IReadOnlyList<PracticeSectionDto>> ListSectionsAsync(CancellationToken ct)
    {
        var rows = await db.PracticeSections.AsNoTracking()
            .OrderBy(s => s.SortOrder).ThenBy(s => s.Name)
            .Take(PracticeSection.MaxSections)
            .Select(s => new { Section = s, ExamCount = db.PracticeSectionExams.Count(l => l.SectionId == s.Id) })
            .ToListAsync(ct);
        return rows.Select(r => ToDto(r.Section, r.ExamCount)).ToList();
    }

    public async Task<Result<PracticeSectionDto>> CreateAsync(CreatePracticeSectionRequest request, CancellationToken ct)
    {
        var errors = await createValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<PracticeSectionDto>.Failure(errors);
        }

        if (await db.PracticeSections.CountAsync(ct) >= PracticeSection.MaxSections)
        {
            return Error.Business(ErrorCodes.PracticeSectionLimit, $"Phòng luyện có tối đa {PracticeSection.MaxSections} mục.");
        }

        if (request.ParentId is { } parentId)
        {
            // Chỉ hai cấp: mục cha phải tồn tại và là mục gốc
            var parent = await db.PracticeSections.AsNoTracking().Where(s => s.Id == parentId)
                .Select(s => new { s.ParentId }).SingleOrDefaultAsync(ct);
            if (parent is null)
            {
                return SectionNotFound;
            }

            if (parent.ParentId is not null)
            {
                return Error.Business(ErrorCodes.PracticeSectionParentInvalid, "Mục con không thể chứa mục con khác.");
            }
        }

        if (await NameTakenAsync(request.Name, request.ParentId, null, ct))
        {
            return NameExists;
        }

        var last = await db.PracticeSections.Where(s => s.ParentId == request.ParentId).MaxAsync(s => (int?)s.SortOrder, ct) ?? -1;
        var section = PracticeSection.Create(
            request.Name, request.Description, request.IsActive, last + 1, request.ParentId, currentUser.RequiredUserId, Now);
        db.PracticeSections.Add(section);
        audit.Write(
            AuditActions.PracticeSectionCreated, nameof(PracticeSection), section.Id,
            newValue: new { section.Name, section.IsActive, section.ParentId });
        await db.SaveChangesAsync(ct);
        return ToDto(section, 0);
    }

    public async Task<Result<PracticeSectionDto>> UpdateAsync(Guid sectionId, UpdatePracticeSectionRequest request, CancellationToken ct)
    {
        var errors = await updateValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<PracticeSectionDto>.Failure(errors);
        }

        var section = await db.PracticeSections.SingleOrDefaultAsync(s => s.Id == sectionId, ct);
        if (section is null)
        {
            return SectionNotFound;
        }

        if (!db.TryApplyRowVersion(section, request.RowVersion))
        {
            return RowVersionExtensions.MissingRowVersion();
        }

        if (await NameTakenAsync(request.Name, section.ParentId, sectionId, ct))
        {
            return NameExists;
        }

        var old = new { section.Name, section.Description, section.IsActive };
        section.Update(request.Name, request.Description, request.IsActive, currentUser.RequiredUserId, Now);
        audit.Write(
            AuditActions.PracticeSectionUpdated, nameof(PracticeSection), section.Id,
            old, new { section.Name, section.Description, section.IsActive });
        await db.SaveChangesAsync(ct);
        return ToDto(section, await db.PracticeSectionExams.CountAsync(l => l.SectionId == sectionId, ct));
    }

    /// <summary>Xóa mục cùng danh sách đề của mục; đề, lượt thi và kết quả giữ nguyên.</summary>
    public async Task<Result> DeleteAsync(Guid sectionId, CancellationToken ct)
    {
        var section = await db.PracticeSections.Include(s => s.Exams).SingleOrDefaultAsync(s => s.Id == sectionId, ct);
        if (section is null)
        {
            return SectionNotFound;
        }

        if (await db.PracticeSections.AnyAsync(s => s.ParentId == sectionId, ct))
        {
            return Error.Business(ErrorCodes.PracticeSectionHasChildren, "Mục còn mục con. Hãy xóa các mục con trước.");
        }

        var examIds = section.Exams.OrderBy(e => e.SortOrder).Select(e => e.ExamId).ToList();
        db.PracticeSections.Remove(section);
        audit.Write(
            AuditActions.PracticeSectionDeleted, nameof(PracticeSection), section.Id,
            new { section.Name, ExamIds = examIds });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<PracticeSectionDto>>> ReorderSectionsAsync(
        ReorderPracticeSectionsRequest request, CancellationToken ct)
    {
        var sections = await db.PracticeSections.Where(s => s.ParentId == request.ParentId).ToListAsync(ct);
        var ids = request.SectionIds ?? [];
        if (ids.Count != sections.Count || ids.Distinct().Count() != ids.Count || sections.Any(s => !ids.Contains(s.Id)))
        {
            // Danh sách ở client đã cũ (có mục vừa thêm / xóa)
            return Error.Conflict(ErrorCodes.ConcurrencyConflict, "Danh sách mục đã thay đổi. Vui lòng tải lại.");
        }

        var old = sections.OrderBy(s => s.SortOrder).Select(s => s.Name).ToList();
        var byId = sections.ToDictionary(s => s.Id);
        for (var i = 0; i < ids.Count; i++)
        {
            byId[ids[i]].ChangeSortOrder(i, currentUser.RequiredUserId, Now);
        }

        audit.Write(
            AuditActions.PracticeSectionsReordered, nameof(PracticeSection),
            oldValue: old, newValue: ids.Select(id => byId[id].Name).ToList());
        await db.SaveChangesAsync(ct);
        return Result<IReadOnlyList<PracticeSectionDto>>.Success(await ListSectionsAsync(ct));
    }

    // ----- Đề trong mục -----

    public async Task<Result<PagedResult<PracticeRoomExamDto>>> ListExamsAsync(
        Guid sectionId, PracticeSectionExamQuery query, CancellationToken ct)
    {
        if (!await db.PracticeSections.AnyAsync(s => s.Id == sectionId, ct))
        {
            return SectionNotFound;
        }

        var exams = db.Exams.AsNoTracking()
            .Where(e => db.PracticeSectionExams.Any(l => l.SectionId == sectionId && l.ExamId == e.Id));
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = Like.Contains(query.Keyword);
            exams = exams.Where(e => EF.Functions.ILike(e.Code, kw) || EF.Functions.ILike(e.Name, kw));
        }

        exams = exams.OrderBy(e => db.PracticeSectionExams
                .Where(l => l.SectionId == sectionId && l.ExamId == e.Id).Select(l => l.SortOrder).FirstOrDefault())
            .ThenBy(e => e.Id);
        return await ToPageAsync(sectionId, exams, query, ct);
    }

    public async Task<Result<PagedResult<PracticeRoomExamDto>>> ListCandidatesAsync(
        Guid sectionId, PracticeRoomCandidateQuery query, CancellationToken ct)
    {
        if (!await db.PracticeSections.AnyAsync(s => s.Id == sectionId, ct))
        {
            return SectionNotFound;
        }

        var exams = db.Exams.AsNoTracking().Where(e => e.Status != ExamStatus.Draft && e.OwnerUserId == null);
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = Like.Contains(query.Keyword);
            exams = exams.Where(e => EF.Functions.ILike(e.Code, kw) || EF.Functions.ILike(e.Name, kw));
        }

        if (query.Kind is { } kind)
        {
            exams = exams.Where(e => e.Kind == kind);
        }

        if (query.Status is { } status)
        {
            exams = exams.Where(e => e.Status == status);
        }

        if (query.CategoryId is { } categoryId)
        {
            var family = await db.CategoryFamilyIdsAsync(categoryId, ct);
            exams = exams.Where(e => e.CategoryId != null && family.Contains(e.CategoryId.Value));
        }

        if (query.HideAdded)
        {
            exams = exams.Where(e => !db.PracticeSectionExams.Any(l => l.SectionId == sectionId && l.ExamId == e.Id));
        }

        if (query.Unplaced)
        {
            exams = exams.Where(e => !db.PracticeSectionExams.Any(l => l.ExamId == e.Id));
        }

        exams = exams.OrderByDescending(e => e.CreatedAt).ThenBy(e => e.Id);
        return await ToPageAsync(sectionId, exams, query, ct);
    }

    public async Task<Result<PracticeSectionChangeDto>> AddExamsAsync(
        Guid sectionId, PracticeSectionExamIdsRequest request, CancellationToken ct)
    {
        var errors = await examIdsValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<PracticeSectionChangeDto>.Failure(errors);
        }

        var section = await LoadWithExamsAsync(sectionId, ct);
        if (section is null)
        {
            return SectionNotFound;
        }

        var examIds = request.ExamIds.Distinct().ToList();
        var allowed = await db.Exams.CountAsync(e => examIds.Contains(e.Id) && e.Status != ExamStatus.Draft && e.OwnerUserId == null, ct);
        if (allowed != examIds.Count)
        {
            // Cả lô hoặc không: client đang giữ danh sách cũ, hoặc đề còn là nháp
            return Error.Business(ErrorCodes.PracticeRoomExamNotAllowed,
                "Có đề không tồn tại hoặc chưa publish nên không thêm được vào Phòng luyện.");
        }

        var added = section.AddExams(examIds, currentUser.RequiredUserId, Now);
        if (added.Count > 0)
        {
            audit.Write(
                AuditActions.PracticeSectionExamsChanged, nameof(PracticeSection), section.Id,
                newValue: new { section.Name, AddedExamIds = added });
            await db.SaveChangesAsync(ct);
        }

        return new PracticeSectionChangeDto(added.Count, section.Exams.Count);
    }

    public async Task<Result<PracticeSectionChangeDto>> RemoveExamsAsync(
        Guid sectionId, PracticeSectionExamIdsRequest request, CancellationToken ct)
    {
        var errors = await examIdsValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<PracticeSectionChangeDto>.Failure(errors);
        }

        var section = await LoadWithExamsAsync(sectionId, ct);
        if (section is null)
        {
            return SectionNotFound;
        }

        var removed = section.RemoveExams(request.ExamIds, currentUser.RequiredUserId, Now);
        if (removed.Count > 0)
        {
            audit.Write(
                AuditActions.PracticeSectionExamsChanged, nameof(PracticeSection), section.Id,
                new { section.Name, RemovedExamIds = removed });
            await db.SaveChangesAsync(ct);
        }

        return new PracticeSectionChangeDto(removed.Count, section.Exams.Count);
    }

    public async Task<Result> MoveExamAsync(
        Guid sectionId, Guid examId, MovePracticeSectionExamRequest request, CancellationToken ct)
    {
        var section = await LoadWithExamsAsync(sectionId, ct);
        if (section is null)
        {
            return SectionNotFound;
        }

        var revision = section.Revision;
        if (!section.MoveExam(examId, request.Position, currentUser.RequiredUserId, Now))
        {
            return Error.NotFound(ErrorCodes.PracticeSectionExamNotFound, "Đề không còn trong mục này.");
        }

        if (section.Revision != revision)
        {
            audit.Write(
                AuditActions.PracticeSectionExamsChanged, nameof(PracticeSection), section.Id,
                newValue: new { section.Name, MovedExamId = examId, request.Position });
            await db.SaveChangesAsync(ct);
        }

        return Result.Success();
    }

    // ----- Dùng chung -----

    private Task<PracticeSection?> LoadWithExamsAsync(Guid sectionId, CancellationToken ct) =>
        db.PracticeSections.Include(s => s.Exams).SingleOrDefaultAsync(s => s.Id == sectionId, ct);

    /// <summary>Tên trùng trong cùng mục cha (mục gốc so với các mục gốc khác).</summary>
    private Task<bool> NameTakenAsync(string name, Guid? parentId, Guid? exceptId, CancellationToken ct)
    {
        var key = name.Trim().ToLowerInvariant();
#pragma warning disable CA1304, CA1311, CA1862 // Dịch sang lower() của PostgreSQL
        return db.PracticeSections.AnyAsync(s => s.Id != exceptId && s.ParentId == parentId && s.Name.ToLower() == key, ct);
#pragma warning restore CA1304, CA1311, CA1862
    }

    private async Task<PagedResult<PracticeRoomExamDto>> ToPageAsync(
        Guid sectionId, IQueryable<Exam> ordered, PageRequest query, CancellationToken ct)
    {
        var total = await ordered.CountAsync(ct);
        var rows = await ordered.Skip(query.Skip).Take(query.PageSize)
            .Select(e => new
            {
                e.Id,
                e.Code,
                e.Name,
                e.Kind,
                e.Status,
                e.AccessMode,
                AssignmentCount = e.Assignments.Count,
                CategoryName = db.QuestionCategories.Where(c => c.Id == e.CategoryId).Select(c => c.Name).FirstOrDefault(),
                e.StartAt,
                e.EndAt,
                e.Slug,
                SortOrder = db.PracticeSectionExams
                    .Where(l => l.SectionId == sectionId && l.ExamId == e.Id).Select(l => (int?)l.SortOrder).FirstOrDefault(),
            })
            .ToListAsync(ct);

        var pageIds = rows.Select(r => r.Id).ToList();
        var others = (await (
                from link in db.PracticeSectionExams.AsNoTracking()
                join section in db.PracticeSections.AsNoTracking() on link.SectionId equals section.Id
                where pageIds.Contains(link.ExamId) && link.SectionId != sectionId
                orderby section.SortOrder, section.Name
                select new { link.ExamId, section.Name })
            .ToListAsync(ct))
            .ToLookup(x => x.ExamId, x => x.Name);

        // Vị trí = số đề đứng trước + 1 (đúng cả khi đang lọc theo từ khóa hoặc thứ tự có khoảng trống do xóa đề)
        var sortOrders = await db.PracticeSectionExams.AsNoTracking()
            .Where(l => l.SectionId == sectionId)
            .OrderBy(l => l.SortOrder).ThenBy(l => l.ExamId)
            .Select(l => l.ExamId)
            .ToListAsync(ct);
        var positions = sortOrders.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index + 1);

        var items = rows.Select(r => new PracticeRoomExamDto(
            r.Id, r.Code, r.Name, r.Kind, r.Status, r.AccessMode, r.AssignmentCount, r.CategoryName, r.StartAt, r.EndAt,
            r.SortOrder != null,
            positions.TryGetValue(r.Id, out var position) ? position : null,
            others[r.Id].ToList(), r.Slug)).ToList();
        return new PagedResult<PracticeRoomExamDto>(items, query.Page, query.PageSize, total);
    }

    private static PracticeSectionDto ToDto(PracticeSection section, int examCount) =>
        new(section.Id, section.Name, section.Description, section.IsActive, section.SortOrder, examCount,
            section.RowVersion.ToBase64(), section.ParentId);
}
