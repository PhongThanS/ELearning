namespace ELearning.Domain.Identity;

/// <summary>Danh sách permission chuẩn (docs/07-bao-mat.md mục 4.1). Mỗi mã là một policy.</summary>
public static class Permissions
{
    public const string UserView = "User.View";
    public const string UserCreate = "User.Create";
    public const string UserUpdate = "User.Update";
    public const string UserResetPassword = "User.ResetPassword";
    public const string UserAnonymize = "User.Anonymize";

    public const string GroupView = "Group.View";
    public const string GroupManage = "Group.Manage";

    public const string ClassView = "Class.View";
    public const string ClassManage = "Class.Manage";

    public const string RoleView = "Role.View";
    public const string RoleManage = "Role.Manage";
    public const string RoleAssign = "Role.Assign";

    public const string CategoryView = "Category.View";
    public const string CategoryManage = "Category.Manage";

    public const string QuestionView = "Question.View";
    public const string QuestionCreate = "Question.Create";
    public const string QuestionUpdate = "Question.Update";

    public const string ExamView = "Exam.View";
    public const string ExamCreate = "Exam.Create";
    public const string ExamUpdate = "Exam.Update";
    public const string ExamDelete = "Exam.Delete";
    public const string ExamPublish = "Exam.Publish";
    public const string ExamClose = "Exam.Close";
    public const string ExamAssign = "Exam.Assign";
    public const string ExamRegrade = "Exam.Regrade";

    public const string AttemptView = "Attempt.View";
    public const string AttemptManage = "Attempt.Manage";

    /// <summary>
    /// Chấm tay câu tự luận của học sinh các lớp mình chủ nhiệm (D-80, D-90); Attendance.ManageAll mở rộng ra mọi học sinh.
    /// </summary>
    public const string AttemptGrade = "Attempt.Grade";

    public const string ResultView = "Result.View";
    public const string ResultExport = "Result.Export";

    public const string ReportView = "Report.View";

    public const string AuditView = "Audit.View";

    public const string VideoView = "Video.View";
    public const string VideoManage = "Video.Manage";

    /// <summary>Điểm danh, chấm BTVN các lớp mình chủ nhiệm (D-31).</summary>
    public const string AttendanceTake = "Attendance.Take";

    /// <summary>Mở rộng Attendance.Take ra mọi lớp (không cần là giáo viên chủ nhiệm).</summary>
    public const string AttendanceManageAll = "Attendance.ManageAll";

    /// <summary>Gửi tin Zalo cho phụ huynh các lớp mình chủ nhiệm (D-45); Attendance.ManageAll mở rộng ra mọi lớp.</summary>
    public const string ZaloSend = "Zalo.Send";

    /// <summary>Xem danh sách câu hỏi bị học sinh báo lỗi và đánh dấu đã xử lý (D-46).</summary>
    public const string QuestionReportManage = "QuestionReport.Manage";

    /// <summary>Chấm công giáo viên, đơn giá và bảng lương (D-57).</summary>
    public const string PayrollManage = "Payroll.Manage";

    /// <summary>Kế toán: học phí theo lớp / học viên và sổ thu – chi (D-72).</summary>
    public const string AccountingManage = "Accounting.Manage";

    /// <summary>Xếp thời khóa biểu giảng dạy: phòng, ca, giáo viên, trợ giảng (D-57).</summary>
    public const string TimetableManage = "Timetable.Manage";

    /// <summary>Quản lý các mục của Phòng luyện và đề trong từng mục (D-49).</summary>
    public const string PracticeRoomManage = "PracticeRoom.Manage";

    /// <summary>Mã → tên hiển thị tiếng Việt, dùng khi seed.</summary>
    public static IReadOnlyDictionary<string, string> All { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [UserView] = "Xem người dùng",
        [UserCreate] = "Tạo người dùng",
        [UserUpdate] = "Sửa người dùng",
        [UserResetPassword] = "Đặt lại mật khẩu người dùng",
        [UserAnonymize] = "Ẩn danh hóa người dùng",
        [GroupView] = "Xem nhóm",
        [GroupManage] = "Quản lý nhóm",
        [ClassView] = "Xem lớp học",
        [ClassManage] = "Quản lý lớp học và học viên của lớp",
        [RoleView] = "Xem vai trò và quyền",
        [RoleManage] = "Quản lý vai trò",
        [RoleAssign] = "Gán vai trò cho người dùng",
        [CategoryView] = "Xem danh mục",
        [CategoryManage] = "Quản lý danh mục",
        [QuestionView] = "Xem câu hỏi",
        [QuestionCreate] = "Tạo câu hỏi",
        [QuestionUpdate] = "Sửa câu hỏi",
        [ExamView] = "Xem đề thi",
        [ExamCreate] = "Tạo đề thi",
        [ExamUpdate] = "Sửa đề thi",
        [ExamDelete] = "Xóa đề thi nháp",
        [ExamPublish] = "Publish đề thi",
        [ExamClose] = "Đóng / mở lại đề thi",
        [ExamAssign] = "Gán đề thi",
        [ExamRegrade] = "Sửa đáp án và chấm lại",
        [AttemptView] = "Xem lượt thi",
        [AttemptManage] = "Thao tác trên lượt thi",
        [AttemptGrade] = "Chấm tay câu tự luận",
        [ResultView] = "Xem kết quả",
        [ResultExport] = "Export kết quả",
        [ReportView] = "Xem báo cáo",
        [AuditView] = "Xem audit log",
        [VideoView] = "Xem video bài giảng",
        [VideoManage] = "Quản lý video bài giảng",
        [AttendanceTake] = "Điểm danh lớp mình chủ nhiệm",
        [AttendanceManageAll] = "Điểm danh mọi lớp (cần kèm Attendance.Take)",
        [ZaloSend] = "Gửi tin Zalo cho phụ huynh lớp mình chủ nhiệm",
        [QuestionReportManage] = "Xem và xử lý câu hỏi bị báo lỗi",
        [PayrollManage] = "Chấm công và tính lương giáo viên",
        [AccountingManage] = "Kế toán: học phí và sổ thu – chi",
        [TimetableManage] = "Xếp thời khóa biểu giảng dạy",
        [PracticeRoomManage] = "Quản lý Phòng luyện (mục và đề trong mục)",
    };

    /// <summary>
    /// Quyền mặc định của vai trò TEACHER: chỉ được cấp đúng lúc permission được tạo lần đầu,
    /// nên admin bỏ quyền khỏi vai trò thì lần seed sau không cấp lại.
    /// </summary>
    public static IReadOnlyList<string> TeacherDefaults { get; } = [AttendanceTake, ZaloSend, AttemptGrade];
}
