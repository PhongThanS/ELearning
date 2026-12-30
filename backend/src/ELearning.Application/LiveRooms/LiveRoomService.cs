using ELearning.Application.Audit;
using ELearning.Application.Common.Abstractions;
using ELearning.Domain.Classes;
using ELearning.Domain.Identity;
using ELearning.Shared;
using ELearning.Shared.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ELearning.Application.LiveRooms;

/// <param name="HasRoom">Lớp đã có phòng Zoom chưa.</param>
/// <param name="JoinUrl">Link mở bằng ứng dụng Zoom.</param>
/// <param name="CanManage">Được đặt / đổi phòng Zoom của lớp.</param>
/// <param name="Embedded">Máy chủ đã khai báo ứng dụng Zoom nên học được ngay trong trang web.</param>
/// <param name="Passcode">Chỉ trả cho người quản lý phòng, để sửa.</param>
public sealed record LiveRoomDto(
    Guid ClassroomId, string ClassroomName, bool HasRoom, string? MeetingNumber, string? JoinUrl, bool CanManage, bool Embedded, string? Passcode);

/// <summary>Lớp có phòng Zoom của học viên đang đăng nhập.</summary>
public sealed record MyLiveRoomDto(Guid ClassroomId, string ClassroomName);

public sealed record SetLiveRoomRequest(string? Link, string? Passcode);

/// <summary>Dữ liệu để Zoom Meeting SDK vào phòng. Không bao giờ chứa ClientSecret.</summary>
public sealed record LiveRoomJoinDto(string Signature, string MeetingNumber, string Passcode, string UserName);

public interface ILiveRoomService
{
    Task<IReadOnlyList<MyLiveRoomDto>> ListMineAsync(CancellationToken ct);

    Task<Result<LiveRoomDto>> GetAsync(Guid classroomId, CancellationToken ct);

    Task<Result<LiveRoomDto>> SetAsync(Guid classroomId, SetLiveRoomRequest request, CancellationToken ct);

    Task<Result<LiveRoomDto>> RemoveAsync(Guid classroomId, CancellationToken ct);

    Task<Result<LiveRoomJoinDto>> JoinAsync(Guid classroomId, CancellationToken ct);
}

