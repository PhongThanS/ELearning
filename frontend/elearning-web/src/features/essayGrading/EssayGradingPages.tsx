import { useEffect, useState, type MouseEvent, type ReactNode } from "react";
import { Badge, Button, Form } from "react-bootstrap";
import { Link, useParams, useSearchParams } from "react-router";
import { useTranslation } from "react-i18next";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { adminApi } from "../../services/api";
import { BackLink, useBackState } from "../../components/common/BackLink";
import { DataTable, PageHeader, Pager, type Column } from "../../components/common/DataTable";
import { Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { formatDateTime } from "../../utils/format";
import type { EssayGradingExam, EssayGradingStudent, GradingStatus, Paged } from "../../types/api";
import { DownloadPackageDialog } from "./DownloadPackageDialog";
import { GradeCard } from "./GradeCard";
import { GradingStatusFilter } from "./GradingStatusFilter";
import { ImportGradesDialog } from "./ImportGradesDialog";
import { PENDING_REFRESH, useRefreshPendingCount, useSyncPendingCount } from "./pendingCount";
import "../../components/common/tableCells.css";
import "./essayGrading.css";

const OVERVIEW = "/admin/essay-grading";
const PAGE_SIZE = 20;

/** Bộ lọc nằm trên URL: chấm xong một em rồi quay lại thì vẫn đúng danh sách đang xem. */
function useUrlFilter() {
  const [params, setParams] = useSearchParams();
  const raw = params.get("status");
  const status: GradingStatus = raw === "GRADED" || raw === "ALL" ? raw : "PENDING";
  const keyword = params.get("keyword") ?? "";
  const page = Math.max(1, Number.parseInt(params.get("page") ?? "", 10) || 1);
  const setFilter = (next: { status?: GradingStatus; keyword?: string; page?: number }) => {
    const value = { status, keyword, page: 1, ...next };
    const query = new URLSearchParams();
    if (value.status !== "PENDING") query.set("status", value.status);
    if (value.keyword) query.set("keyword", value.keyword);
    if (value.page > 1) query.set("page", String(value.page));
    setParams(query, { replace: true });
  };
  return { status, keyword, page, setFilter };
}

/** Trang đang mở không còn dòng nào (vừa chấm xong em cuối): lùi về trang cuối còn dữ liệu. */
function usePageInRange(data: Paged<unknown> | undefined, page: number, setPage: (page: number) => void) {
  const last = data ? Math.max(1, data.totalPages) : page;
  useEffect(() => {
    if (page > last) setPage(last);
  });
}

/** Ô tìm kiếm tự lọc sau khi ngừng gõ. */
function SearchInput({ value, onSearch, label }: { value: string; onSearch: (value: string) => void; label: string }) {
  const [text, setText] = useState(value);
  const [applied, setApplied] = useState(value);
  // Từ khóa trên URL đổi từ bên ngoài (bấm lại mục menu, nút Back): ô nhập theo URL
  if (value !== applied) {
    setApplied(value);
    if (value !== text.trim()) setText(value);
  }
  useEffect(() => {
    if (text.trim() === value) return;
    const timer = window.setTimeout(() => onSearch(text.trim()), 400);
    return () => window.clearTimeout(timer);
  }, [text, value, onSearch]);
  return (
    <Form.Control
      type="search"
      size="sm"
      className="eg-search"
      aria-label={label}
      placeholder={label}
      maxLength={200}
      value={text}
      onChange={(e) => setText(e.target.value)}
    />
  );
}

function Stats({ items }: { items: { label: string; value: number; tone?: "total" | "pending" | "graded" }[] }) {
  return (
    <div className={`eg-stats${items.length === 4 ? " has-four" : ""}`}>
      {items.map((s) => (
        <div key={s.label} className="eg-stat">
          <div className="eg-stat-label">{s.label}</div>
          <div className={`eg-stat-value${s.tone ? ` is-${s.tone}` : ""}`}>{s.value}</div>
        </div>
      ))}
    </div>
  );
}

function Progress({ done, total }: { done: number; total: number }) {
  const state = done >= total ? " is-done" : done === 0 ? " is-none" : "";
  return (
    <span className={`eg-progress${state}`}>
      <span className="eg-progress-track" aria-hidden="true">
        <span className="eg-progress-fill" style={{ width: `${total > 0 ? Math.min(100, (done / total) * 100) : 0}%` }} />
      </span>
      <span className="eg-progress-text">
        {done}/{total}
      </span>
    </span>
  );
}

/** Bấm vào bất kỳ đâu trên hàng thì mở link của hàng đó; bàn phím vẫn đi qua link. */
function RowLinks({ children }: { children: ReactNode }) {
  const open = (e: MouseEvent<HTMLDivElement>) => {
    const target = e.target as HTMLElement;
    if (!target.closest("a, button")) {
      target.closest("tbody tr")?.querySelector("a")?.click();
    }
  };
  return (
    <div className="eg-table" onClick={open}>
      {children}
    </div>
  );
}

const rowNumber = <T,>(data: Paged<T> | undefined, row: T) => (data ? (data.page - 1) * data.pageSize + data.items.indexOf(row) + 1 : 0);

/** Trang Chấm tự luận (D-90): các đề có bài tự luận đã nộp, của học sinh mọi lớp (D-92). */
export function EssayGradingPage() {
  const { t } = useTranslation();
  const back = useBackState(t("essayGrading.title"));
  const { keyword, page, setFilter } = useUrlFilter();
  const query = useQuery({
    queryKey: ["essay-grading", "overview", keyword, page],
    queryFn: () => adminApi.essayGrading({ keyword: keyword || undefined, page, pageSize: PAGE_SIZE }),
    placeholderData: keepPreviousData,
    staleTime: 0,
    ...PENDING_REFRESH,
  });
  const data = query.data;
  useSyncPendingCount(query.isPlaceholderData ? undefined : data?.pendingCount, query.dataUpdatedAt);
  usePageInRange(data?.exams, page, (next) => setFilter({ page: next }));

  const columns: Column<EssayGradingExam>[] = [
    { key: "index", header: t("essayGrading.index"), className: "text-center text-secondary d-none d-md-table-cell", render: (e) => rowNumber(data?.exams, e) },
    { key: "code", header: t("essayGrading.examCode"), render: (e) => <span className="eg-code">{e.code}</span> },
    {
      key: "name",
      header: t("essayGrading.examName"),
      render: (e) => (
        <Link to={`${OVERVIEW}/${e.examId}`} state={back} className="fw-bold eg-exam-name">
          {e.name}
        </Link>
      ),
    },
    { key: "endAt", header: t("essayGrading.closesAt"), className: "text-center", render: (e) => (e.endAt ? formatDateTime(e.endAt) : t("essayGrading.noDeadline")) },
    { key: "submitted", header: t("essayGrading.studentCount"), className: "text-center", render: (e) => <strong>{e.submissionCount}</strong> },
    { key: "questions", header: t("essayGrading.essayCount"), className: "text-center", render: (e) => e.essayQuestionCount },
    { key: "graded", header: t("essayGrading.graded"), className: "text-end", render: (e) => <Progress done={e.gradedCount} total={e.submissionCount} /> },
  ];

  return (
    <>
      {/* Mẫu không có tiêu đề trang; giữ cho trình đọc màn hình */}
      <h1 className="visually-hidden">{t("essayGrading.title")}</h1>
      {query.error ? (
        <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />
      ) : !data ? (
        <Loading />
      ) : (
        <>
          <Stats
            items={[
              { label: t("essayGrading.examCount"), value: data.examCount },
              { label: t("essayGrading.submissionCount"), value: data.submissionCount, tone: "total" },
              { label: t("essayGrading.pendingCount"), value: data.pendingCount, tone: "pending" },
              { label: t("essayGrading.gradedCount"), value: data.gradedCount, tone: "graded" },
            ]}
          />
          <div className="eg-toolbar">
            <SearchInput value={keyword} onSearch={(v) => setFilter({ keyword: v })} label={t("essayGrading.searchExam")} />
            <span className="small text-secondary ms-md-auto">{t("essayGrading.openHint")}</span>
          </div>
          {data.exams.items.length === 0 ? (
            <Empty text={t(keyword ? "essayGrading.noMatch" : "essayGrading.noExams")} />
          ) : (
            <RowLinks>
              <DataTable data={data.exams} columns={columns} rowKey={(e) => e.examId} isLoading={false} error={null} onPage={(next) => setFilter({ page: next })} />
            </RowLinks>
          )}
          <p className="small text-secondary mt-2 mb-0">{t("essayGrading.answeredOnly")}</p>
        </>
      )}
    </>
  );
}

/** Học sinh có bài tự luận ở một đề (D-90). */
export function EssayGradingExamPage() {
  const { t } = useTranslation();
  const { examId = "" } = useParams();
  useRefreshPendingCount(examId);
  const { status, keyword, page, setFilter } = useUrlFilter();
  const [dialog, setDialog] = useState<"download" | "import" | null>(null);
  const query = useQuery({
    queryKey: ["essay-grading", examId, "students", status, keyword, page],
    queryFn: () => adminApi.essayGradingStudents(examId, { status, keyword: keyword || undefined, page, pageSize: PAGE_SIZE }),
    placeholderData: keepPreviousData,
    staleTime: 0,
  });
  const data = query.data;
  const back = useBackState(data?.name ?? t("essayGrading.title"));
  usePageInRange(data?.students, page, (next) => setFilter({ page: next }));

  const columns: Column<EssayGradingStudent>[] = [
    { key: "index", header: t("essayGrading.index"), className: "text-center text-secondary d-none d-md-table-cell", render: (s) => rowNumber(data?.students, s) },
    {
      key: "student",
      header: t("essayGrading.student"),
      render: (s) => (
        <div className="name-cell">
          <div className="name-cell__name">
            <Link to={`${OVERVIEW}/${examId}/students/${s.userId}`} state={back}>
              {s.fullName || s.userName}
            </Link>
          </div>
          <div className="name-cell__meta">
            <span className="name-cell__code">{s.userName}</span>
            {s.attemptCount > 1 && <> · {t("essayGrading.attempts", { count: s.attemptCount })}</>}
          </div>
        </div>
      ),
    },
    { key: "submittedAt", header: t("essayGrading.submittedAt"), className: "text-center", render: (s) => formatDateTime(s.submittedAt) },
    { key: "graded", header: t("essayGrading.gradedQuestions"), className: "text-center", render: (s) => <Progress done={s.gradedQuestionCount} total={s.questionCount} /> },
    {
      key: "status",
      header: t("common.status"),
      className: "text-center",
      render: (s) =>
        s.gradedQuestionCount >= s.questionCount ? (
          <Badge bg="success">{t("essayGrading.statusGraded")}</Badge>
        ) : (
          <Badge bg="warning" text="dark">{t("essayGrading.statusPending")}</Badge>
        ),
    },
  ];
  const emptyText = keyword ? "essayGrading.noMatch" : status === "PENDING" ? "essayGrading.allGraded" : "essayGrading.noStudents";

  return (
    <>
      <BackLink to={OVERVIEW} label={t("essayGrading.title")} />
      {query.error ? (
        <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />
      ) : !data ? (
        <Loading />
      ) : (
        <>
          <PageHeader title={data.name}>
            <div className="small text-secondary">
              <span className="eg-code">{data.code}</span> · {t("essayGrading.closesAt")}: {data.endAt ? formatDateTime(data.endAt) : t("essayGrading.noDeadline")} ·{" "}
              {t("essayGrading.essayCount")}: {data.essayQuestionCount}
            </div>
          </PageHeader>
          <Stats
            items={[
              { label: t("essayGrading.studentCount"), value: data.submissionCount, tone: "total" },
              { label: t("essayGrading.pendingCount"), value: data.pendingCount, tone: "pending" },
              { label: t("essayGrading.gradedCount"), value: data.gradedCount, tone: "graded" },
            ]}
          />
          <div className="eg-toolbar">
            <GradingStatusFilter className="" value={status} onChange={(v) => setFilter({ status: v })} />
            <SearchInput value={keyword} onSearch={(v) => setFilter({ keyword: v })} label={t("essayGrading.searchStudent")} />
            <span className="small text-secondary ms-md-auto">{t("essayGrading.openStudentHint")}</span>
            <Button size="sm" variant="outline-primary" onClick={() => setDialog("download")}>
              <i className="bi bi-download me-1" aria-hidden="true" />
              {t("essayPackage.downloadTitle")}
            </Button>
            <Button size="sm" variant="outline-primary" onClick={() => setDialog("import")}>
              <i className="bi bi-upload me-1" aria-hidden="true" />
              {t("essayPackage.importTitle")}
            </Button>
          </div>
          {data.students.items.length === 0 ? (
            <Empty icon="bi-check2-circle" text={t(emptyText)} />
          ) : (
            <RowLinks>
              <DataTable data={data.students} columns={columns} rowKey={(s) => s.userId} isLoading={false} error={null} onPage={(next) => setFilter({ page: next })} />
            </RowLinks>
          )}
          <p className="small text-secondary mt-2 mb-0">{t("essayGrading.answeredOnly")}</p>
        </>
      )}
      {dialog === "download" && <DownloadPackageDialog examId={examId} onHide={() => setDialog(null)} />}
      {dialog === "import" && <ImportGradesDialog examId={examId} onHide={() => setDialog(null)} />}
    </>
  );
}

/** Các câu tự luận của một học sinh ở một đề, mọi lượt đã nộp; câu đã chấm vẫn hiện để sửa (D-90). */
export function EssayGradingStudentPage() {
  const { t } = useTranslation();
  const { examId = "", userId = "" } = useParams();
  useRefreshPendingCount(`${examId}/${userId}`);
  const [page, setPage] = useState(1);
  const query = useQuery({
    queryKey: ["manual-grading", examId, "student", userId, page],
    queryFn: () => adminApi.manualGrading(examId, { status: "ALL", userId, page, pageSize: PAGE_SIZE }),
    refetchOnReconnect: false,
  });
  const items = query.data?.items ?? [];
  const student = items[0];

  return (
    <>
      <BackLink to={`${OVERVIEW}/${examId}`} label={t("essayGrading.studentList")} />
      <PageHeader title={student ? student.fullName || student.userName : t("essayGrading.studentPage")}>
        {student && <span className="small text-secondary font-monospace">{student.userName}</span>}
      </PageHeader>
      {query.error ? (
        <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />
      ) : !query.data ? (
        <Loading />
      ) : items.length === 0 ? (
        <Empty text={t("essayGrading.noQuestions")} />
      ) : (
        <>
          {items.map((item) => (
            <GradeCard key={item.attemptQuestionId} examId={examId} item={item} hideStudent />
          ))}
          {query.data.totalPages > 1 && <Pager data={query.data} onPage={setPage} />}
        </>
      )}
    </>
  );
}
