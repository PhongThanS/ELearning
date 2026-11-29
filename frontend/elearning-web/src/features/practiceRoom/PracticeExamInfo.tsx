import type { ReactNode } from "react";
import { Badge } from "react-bootstrap";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import { formatDateTime } from "../../utils/format";
import type { PracticeRoomExam } from "../../types/api";

/** Thông tin một đề trong trang quản lý Phòng luyện: tên, mã, loại, trạng thái, ai thấy được, đang ở mục nào. */
export function PracticeExamInfo({ exam, extra }: { exam: PracticeRoomExam; extra?: ReactNode }) {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const nobody = exam.accessMode === "ASSIGNED" && exam.assignmentCount === 0;

  return (
    <div className="practice-row-main">
      <div className="fw-semibold">
        {exam.name}
        {hasPermission(Permissions.ExamView) && (
          <Link
            to={`/admin/exams/${exam.examId}`}
            target="_blank"
            rel="noopener"
            className="ms-2 small"
            title={t("practiceRoom.openExam")}
            aria-label={`${t("practiceRoom.openExam")}: ${exam.name}`}
            onClick={(e) => e.stopPropagation()}
          >
            <i className="bi bi-box-arrow-up-right" aria-hidden="true" />
          </Link>
        )}
      </div>
      <div className="small text-secondary">
        {exam.code}
        {exam.categoryName && ` · ${exam.categoryName}`}
        {(exam.startAt || exam.endAt) && ` · ${formatDateTime(exam.startAt)} – ${formatDateTime(exam.endAt)}`}
      </div>
      <div className="d-flex flex-wrap gap-1 mt-1">
        <Badge bg={exam.kind === "PRACTICE" ? "info" : "primary"}>
          {t(exam.kind === "PRACTICE" ? "practiceRoom.kindPractice" : "practiceRoom.kindGraded")}
        </Badge>
        {exam.status !== "PUBLISHED" && <Badge bg="secondary">{t(`enums.examStatus.${exam.status}`)}</Badge>}
        {exam.accessMode === "PUBLIC" ? (
          <Badge bg="light" text="dark" className="border">
            {t("practiceRoom.accessPublic")}
          </Badge>
        ) : (
          <Badge bg={nobody ? "danger" : "warning"} text={nobody ? "light" : "dark"}>
            {nobody ? t("practiceRoom.accessNobody") : t("practiceRoom.accessAssigned", { count: exam.assignmentCount })}
          </Badge>
        )}
        {extra}
      </div>
      {exam.otherSections.length > 0 && (
        <div className="small text-secondary mt-1">
          <i className="bi bi-folder2-open me-1" aria-hidden="true" />
          {t("practiceRoom.alsoIn", { sections: exam.otherSections.join(", ") })}
        </div>
      )}
    </div>
  );
}
