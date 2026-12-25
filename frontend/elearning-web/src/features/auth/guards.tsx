import type { ReactNode } from "react";
import { Navigate, Outlet, useLocation, useParams } from "react-router";
import { Alert, Button } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { Loading } from "../../components/common/Feedback";
import { Permissions, StudentRole } from "../../constants/permissions";
import { useAuth, type LoginRedirectState } from "./useAuth";

/**
 * Bảo vệ route chỉ phục vụ UX; backend luôn kiểm tra quyền (docs/06-frontend.md mục 1).
 * mustChangePassword → mọi route khác chuyển về /change-password.
 */
export function RequireAuth({ children }: { children?: ReactNode }) {
  const { status, user, sessionEnd } = useAuth();
  const location = useLocation();

  if (status === "loading") {
    return <Loading />;
  }
  if (status === "unavailable") {
    return <ServerUnavailable />;
  }
  if (status === "anonymous" || !user) {
    // Chủ động đăng xuất: không nhớ trang cũ (người đăng nhập tiếp theo có thể là người khác).
    const state: LoginRedirectState | undefined =
      sessionEnd?.reason === "LOGOUT"
        ? undefined
        : { from: location.pathname + location.search, userId: sessionEnd?.reason === "EXPIRED" ? sessionEnd.userId : null };
    return <Navigate to="/login" replace state={state} />;
  }
  if (user.mustChangePassword && location.pathname !== "/change-password") {
    return <Navigate to="/change-password" replace />;
  }
  return children ?? <Outlet />;
}

export function RequirePermission({ permission, children }: { permission: string; children?: ReactNode }) {
  const { hasPermission } = useAuth();
  return hasPermission(permission) ? (children ?? <Outlet />) : <Forbidden />;
}

export function RequireStudent({ children }: { children?: ReactNode }) {
  const { hasRole } = useAuth();
  return hasRole(StudentRole) ? (children ?? <Outlet />) : <Forbidden />;
}

/**
 * Email bài nộp dẫn tới tab chấm trong trang đề (?tab=essays), trang đó cần Exam.View. Giáo viên chỉ có quyền chấm
 * được đưa sang trang Chấm tự luận của đúng đề (D-90).
 */
export function EssayLinkRedirect({ children }: { children: ReactNode }) {
  const { hasPermission } = useAuth();
  const { id } = useParams();
  const essayLink = new URLSearchParams(useLocation().search).get("tab") === "essays";
  return essayLink && !hasPermission(Permissions.ExamView) && hasPermission(Permissions.AttemptGrade) ? (
    <Navigate to={`/admin/essay-grading/${id}`} replace />
  ) : (
    children
  );
}

/** Chưa gọi được máy chủ khi mở trang: giữ nguyên địa chỉ (ví dụ trang làm bài), tự thử lại ở AuthProvider. */
function ServerUnavailable() {
  const { t } = useTranslation();
  const { retrySession } = useAuth();
  return (
    <Alert variant="warning" className="m-3 d-flex justify-content-between align-items-center gap-3" role="status">
      <span>{t("auth.serverUnavailable")}</span>
      <Button size="sm" variant="outline-dark" className="flex-shrink-0" onClick={retrySession}>
        {t("common.retry")}
      </Button>
    </Alert>
  );
}

export function Forbidden() {
  const { t } = useTranslation();
  return (
    <Alert variant="warning" className="m-3">
      {t("auth.forbidden")}
    </Alert>
  );
}

/** Trang admin mặc định: mục đầu tiên người dùng có quyền. */
export function AdminHome() {
  const { hasPermission, hasRole } = useAuth();
  const first = [
    [Permissions.ReportView, "/admin/dashboard"],
    [Permissions.ExamView, "/admin/exams"],
    [Permissions.QuestionView, "/admin/questions"],
    [Permissions.UserView, "/admin/users"],
    // Giáo viên chỉ có quyền điểm danh (D-31) vào thẳng trang điểm danh
    [Permissions.AttendanceTake, "/admin/attendance"],
    [Permissions.AttemptGrade, "/admin/essay-grading"],
    [Permissions.PracticeRoomManage, "/admin/practice-room"],
    [Permissions.PayrollManage, "/admin/payroll"],
    [Permissions.TimetableManage, "/admin/timetable"],
  ].find(([permission]) => hasPermission(permission!));
  const staffHome = hasRole("TEACHER") || hasRole("TEACHING_ASSISTANT") ? "/admin/my-teaching" : "/profile";
  return <Navigate to={first?.[1] ?? staffHome} replace />;
}

/** Trang gốc: chuyển tới khu vực phù hợp với người dùng. */
export function HomeRedirect() {
  const { status, user, hasRole } = useAuth();
  if (status === "loading") {
    return <Loading />;
  }
  if (status === "unavailable") {
    return <ServerUnavailable />;
  }
  if (!user) {
    return <Navigate to="/login" replace />;
  }
  if (user.permissions.length > 0) {
    return <Navigate to="/admin" replace />;
  }
  if (hasRole("TEACHER") || hasRole("TEACHING_ASSISTANT")) {
    return <Navigate to="/admin/my-teaching" replace />;
  }
  return <Navigate to={hasRole(StudentRole) ? "/student/attendance" : "/profile"} replace />;
}
