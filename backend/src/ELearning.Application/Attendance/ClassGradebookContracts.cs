using ELearning.Domain.Enums;

namespace ELearning.Application.Attendance;

/// <summary>Một buổi (cột) của bảng điểm lớp: mọi buổi điểm danh của lớp trong tháng.</summary>
public sealed record ClassGradebookSessionDto(DateOnly SessionDate, string? Topic);

/// <summary>Ô của một học sinh trong một buổi: trạng thái điểm danh, điểm KTĐG, điểm BTVN (null = chưa có dòng điểm danh).</summary>
public sealed record ClassGradebookCellDto(AttendanceStatus? Status, decimal? AssessmentScore, decimal? HomeworkScore);

/// <summary>
/// Một dòng của bảng điểm lớp (D-74, docs/02-nghiep-vu.md mục 5.2d). <c>Cells</c> thẳng hàng với <see cref="ClassGradebookDto.Sessions"/>.
/// </summary>
public sealed record ClassGradebookStudentDto(
    Guid UserId,
    string UserName,
    string FullName,
    int Order,
    IReadOnlyList<ClassGradebookCellDto?> Cells,
    decimal? SessionAverage,
    decimal? FinalScore,
    decimal? MonthScore,
    int? Rank,
    int Absences);

public sealed record ClassGradebookDto(
    Guid ClassroomId,
    string ClassroomCode,
    string ClassroomName,
    int Year,
    int Month,
    IReadOnlyList<ClassGradebookSessionDto> Sessions,
    IReadOnlyList<ClassGradebookStudentDto> Students,
    decimal? ClassAverage);
