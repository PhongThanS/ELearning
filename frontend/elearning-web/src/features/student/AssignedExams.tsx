import { useState } from "react";
import { Card, Table } from "react-bootstrap";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { studentApi } from "../../services/api";
import { Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { formatDateTime, formatNumber, formatScore } from "../../utils/format";
import type { StudentExamItem } from "../../types/api";
import { SearchField, SpBadge } from "./StudentUi";
import { useAssignedExams } from "./studentQueries";
import {
  assignedState,
  canDoNewVersion,
  canRedoPractice,
  dueDisplay,
  matchesAssigned,
  needsAction,
  sortAssigned,
  type AssignedState,
  type BadgeTone,
} from "./studentPortalLogic";

/** Ô "Các đề được giao" trong lưới Phòng luyện. */
export function AssignedExamsCard() {
  const { t } = useTranslation();
  const exams = useAssignedExams();
  const list = exams.data?.items ?? [];
  const show = (count: number) => (exams.data ? t("assignedExams.examCount", { value: formatNumber(count) }) : exams.isError ? "—" : "…");
  return (
    <Card className="h-100 sp-subj">
      <h2>{t("assignedExams.cardTitle")}</h2>
      <div className="sp-assign">
        <p>
          <i className="bi bi-file-earmark-text" aria-hidden="true" />
          {t("assignedExams.totalLabel")} <b>{show(list.length)}</b>
        </p>
        <p>
          <i className="bi bi-exclamation-circle sp-due-warn" aria-hidden="true" />
          {t("assignedExams.needActionLabel")} <b className="sp-due-warn">{show(list.filter(needsAction).length)}</b>
        </p>
        <Link to="/student/exams/assigned" className="btn btn-primary stretched-link">
          {t("assignedExams.openList")} <i className="bi bi-arrow-right ms-1" aria-hidden="true" />
        </Link>
      </div>
    </Card>
  );
}

const STATE_BADGE: Record<AssignedState, { key: string; tone: BadgeTone }> = {
  DOING: { key: "assignedExams.doing", tone: "orange" },
  TODO: { key: "assignedExams.todo", tone: "blue" },
  UPCOMING: { key: "assignedExams.upcoming", tone: "gray" },
  OVERDUE: { key: "assignedExams.overdue", tone: "red" },
  DONE: { key: "assignedExams.done", tone: "green" },
};

/** "Cần làm" gồm Chưa làm và Đang làm; đề sắp mở chỉ có trong "Tất cả". */
const FILTERS = [
  { key: "ALL", label: "common.all", match: () => true },
  { key: "ACTION", label: "assignedExams.needAction", match: needsAction },
  { key: "DONE", label: "assignedExams.done", match: (e: StudentExamItem) => assignedState(e) === "DONE" },
  { key: "OVERDUE", label: "assignedExams.overdue", match: (e: StudentExamItem) => assignedState(e) === "OVERDUE" },
] as const;

/** Trang "Các đề được giao" (D-75, D-76): thống kê, tìm khi gõ, lọc theo trạng thái và bảng đề. */
export function AssignedExamsPage() {
  const { t } = useTranslation();
  const exams = useAssignedExams();
  const classes = useQuery({ queryKey: ["student-classes"], queryFn: studentApi.classes });
  const [keyword, setKeyword] = useState("");
  const [filterKey, setFilterKey] = useState<(typeof FILTERS)[number]["key"]>("ALL");
  const list = exams.data?.items ?? [];
  const filter = FILTERS.find((f) => f.key === filterKey)!;
  const rows = sortAssigned(list.filter((e) => filter.match(e) && matchesAssigned(e, keyword)));
  const classNames = (classes.data ?? []).map((c) => c.name).join(", ");
  const count = (state: AssignedState) => list.filter((e) => assignedState(e) === state).length;
  const stats = [
    { label: t("assignedExams.statTotal"), value: list.length, icon: "bi-file-earmark-text", tone: "blue" },
    { label: t("assignedExams.needAction"), value: list.filter(needsAction).length, icon: "bi-exclamation-circle", tone: "orange" },
    { label: t("assignedExams.statDone"), value: count("DONE"), icon: "bi-star", tone: "green" },
    { label: t("assignedExams.overdue"), value: count("OVERDUE"), icon: "bi-calendar3", tone: "red" },
  ];
  return (
    <>
      <nav className="sp-crumb" aria-label={t("studentPortal.breadcrumb")}>
        <Link to="/student/exams">← {t("student.backToPracticeRoom")}</Link>
        <span aria-hidden="true">/</span>
        <span aria-current="page">{t("assignedExams.title")}</span>
      </nav>
      <div className="sp-ph">
        <div>
          <h1>
            <i className="bi bi-file-earmark-text" aria-hidden="true" />
            {t("assignedExams.title")}
          </h1>
          <p>{classNames ? t("assignedExams.introClass", { names: classNames }) : t("assignedExams.intro")}</p>
        </div>
      </div>
      <div className="sp-stats">
        {stats.map((s) => (
          <Card className="sp-stat" key={s.label}>
            <div className={`ic b-${s.tone}`}>
              <i className={`bi ${s.icon}`} aria-hidden="true" />
            </div>
            <div>
              <b className={s.tone === "orange" ? "sp-due-warn" : undefined}>{exams.data ? formatNumber(s.value) : "…"}</b>
              <span>{s.label}</span>
            </div>
          </Card>
        ))}
      </div>
      <Card className="sp-hist">
        <div className="sp-as-tools">
          <SearchField value={keyword} onChange={setKeyword} placeholder={t("assignedExams.search")} />
          <div className="sp-pills" role="group" aria-label={t("assignedExams.filterLabel")}>
            {FILTERS.map((f) => (
              <button
                key={f.key}
                type="button"
                className={`sp-pill ${filterKey === f.key ? "active" : ""}`}
                aria-pressed={filterKey === f.key}
                onClick={() => setFilterKey(f.key)}
              >
                {t(f.label)}
              </button>
            ))}
          </div>
        </div>
        {exams.data?.truncated && <p className="small text-secondary">{t("assignedExams.truncated", { value: formatNumber(list.length) })}</p>}
        {exams.error && <ErrorAlert error={exams.error} onRetry={() => void exams.refetch()} />}
        {exams.isLoading && <Loading />}
        {exams.data && rows.length === 0 && <Empty text={list.length === 0 ? t("assignedExams.empty") : t("assignedExams.noMatch")} />}
        {rows.length > 0 && (
          <div className="table-card table-stack">
            <Table hover className="align-middle mb-0 sp-table sp-assigned">
              <thead>
                <tr>
                  <th className="text-center">{t("studentPortal.index")}</th>
                  <th>{t("studentPortal.exam")}</th>
                  <th className="text-center">{t("assignedExams.assignedBy")}</th>
                  <th className="text-center">{t("assignedExams.assignedAt")}</th>
                  <th className="text-center">{t("assignedExams.due")}</th>
                  <th className="text-center">{t("assignedExams.duration")}</th>
                  <th className="text-center">{t("assignedExams.status")}</th>
                  <th className="text-center">{t("result.score")}</th>
                  <th className="text-center">{t("studentPortal.actions")}</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((e, i) => (
                  <AssignedRow key={e.examId} exam={e} index={i + 1} />
                ))}
              </tbody>
            </Table>
          </div>
        )}
      </Card>
    </>
  );
}

