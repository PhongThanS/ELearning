using ELearning.Application.Audit;
using ELearning.Application.Auth;
using ELearning.Application.Common;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Attendance;
using ELearning.Domain.Enums;
using ELearning.Domain.Identity;
using ELearning.Shared;
using ELearning.Shared.Paging;
using ELearning.Shared.Results;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace ELearning.Application.Users;

public interface IUserService
{
    Task<PagedResult<UserListItemDto>> ListAsync(UserListQuery query, CancellationToken ct);

    Task<Result<UserDetailDto>> GetAsync(Guid id, CancellationToken ct);

    Task<Result<UserWithPasswordDto>> CreateAsync(CreateUserRequest request, CancellationToken ct);

    Task<Result<UserDetailDto>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken ct);

    Task<Result<UserDetailDto>> SetStatusAsync(Guid id, SetUserStatusRequest request, CancellationToken ct);

    Task<Result<UserDetailDto>> UpdateContactAsync(Guid id, UpdateUserContactRequest request, CancellationToken ct);

    Task<Result<BulkUserStatusResult>> BulkSetStatusAsync(BulkSetUserStatusRequest request, CancellationToken ct);

    Task<Result<UserDetailDto>> SetRolesAsync(Guid id, SetUserRolesRequest request, CancellationToken ct);

    Task<Result<UserWithPasswordDto>> ResetPasswordAsync(Guid id, CancellationToken ct);

    Task<Result<UserDetailDto>> AnonymizeAsync(Guid id, ReasonRequest request, CancellationToken ct);
}