/// <summary>
/// Phòng học Zoom của lớp (D-109). Quản lý phòng: người có Class.Manage hoặc Attendance.ManageAll, và giáo viên chủ nhiệm của lớp.
/// Vào phòng: người quản lý và học viên của lớp đang hoạt động. Người khác nhận 404.
/// </summary>
internal sealed class LiveRoomService(
    IAppDbContext db,
    IAuditService audit,
    ICurrentUser currentUser,
    IUserAccessService userAccess,
    TimeProvider time,
    IZoomSettingService zoomSetting,
    IOptions<ZoomOptions> zoomOptions) : ILiveRoomService
{
    private const int MaxRooms = 100;

    private static readonly Error ClassroomNotFound = Error.NotFound(ErrorCodes.ClassroomNotFound, "Không tìm thấy lớp học.");

    public async Task<IReadOnlyList<MyLiveRoomDto>> ListMineAsync(CancellationToken ct)
    {
        var userId = currentUser.RequiredUserId;
        return await db.Classrooms.AsNoTracking()
            .Where(c => c.IsActive && c.Students.Any(s => s.UserId == userId) && db.ClassroomZoomRooms.Any(r => r.ClassroomId == c.Id))
            .OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Take(MaxRooms)
            .Select(c => new MyLiveRoomDto(c.Id, c.Name))
            .ToListAsync(ct);
    }

    public async Task<Result<LiveRoomDto>> GetAsync(Guid classroomId, CancellationToken ct) =>
        await FindAccessAsync(classroomId, ct) is { } access
            ? await ToDtoAsync(access, await db.ClassroomZoomRooms.AsNoTracking().SingleOrDefaultAsync(r => r.ClassroomId == classroomId, ct), ct)
            : ClassroomNotFound;

    public async Task<Result<LiveRoomDto>> SetAsync(Guid classroomId, SetLiveRoomRequest request, CancellationToken ct)
    {
        if (await FindAccessAsync(classroomId, ct) is not { } access)
        {
            return ClassroomNotFound;
        }

        if (!access.CanManage)
        {
            return Error.Forbidden();
        }

        if (ClassroomZoomRoom.Parse(request.Link) is null)
        {
            return Error.Validation(
                "ZOOM_LINK_INVALID", "Link Zoom không đúng. Dùng link mời dạng https://zoom.us/j/… hoặc số phòng 9–11 chữ số.", "link");
        }

        if (request.Passcode?.Trim().Length > ClassroomZoomRoom.MaxPasscodeLength)
        {
            return Error.Validation("ZOOM_PASSCODE_TOO_LONG", $"Mật mã phòng tối đa {ClassroomZoomRoom.MaxPasscodeLength} ký tự.", "passcode");
        }

        var room = await db.ClassroomZoomRooms.SingleOrDefaultAsync(r => r.ClassroomId == classroomId, ct);
        var oldNumber = room?.MeetingNumber;
        if (room is null)
        {
            room = new ClassroomZoomRoom(classroomId);
            db.ClassroomZoomRooms.Add(room);
        }

        room.Update(request.Link!, request.Passcode, currentUser.RequiredUserId, time.GetUtcNow().UtcDateTime);
        // Không ghi mật mã vào nhật ký
        audit.Write(AuditActions.ClassroomZoomRoomChanged, nameof(Classroom), classroomId, new { MeetingNumber = oldNumber }, new { room.MeetingNumber });
        await db.SaveChangesAsync(ct);
        return await ToDtoAsync(access, room, ct);
    }

    public async Task<Result<LiveRoomDto>> RemoveAsync(Guid classroomId, CancellationToken ct)
    {
        if (await FindAccessAsync(classroomId, ct) is not { } access)
        {
            return ClassroomNotFound;
        }

        if (!access.CanManage)
        {
            return Error.Forbidden();
        }

        var room = await db.ClassroomZoomRooms.SingleOrDefaultAsync(r => r.ClassroomId == classroomId, ct);
        if (room is not null)
        {
            db.ClassroomZoomRooms.Remove(room);
            audit.Write(AuditActions.ClassroomZoomRoomChanged, nameof(Classroom), classroomId, new { room.MeetingNumber }, new { MeetingNumber = (string?)null });
            await db.SaveChangesAsync(ct);
        }

        return await ToDtoAsync(access, null, ct);
    }

    public async Task<Result<LiveRoomJoinDto>> JoinAsync(Guid classroomId, CancellationToken ct)
    {
        if (await FindAccessAsync(classroomId, ct) is null)
        {
            return ClassroomNotFound;
        }

        var room = await db.ClassroomZoomRooms.AsNoTracking().SingleOrDefaultAsync(r => r.ClassroomId == classroomId, ct);
        if (room is null)
        {
            return Error.NotFound(ErrorCodes.LiveRoomNotFound, "Lớp chưa có phòng Zoom.");
        }

        if (await zoomSetting.GetCredentialsAsync(ct) is not { } credentials)
        {
            return Error.Business(ErrorCodes.ZoomNotConfigured, "Hệ thống chưa kết nối Zoom. Hãy mở bằng ứng dụng Zoom.");
        }

        var userId = currentUser.RequiredUserId;
        var fullName = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.FullName).SingleAsync(ct);
        var signature = ZoomSignature.Create(credentials, zoomOptions.Value.SignatureHours, room.MeetingNumber, time.GetUtcNow());
        return new LiveRoomJoinDto(signature, room.MeetingNumber, room.JoinPasscode ?? "", fullName);
    }

    private async Task<Access?> FindAccessAsync(Guid classroomId, CancellationToken ct)
    {
        var userId = currentUser.RequiredUserId;
        var classroom = await db.Classrooms.AsNoTracking().Where(c => c.Id == classroomId)
            .Select(c => new { c.Id, c.Name, c.IsActive, c.HomeroomTeacherId, IsStudent = c.Students.Any(s => s.UserId == userId) })
            .SingleOrDefaultAsync(ct);
        if (classroom is null)
        {
            return null;
        }

        var permissions = (await userAccess.GetAsync(userId, ct))?.Permissions;
        var canManage = classroom.HomeroomTeacherId == userId
            || permissions?.Contains(Permissions.ClassManage) == true
            || permissions?.Contains(Permissions.AttendanceManageAll) == true;
        return canManage || (classroom.IsStudent && classroom.IsActive) ? new Access(classroom.Id, classroom.Name, canManage) : null;
    }

    private async Task<LiveRoomDto> ToDtoAsync(Access access, ClassroomZoomRoom? room, CancellationToken ct) =>
        new(access.ClassroomId, access.ClassroomName, room is not null, room?.MeetingNumber, room?.JoinUrl, access.CanManage,
            await zoomSetting.GetCredentialsAsync(ct) is not null, access.CanManage ? room?.Passcode : null);

    private sealed record Access(Guid ClassroomId, string ClassroomName, bool CanManage);
}
