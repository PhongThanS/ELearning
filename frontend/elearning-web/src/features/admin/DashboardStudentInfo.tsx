import type { ReactNode } from "react";
import { Alert, Button, Modal } from "react-bootstrap";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { attendanceApi, usersApi } from "../../services/api";
import { Permissions } from "../../constants/permissions";
import { describeError } from "../../utils/errors";
import { formatDateTime } from "../../utils/format";
import { useAuth } from "../auth/useAuth";
import type { NewStudent } from "../../types/api";

/**
 * Popup "Thông tin học viên" của bảng Học viên mới (AC-107). Ô lấy từ số liệu Tổng quan luôn có; email, trạng thái, lần đăng nhập
 * và vai trò lấy từ chi tiết người dùng nên chỉ gọi và chỉ hiện khi có quyền User.View.
 */
export function DashboardStudentInfo({
  student,
  onHide,
  onComments,
}: {
  student: NewStudent;
  onHide: () => void;
  /** Mở báo cáo nhận xét tháng của học viên ở một lớp. */
  onComments: (classId: string) => void;
}) {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const canViewUser = hasPermission(Permissions.UserView);
  const canTakeAttendance = hasPermission(Permissions.AttendanceTake);
  const detail = useQuery({ queryKey: ["user", student.studentId], queryFn: () => usersApi.get(student.studentId), enabled: canViewUser });
  // Số liệu Tổng quan chỉ có mã lớp; đổi sang id qua danh sách lớp được điểm danh
  const classes = useQuery({
    queryKey: ["attendance-classes"],
    queryFn: attendanceApi.classes,
    enabled: canTakeAttendance && student.classCodes.length > 0,
  });
  const commentClasses = (classes.data ?? []).filter((c) => student.classCodes.includes(c.code));
  const user = detail.data;

  const fields: [string, ReactNode][] = [
    [t("studentInfo.userName"), <span className="font-monospace">{student.userName}</span>],
    [t("studentInfo.class"), student.classCodes.join(", ") || "—"],
    ...(user ? [[t("studentInfo.email"), user.email || "—"] as [string, ReactNode]] : []),
    [t("studentInfo.studentPhone"), student.studentPhone ?? "—"],
    [t("studentInfo.parent"), student.parentName ?? "—"],
    [t("studentInfo.parentPhone"), student.parentPhone ?? "—"],
    [t("studentInfo.createdAt"), formatDateTime(student.createdAt)],
    ...(user
      ? ([
          [t("studentInfo.lastLogin"), user.lastLoginAt ? formatDateTime(user.lastLoginAt) : t("studentInfo.neverLoggedIn")],
          [t("studentInfo.roles"), user.roles.map((r) => r.name).join(", ") || "—"],
        ] as [string, ReactNode][])
      : []),
  ];

  return (
    <Modal show onHide={onHide} size="lg" centered scrollable contentClassName="si-paper">
      <Modal.Header closeButton closeVariant="white">
        <Modal.Title as="h2" className="h5">
          {t("studentInfo.title")}
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <div className="si-head">
          <span className="si-av" aria-hidden="true">
            {student.fullName.trim().split(/\s+/).pop()?.[0]?.toUpperCase()}
          </span>
          <div className="min-w-0">
            <h3>{student.fullName}</h3>
            <div className="code">{student.userName}</div>
            <div className="si-tags">
              {student.classCodes.map((c) => (
                <span key={c} className="dash-cls">
                  {c}
                </span>
              ))}
              {user && (
                <span className={`dash-badge ${user.isActive ? "b-green" : "b-red"}`}>{t(user.isActive ? "studentInfo.active" : "studentInfo.locked")}</span>
              )}
              <span className="dash-badge b-blue">{t("studentInfo.newStudent")}</span>
            </div>
          </div>
        </div>
        {detail.error && <Alert variant="warning">{describeError(detail.error)}</Alert>}
        <div className="si-grid">
          {fields.map(([label, value]) => (
            <div key={label}>
              <span>{label}</span>
              <b>{value}</b>
            </div>
          ))}
        </div>
        {canViewUser && (
          <p className="small text-secondary mb-0 mt-2">
            <i className="bi bi-info-circle me-1" aria-hidden="true" />
            {t("studentInfo.editHint")}
          </p>
        )}
      </Modal.Body>
      {(canViewUser || commentClasses.length > 0) && (
        <Modal.Footer>
          {canViewUser && (
            <Link className="btn btn-outline-secondary" to={`/admin/users/${student.studentId}`}>
              <i className="bi bi-people me-1" aria-hidden="true" />
              {t("studentInfo.userPage")}
            </Link>
          )}
          {commentClasses.map((c) => (
            <Button key={c.id} onClick={() => onComments(c.id)}>
              <i className="bi bi-chat-square-text me-1" aria-hidden="true" />
              {commentClasses.length > 1 ? t("studentInfo.commentsOfClass", { code: c.code }) : t("studentInfo.sessionComments")}
            </Button>
          ))}
        </Modal.Footer>
      )}
    </Modal>
  );
}