/// <summary>Quản trị người dùng (docs/05-api.md mục 6.2).</summary>
internal sealed class UserService(
    IAppDbContext db,
    IPasswordHasher passwordHasher,
    IUserAccessService userAccess,
    IAuditService audit,
    ICurrentUser currentUser,
    TimeProvider time,
    IValidator<CreateUserRequest> createValidator,
    IValidator<UpdateUserRequest> updateValidator,
    IValidator<ReasonRequest> reasonValidator) : IUserService
{
    private static readonly Error UserNotFound = Error.NotFound(message: "Không tìm thấy người dùng.");

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<PagedResult<UserListItemDto>> ListAsync(UserListQuery query, CancellationToken ct)
    {
        var users = db.Users.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var kw = Like.Contains(query.Keyword);
            users = users.Where(u => EF.Functions.ILike(u.UserName, kw) || EF.Functions.ILike(u.Email, kw)
                || EF.Functions.ILike(u.FullName, kw));
        }

        if (!string.IsNullOrWhiteSpace(query.RoleCode))
        {
            var roleCode = query.RoleCode.Trim().ToUpperInvariant();
            users = users.Where(u => u.Roles.Any(r => r.Role.Code == roleCode));
        }

        if (query.GroupId is { } groupId)
        {
            users = users.Where(u => db.UserGroupMembers.Any(m => m.GroupId == groupId && m.UserId == u.Id));
        }

        if (query.ClassroomId is { } classroomId)
        {
            users = users.Where(u => db.ClassroomStudents.Any(s => s.ClassroomId == classroomId && s.UserId == u.Id)
                || db.Classrooms.Any(c => c.Id == classroomId && c.HomeroomTeacherId == u.Id));
        }

        if (query.IsActive is { } isActive)
        {
            users = users.Where(u => u.IsActive == isActive);
        }

        users = (query.SortBy?.ToLowerInvariant(), query.SortDescending) switch
        {
            ("fullname", false) => users.OrderBy(u => EF.Functions.Collate(u.FullName, VietnameseText.Collation)).ThenBy(u => u.Id),
            ("fullname", true) => users.OrderByDescending(u => EF.Functions.Collate(u.FullName, VietnameseText.Collation)).ThenBy(u => u.Id),
            ("email", false) => users.OrderBy(u => u.Email),
            ("email", true) => users.OrderByDescending(u => u.Email),
            ("createdat", false) => users.OrderBy(u => u.CreatedAt).ThenBy(u => u.Id),
            ("createdat", true) => users.OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id),
            ("lastloginat", false) => users.OrderBy(u => u.LastLoginAt).ThenBy(u => u.Id),
            ("lastloginat", true) => users.OrderByDescending(u => u.LastLoginAt).ThenBy(u => u.Id),
            (_, true) => users.OrderByDescending(u => u.UserName),
            _ => users.OrderBy(u => u.UserName),
        };

        var total = await users.CountAsync(ct);
        var now = Now;
        var items = await users
            .Skip(query.Skip).Take(query.PageSize)
            .Select(u => new UserListItemDto(
                u.Id,
                u.UserName,
                u.Email,
                u.FullName,
                u.IsActive,
                u.LockoutEnd != null && u.LockoutEnd > now,
                u.Roles.Select(r => r.Role.Code).OrderBy(c => c).ToList(),
                u.LastLoginAt,
                u.CreatedAt,
                // Lớp học: lớp học viên đang học và lớp giáo viên chủ nhiệm
                db.Classrooms
                    .Where(c => c.HomeroomTeacherId == u.Id || db.ClassroomStudents.Any(s => s.ClassroomId == c.Id && s.UserId == u.Id))
                    .OrderBy(c => c.Name)
                    .Select(c => new RefDto(c.Id, c.Code, c.Name))
                    .ToList()))
            .ToListAsync(ct);

        return new PagedResult<UserListItemDto>(items, query.Page, query.PageSize, total);
    }

    public async Task<Result<UserDetailDto>> GetAsync(Guid id, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id, ct);
        return user is null ? UserNotFound : await ToDetailAsync(user, ct);
    }

    public async Task<Result<UserWithPasswordDto>> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        var errors = await createValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<UserWithPasswordDto>.Failure(errors);
        }

        if (await db.FindDuplicateUserAsync(request.UserName, request.Email, null, ct) is { } duplicate)
        {
            return duplicate;
        }

        var roleIds = request.RoleIds is { Count: > 0 }
            ? request.RoleIds.Distinct().ToList()
            : [await db.Roles.Where(r => r.Code == Role.StudentCode).Select(r => r.Id).SingleAsync(ct)];
        if (await db.Roles.CountAsync(r => roleIds.Contains(r.Id), ct) != roleIds.Count)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có vai trò không tồn tại.", "roleIds");
        }

        var groupIds = request.GroupIds?.Distinct().ToList() ?? [];
        var groups = await db.UserGroups.Include(g => g.Members).Where(g => groupIds.Contains(g.Id)).ToListAsync(ct);
        if (groups.Count != groupIds.Count)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có nhóm không tồn tại.", "groupIds");
        }

        var temporaryPassword = request.Password is null ? PasswordRules.GenerateTemporary() : null;
        var user = new User(request.UserName, request.Email, request.FullName, Now);
        user.SetPassword(passwordHasher.Hash(user, request.Password ?? temporaryPassword!), temporaryPassword is not null, Now);
        user.SetRoles(roleIds, Now);
        db.Users.Add(user);
        groups.ForEach(g => g.AddMembers([user.Id], Now));

        audit.Write(
            AuditActions.UserCreated,
            nameof(User),
            user.Id,
            newValue: new { user.UserName, user.Email, user.FullName, RoleIds = roleIds, GroupIds = groupIds });
        await db.SaveChangesAsync(ct);

        return new UserWithPasswordDto(await ToDetailAsync(user, ct), temporaryPassword);
    }

    public async Task<Result<UserDetailDto>> UpdateAsync(Guid id, UpdateUserRequest request, CancellationToken ct)
    {
        var errors = await updateValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<UserDetailDto>.Failure(errors);
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return UserNotFound;
        }

        if (!db.TryApplyRowVersion(user, request.RowVersion))
        {
            return RowVersionExtensions.MissingRowVersion();
        }

        if (await db.FindDuplicateUserAsync(null, request.Email, id, ct) is { } duplicate)
        {
            return duplicate;
        }

        var old = new { user.Email, user.FullName };
        user.UpdateProfile(request.Email, request.FullName, Now);
        audit.Write(AuditActions.UserUpdated, nameof(User), user.Id, old, new { user.Email, user.FullName });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(user, ct);
    }

    public async Task<Result<UserDetailDto>> SetStatusAsync(Guid id, SetUserStatusRequest request, CancellationToken ct)
    {
        if (id == currentUser.UserId)
        {
            return Error.Business(ErrorCodes.CannotModifySelf, "Không thể thay đổi trạng thái tài khoản của chính mình.");
        }

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return UserNotFound;
        }

        var wasActive = user.IsActive;
        user.SetActive(request.IsActive, Now);
        if (!request.IsActive)
        {
            await db.RevokeAllRefreshTokensAsync(user.Id, RefreshTokenRevokedReason.UserDisabled, Now, ct);
        }

        if (wasActive != request.IsActive)
        {
            audit.Write(
                AuditActions.UserStatusChanged,
                nameof(User),
                user.Id,
                new { IsActive = wasActive },
                new { request.IsActive },
                request.Reason);
        }

        await db.SaveChangesAsync(ct);
        userAccess.Invalidate(user.Id);
        return await ToDetailAsync(user, ct);
    }

    public async Task<Result<UserDetailDto>> UpdateContactAsync(Guid id, UpdateUserContactRequest request, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return UserNotFound;
        }

        if (user.IsAnonymized)
        {
            return Error.Business(ErrorCodes.UserAnonymized, "Người dùng đã bị ẩn danh hóa.");
        }

        var errors = new List<Error>();
        if (!string.IsNullOrWhiteSpace(request.StudentPhone) && !StudentContact.IsValidPhone(request.StudentPhone.Trim()))
        {
            errors.Add(Error.Validation("PHONE_INVALID", "Số điện thoại học sinh không hợp lệ (8–20 ký tự: chữ số, +, khoảng trắng, dấu chấm, gạch ngang).", "studentPhone"));
        }

        if (!string.IsNullOrWhiteSpace(request.ParentPhone) && !StudentContact.IsValidPhone(request.ParentPhone.Trim()))
        {
            errors.Add(Error.Validation("PHONE_INVALID", "Số điện thoại phụ huynh không hợp lệ (8–20 ký tự: chữ số, +, khoảng trắng, dấu chấm, gạch ngang).", "parentPhone"));
        }

        if (request.ParentName?.Trim().Length > StudentContact.MaxParentNameLength)
        {
            errors.Add(Error.Validation("PARENT_NAME_TOO_LONG", $"Tên phụ huynh tối đa {StudentContact.MaxParentNameLength} ký tự.", "parentName"));
        }

        if (errors.Count > 0)
        {
            return Result<UserDetailDto>.Failure(errors);
        }

        var contact = await db.StudentContacts.SingleOrDefaultAsync(c => c.UserId == id, ct);
        if (contact is null)
        {
            contact = new StudentContact(id);
            db.StudentContacts.Add(contact);
        }

        var old = new { contact.StudentPhone, contact.ParentName, contact.ParentPhone };
        contact.Update(request.ParentName, request.ParentPhone, request.StudentPhone, currentUser.RequiredUserId, Now);
        audit.Write(AuditActions.StudentContactUpdated, "User", id, old, new { contact.StudentPhone, contact.ParentName, contact.ParentPhone });
        await db.SaveChangesAsync(ct);
        return await ToDetailAsync(user, ct);
    }

    public async Task<Result<BulkUserStatusResult>> BulkSetStatusAsync(BulkSetUserStatusRequest request, CancellationToken ct)
    {
        var ids = (request.UserIds ?? []).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Chưa chọn tài khoản nào.", "userIds");
        }

        if (ids.Count > BulkSetUserStatusRequest.MaxUsers)
        {
            return Error.Validation(
                ErrorCodes.ValidationFailed, $"Mỗi lần chỉ khóa / mở khóa tối đa {BulkSetUserStatusRequest.MaxUsers} tài khoản.", "userIds");
        }

        // Không tự khóa chính mình (giống thao tác từng tài khoản)
        var targetIds = ids.Where(id => id != currentUser.UserId).ToList();
        var users = await db.Users.Where(u => targetIds.Contains(u.Id)).ToListAsync(ct);
        var changed = new List<User>();
        var unchanged = 0;
        foreach (var user in users)
        {
            if (user.IsActive == request.IsActive)
            {
                unchanged++;
                continue;
            }

            if (request.IsActive && user.IsAnonymized)
            {
                continue;
            }

            user.SetActive(request.IsActive, Now);
            changed.Add(user);
            audit.Write(
                AuditActions.UserStatusChanged,
                nameof(User),
                user.Id,
                new { IsActive = !request.IsActive },
                new { request.IsActive, Bulk = true },
                request.Reason);
        }

        if (!request.IsActive && changed.Count > 0)
        {
            // Khóa: thu hồi mọi phiên đăng nhập còn hiệu lực của các tài khoản vừa khóa
            var changedIds = changed.Select(u => u.Id).ToList();
            var tokens = await db.RefreshTokens
                .Where(t => changedIds.Contains(t.UserId) && t.RevokedAt == null && t.ExpiresAt > Now)
                .ToListAsync(ct);
            tokens.ForEach(t => t.Revoke(RefreshTokenRevokedReason.UserDisabled, Now));
        }

        await db.SaveChangesAsync(ct);
        changed.ForEach(u => userAccess.Invalidate(u.Id));
        return new BulkUserStatusResult(changed.Count, unchanged, ids.Count - changed.Count - unchanged);
    }

    public async Task<Result<UserDetailDto>> SetRolesAsync(Guid id, SetUserRolesRequest request, CancellationToken ct)
    {
        var roleIds = request.RoleIds.Distinct().ToList();
        var roles = await db.Roles.Where(r => roleIds.Contains(r.Id)).ToListAsync(ct);
        if (roles.Count != roleIds.Count)
        {
            return Error.Validation(ErrorCodes.ValidationFailed, "Có vai trò không tồn tại.", "roleIds");
        }

        var user = await db.Users.Include(u => u.Roles).ThenInclude(r => r.Role).SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return UserNotFound;
        }

        if (id == currentUser.UserId && user.Roles.Any(r => r.Role.Code == Role.AdminCode)
            && roles.TrueForAll(r => r.Code != Role.AdminCode))
        {
            return Error.Business(ErrorCodes.CannotModifySelf, "Không thể tự gỡ vai trò ADMIN của chính mình.");
        }

        var oldCodes = user.Roles.Select(r => r.Role.Code).Order(StringComparer.Ordinal).ToList();
        user.SetRoles(roleIds, Now);
        await db.RevokeAllRefreshTokensAsync(user.Id, RefreshTokenRevokedReason.Admin, Now, ct);
        audit.Write(
            AuditActions.UserRolesChanged,
            nameof(User),
            user.Id,
            new { Roles = oldCodes },
            new { Roles = roles.Select(r => r.Code).Order(StringComparer.Ordinal).ToList() });
        await db.SaveChangesAsync(ct);
        userAccess.Invalidate(user.Id);
        return await ToDetailAsync(user, ct);
    }

    public async Task<Result<UserWithPasswordDto>> ResetPasswordAsync(Guid id, CancellationToken ct)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return UserNotFound;
        }

        if (user.IsAnonymized)
        {
            return Error.Business(ErrorCodes.UserAnonymized, "Người dùng đã bị ẩn danh hóa.");
        }

        var temporaryPassword = PasswordRules.GenerateTemporary();
        user.SetPassword(passwordHasher.Hash(user, temporaryPassword), mustChangePassword: true, Now);
        await db.RevokeAllRefreshTokensAsync(user.Id, RefreshTokenRevokedReason.Admin, Now, ct);
        audit.Write(AuditActions.PasswordResetByAdmin, nameof(User), user.Id);
        await db.SaveChangesAsync(ct);
        userAccess.Invalidate(user.Id);
        return new UserWithPasswordDto(await ToDetailAsync(user, ct), temporaryPassword);
    }

    public async Task<Result<UserDetailDto>> AnonymizeAsync(Guid id, ReasonRequest request, CancellationToken ct)
    {
        var errors = await reasonValidator.ValidateToErrorsAsync(request, ct);
        if (errors.Count > 0)
        {
            return Result<UserDetailDto>.Failure(errors);
        }

        if (id == currentUser.UserId)
        {
            return Error.Business(ErrorCodes.CannotModifySelf, "Không thể ẩn danh hóa tài khoản của chính mình.");
        }

        var user = await db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Id == id, ct);
        if (user is null)
        {
            return UserNotFound;
        }

        if (user.IsAnonymized)
        {
            return Error.Business(ErrorCodes.UserAnonymized, "Người dùng đã bị ẩn danh hóa.");
        }

        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            user.Anonymize(Now);
            await db.RevokeAllRefreshTokensAsync(user.Id, RefreshTokenRevokedReason.UserDisabled, Now, ct);
            audit.Write(AuditActions.UserAnonymized, nameof(User), user.Id, reason: request.Reason);
            await db.SaveChangesAsync(ct);

            // Xóa dấu vết IP / user agent (docs/07-bao-mat.md mục 11)
            await db.RefreshTokens.Where(t => t.UserId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatedByIp, (string?)null).SetProperty(t => t.UserAgent, (string?)null), ct);
            await db.ExamAttempts.Where(a => a.UserId == id)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(a => a.StartedIp, (string?)null)
                        .SetProperty(a => a.SubmittedIp, (string?)null)
                        .SetProperty(a => a.StartedUserAgent, (string?)null),
                    ct);
            await db.AttemptEvents.Where(e => db.ExamAttempts.Any(a => a.Id == e.AttemptId && a.UserId == id))
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.IpAddress, (string?)null), ct);
            await db.AuditLogs.Where(a => a.UserId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.IpAddress, (string?)null).SetProperty(a => a.UserAgent, (string?)null), ct);
            // Liên hệ phụ huynh là dữ liệu cá nhân (D-31)
            await db.StudentContacts.Where(c => c.UserId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.ParentName, (string?)null).SetProperty(c => c.ParentPhone, (string?)null)
                    .SetProperty(c => c.StudentPhone, (string?)null), ct);
            // Tin Zalo gửi phụ huynh (D-45): hủy tin chưa gửi, xóa số điện thoại, tên và nội dung đã soạn khỏi mọi tin
            await db.ZaloMessages.Where(m => m.StudentId == id && m.Status == ZaloMessageStatus.Pending)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, ZaloMessageStatus.Cancelled), ct);
            await db.ZaloMessages.Where(m => m.StudentId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Phone, "ANONYMIZED").SetProperty(m => m.RecipientName, (string?)null)
                    .SetProperty(m => m.TemplateData, "{}"), ct);

            await tx.CommitAsync(ct);
        });

        userAccess.Invalidate(user.Id);
        return await ToDetailAsync(user, ct);
    }

    private async Task<UserDetailDto> ToDetailAsync(User user, CancellationToken ct)
    {
        var roles = await db.UserRoles.AsNoTracking().Where(ur => ur.UserId == user.Id)
            .Select(ur => new RefDto(ur.Role.Id, ur.Role.Code, ur.Role.Name)).ToListAsync(ct);
        var groups = await db.UserGroupMembers.AsNoTracking().Where(m => m.UserId == user.Id)
            .Join(db.UserGroups, m => m.GroupId, g => g.Id, (m, g) => new RefDto(g.Id, g.Code, g.Name))
            .ToListAsync(ct);
        var contact = await db.StudentContacts.AsNoTracking().Where(c => c.UserId == user.Id)
            .Select(c => new { c.StudentPhone, c.ParentName, c.ParentPhone }).SingleOrDefaultAsync(ct);

        return new UserDetailDto(
            user.Id,
            user.UserName,
            user.Email,
            user.FullName,
            user.IsActive,
            user.MustChangePassword,
            user.LockoutEnd,
            user.LastLoginAt,
            user.AnonymizedAt,
            user.CreatedAt,
            user.UpdatedAt,
            roles.OrderBy(r => r.Code, StringComparer.Ordinal).ToList(),
            groups.OrderBy(g => g.Code, StringComparer.Ordinal).ToList(),
            user.RowVersion.ToBase64(),
            contact?.StudentPhone,
            contact?.ParentName,
            contact?.ParentPhone);
    }
}