function AssignedRow({ exam, index }: { exam: StudentExamItem; index: number }) {
  const { t } = useTranslation();
  const badge = STATE_BADGE[assignedState(exam)];
  const due = dueDisplay(exam);
  return (
    <tr>
      <td data-label={t("studentPortal.index")} className="text-center text-secondary sp-cell-index">{index}</td>
      <td data-label={t("studentPortal.exam")} className="sp-cell-title">
        <b>{exam.name}</b>
        <small>
          {t(exam.kind === "PRACTICE" ? "assignedExams.practiceTag" : "assignedExams.gradedTag")} • {exam.categoryName || exam.code} •{" "}
          {t("result.questionCount", { count: exam.questionCount })}
        </small>
      </td>
      <td data-label={t("assignedExams.assignedBy")} className="text-center">{exam.assignedByName || "—"}</td>
      <td data-label={t("assignedExams.assignedAt")} className="text-center">{formatDateTime(exam.assignedAt)}</td>
      <td data-label={t("assignedExams.due")} className={`text-center ${due.tone ? `sp-due-${due.tone}` : ""}`}>
        {due.kind === "CLOSED" ? t("enums.examStatus.CLOSED") : due.kind === "NONE" ? t("assignedExams.unlimited") : formatDateTime(exam.endAt)}
      </td>
      <td data-label={t("assignedExams.duration")} className="text-center">
        {exam.durationMinutes > 0 ? t("assignedExams.minutes", { value: exam.durationMinutes }) : t("assignedExams.unlimited")}
      </td>
      <td data-label={t("assignedExams.status")} className="text-center">
        <SpBadge tone={badge.tone} dot>{t(badge.key)}</SpBadge>
      </td>
      <td data-label={t("result.score")} className="text-center fw-semibold text-nowrap">{formatScore(exam.officialScore, exam.officialMaxScore)}</td>
      <td className="text-center">
        <div className="sp-act">
          <AssignedAction exam={exam} />
        </div>
      </td>
    </tr>
  );
}

function AssignedAction({ exam }: { exam: StudentExamItem }) {
  const { t } = useTranslation();
  const examPage = `/student/exams/${exam.examId}`;
  switch (assignedState(exam)) {
    case "DOING":
      return <Link to={`/student/attempts/${exam.inProgressAttemptId}`} className="btn sp-btn-act sp-btn-orange">{t("student.continue")}</Link>;
    case "TODO":
      return <Link to={examPage} className="btn sp-btn-act btn-primary">{t("assignedExams.start")}</Link>;
    case "OVERDUE":
      return <button type="button" className="btn sp-btn-act sp-btn-ghost" disabled>{t("assignedExams.expired")}</button>;
    case "DONE":
      return (
        <>
          {exam.latestAttemptId ? (
            <Link to={`/student/results/${exam.latestAttemptId}`} className="btn sp-btn-act btn-outline-primary">{t("student.viewResult")}</Link>
          ) : (
            <Link to={examPage} className="btn sp-btn-act btn-outline-primary">{t("assignedExams.view")}</Link>
          )}
          {canRedoPractice(exam) ? (
            <Link to={examPage} className="sp-act-link">{t("assignedExams.redo")}</Link>
          ) : (
            canDoNewVersion(exam) && <Link to={examPage} className="sp-act-link">{t("assignedExams.newVersion")}</Link>
          )}
        </>
      );
    default:
      return <Link to={examPage} className="btn sp-btn-act btn-outline-secondary">{t("assignedExams.view")}</Link>;
  }
}
