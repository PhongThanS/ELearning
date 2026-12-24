import { useState, type ReactNode } from "react";
import { Badge, Button, Card, Col, Form, ProgressBar, Row, Tab, Table, Tabs } from "react-bootstrap";
import { Link, useParams, useSearchParams } from "react-router";
import { ManualGradingTab } from "./ManualGradingTab";
import { SubmissionEmailCell } from "./SubmissionEmailCell";
import { BackLink } from "../../components/common/BackLink";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { adminApi, examsApi } from "../../services/api";
import { ConfirmDialog, Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { attemptStatusVariant as attemptVariant } from "../../constants/ui";
import { DataTable, PageHeader, SearchBox, type Column } from "../../components/common/DataTable";
import { MarkdownView } from "../../components/common/MarkdownView";
import { NameCell, RowActions } from "../../components/common/TableCells";
import { useListQuery } from "../../hooks/useListQuery";
import { formatDateTime, formatDuration, formatNumber, formatScore, markdownExcerpt } from "../../utils/format";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import type { AdminAttemptRow, AdminResultRow, AuditLog } from "../../types/api";
import { AttemptFeedbackCard } from "../attempts/AttemptFeedbackCard";
import { ReviewQuestionView, reviewStatus } from "../attempts/ReviewQuestionView";
import { MediaUrls } from "../../components/common/MediaUrls";
import { AttemptActionDialogs, type AttemptAction } from "./AttemptActionDialogs";
import { EditContentTab } from "./EditContentTab";
import { ResultMatrixTable } from "./ResultMatrixTable";

/** Kết quả, lượt thi, thống kê câu hỏi của một đề (docs/06-frontend.md mục 3.4). */
export function ExamResultsPage() {
  const { t } = useTranslation();
  const { id = "" } = useParams();
  const { hasPermission } = useAuth();
  const [params, setParams] = useSearchParams();
  const queryClient = useQueryClient();
  const exam = useQuery({ queryKey: ["exam", id], queryFn: () => examsApi.get(id) });
  // Đề luyện cũng có chấm tự luận (D-93)
  const canGrade = hasPermission(Permissions.AttemptGrade) && exam.data !== undefined;
  const waiting = useQuery({
    queryKey: ["manual-grading", id, "count"],
    queryFn: () => adminApi.manualGrading(id, { status: "PENDING", page: 1, pageSize: 1 }),
    enabled: canGrade,
  });

  if (exam.error) {
    return <ErrorAlert error={exam.error} />;
  }
  if (!exam.data) {
    return <Loading />;
  }
  // Mỗi tab cần quyền riêng: mở tab trên URL (?tab=attempts) nếu được xem, không thì tab đầu tiên được xem
  const canMatrix = hasPermission(Permissions.ResultView);
  const canStats = hasPermission(Permissions.ReportView);
  const all: { key: string; title: ReactNode; show: boolean; content: ReactNode }[] = [
    { key: "results", title: "Kết quả", show: canMatrix, content: <ResultsTab examId={id} /> },
    { key: "attempts", title: "Lượt thi", show: hasPermission(Permissions.AttemptView), content: <AttemptsTab examId={id} /> },
    {
      // Email bài nộp dẫn thẳng tới tab này: ?tab=essays (D-80)
      key: "essays",
      title: (
        <>
          {t("manualGrading.tab")}
          {!!waiting.data?.totalCount && (
            <Badge bg="warning" text="dark" className="ms-1" title={t("manualGrading.waiting", { count: waiting.data.totalCount })}>
              {waiting.data.totalCount}
            </Badge>
          )}
        </>
      ),
      show: canGrade,
      content: <ManualGradingTab examId={id} />,
    },
    {
      key: "stats",
      title: "Thống kê câu hỏi",
      show: canMatrix || canStats,
      content: (
        <>
          {canMatrix && <ResultMatrixTable examId={id} />}
          {canStats && <StatsTab examId={id} />}
        </>
      ),
    },
    {
      key: "content",
      title: t("answerEdit.tab"),
      show: hasPermission(Permissions.ExamView),
      content: (
        <>
          <EditContentTab exam={exam.data} />
          <h2 className="h6 mt-4">{t("answerEdit.history")}</h2>
          <CorrectionsTab examId={id} />
        </>
      ),
    },
  ];
  const tabs = all.filter((tab) => tab.show);
  const active = tabs.find((tab) => tab.key === params.get("tab"))?.key ?? tabs[0]?.key;
  const openTab = (key: string | null) => {
    setParams(key && key !== tabs[0]?.key ? { tab: key } : {}, { replace: true });
    // Tự lưu điểm chỉ đánh dấu hai bảng này là cũ, không tải lại sau mỗi lần lưu (D-96): đổi tab mới tải
    for (const name of ["results", "attempts"]) void queryClient.refetchQueries({ queryKey: [name, id], type: "active", stale: true });
  };
  return (
    <>
      <Link to={`/admin/exams/${id}`} className="small">← {exam.data.name}</Link>
      <PageHeader title={`Kết quả — ${exam.data.code}`}>
        <span className="small text-secondary">{t(`enums.retakeScoringPolicy.${exam.data.retakeScoringPolicy}`)}</span>
      </PageHeader>
      {tabs.length === 0 ? (
        <Empty text={t("resultTabs.none")} />
      ) : (
        <Tabs activeKey={active} onSelect={openTab} className="mb-3" mountOnEnter>
          {tabs.map((tab) => (
            <Tab key={tab.key} eventKey={tab.key} title={tab.title}>
              {tab.content}
            </Tab>
          ))}
        </Tabs>
      )}
    </>
  );
}

function ResultsTab({ examId }: { examId: string }) {
  const { t } = useTranslation();
  const toast = useToast();
  const { hasPermission } = useAuth();
  const list = useListQuery({ official: true, sortBy: "userName", sortDir: "asc" });
  const query = useQuery({ queryKey: ["results", examId, list.params], queryFn: () => adminApi.results(examId, list.params) });
  const exportFile = useMutation({ mutationFn: () => adminApi.exportResults(examId, list.state.official === true), onError: (e) => toast.error(e) });

  const columns: Column<AdminResultRow>[] = [
    { key: "user", header: "Học viên", sortKey: "userName", render: (r) => <NameCell to={`/admin/attempts/${r.attemptId}`} name={r.fullName || r.userName} code={r.userName} /> },
    { key: "attempt", header: "Lượt", className: "text-nowrap", render: (r) => <>#{r.attemptNumber} {r.isOfficial && <span className="cell-tag">chính thức</span>}</> },
    { key: "status", header: t("common.status"), render: (r) => <Badge bg={attemptVariant[r.status]}>{t(`enums.attemptStatus.${r.status}`)}</Badge> },
    { key: "score", header: "Điểm", sortKey: "totalScore", className: "text-nowrap", render: (r) => (
      <>
        {formatScore(r.totalScore, r.maxScore)}
        <div className="small text-secondary">{formatNumber(r.percentage)}%</div>
        {r.pendingManualCount > 0 && <Badge bg="warning" text="dark" className="ms-1" title="Điểm tạm tính">Chờ chấm {r.pendingManualCount}</Badge>}
      </>
    ) },
    { key: "correct", header: "Đúng", render: (r) => `${r.correctCount}/${r.totalQuestion}` },
    { key: "passed", header: "Kết quả", render: (r) => (r.passed == null ? "—" : <Badge bg={r.passed ? "success" : "danger"}>{r.passed ? "Đạt" : "Chưa đạt"}</Badge>) },
    {
      key: "submitted",
      header: "Nộp lúc",
      sortKey: "submittedAt",
      render: (r) => (
        <>
          {formatDateTime(r.submittedAt)}
          <div className="small text-secondary d-xxl-none">Làm trong {formatDuration(r.durationSeconds)}</div>
        </>
      ),
    },
    { key: "duration", header: "Thời gian", className: "d-none d-xxl-table-cell", render: (r) => formatDuration(r.durationSeconds) },
  ];

  return (
    <>
      <Row className="g-2 mb-3 align-items-center">
        <Col md={4}>
          <SearchBox value={list.state.keyword ?? ""} onSearch={(keyword) => list.setFilter({ keyword })} placeholder="Tìm theo mã, tên học viên..." />
        </Col>
        <Col md="auto">
          <Form.Check type="switch" id="official-only" label="Chỉ điểm chính thức" checked={list.state.official === true} onChange={(e) => list.setFilter({ official: e.target.checked })} />
        </Col>
        <Col className="text-end">
          {hasPermission(Permissions.ResultExport) && (
            <Button variant="outline-success" size="sm" disabled={exportFile.isPending} onClick={() => exportFile.mutate()}>Xuất Excel</Button>
          )}
        </Col>
      </Row>
      <DataTable data={query.data} columns={columns} rowKey={(r) => r.attemptId} isLoading={query.isLoading} error={query.error} sort={list.state} onSort={list.toggleSort} onPage={list.setPage} />
    </>
  );
}

function AttemptsTab({ examId }: { examId: string }) {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const canManage = hasPermission(Permissions.AttemptManage);
  const [dialog, setDialog] = useState<{ attemptId: string; action: AttemptAction } | null>(null);
  const list = useListQuery();
  const query = useQuery({ queryKey: ["attempts", examId, list.params], queryFn: () => adminApi.attempts(examId, list.params), refetchInterval: 30_000 });

  const columns: Column<AdminAttemptRow>[] = [
    { key: "user", header: "Học viên", sortKey: "userName", render: (a) => <NameCell to={`/admin/attempts/${a.attemptId}`} name={a.fullName || a.userName} code={a.userName} /> },
    { key: "attempt", header: "Lượt", className: "text-nowrap", render: (a) => `#${a.attemptNumber} (v${a.versionNumber})` },
    { key: "status", header: t("common.status"), render: (a) => <Badge bg={attemptVariant[a.status]}>{t(`enums.attemptStatus.${a.status}`)}</Badge> },
    { key: "started", header: "Bắt đầu", sortKey: "startedAt", render: (a) => formatDateTime(a.startedAt) },
    { key: "expired", header: "Hạn", render: (a) => <>{formatDateTime(a.expiredAt)}{a.timeExtensionMinutes > 0 && <Badge bg="info" className="ms-1">+{a.timeExtensionMinutes}′</Badge>}</> },
    { key: "submitted", header: t("attemptMenu.submittedAt"), render: (a) => formatDateTime(a.submittedAt) },
    { key: "score", header: "Điểm", className: "text-nowrap", render: (a) => formatScore(a.totalScore, a.maxScore) },
    { key: "email", header: t("submissionEmail.title"), render: (a) => <SubmissionEmailCell attempt={a} /> },
    { key: "events", header: "Sự kiện", render: (a) => (a.eventCount > 0 ? <Badge bg="warning" text="dark">{a.eventCount}</Badge> : 0) },
    {
      key: "actions",
      header: <span className="visually-hidden">{t("attemptMenu.open")}</span>,
      className: "text-end",
      render: (a) => (
        <RowActions
          label={a.fullName || a.userName}
          actions={[
            { label: t("attemptMenu.view"), icon: "bi-eye", to: `/admin/attempts/${a.attemptId}` },
            { label: t("attemptMenu.extend"), icon: "bi-clock-history", show: canManage && a.status === "IN_PROGRESS", onClick: () => setDialog({ attemptId: a.attemptId, action: "extend" }) },
            { label: t("attemptMenu.forceSubmit"), icon: "bi-send-check", show: canManage && a.status === "IN_PROGRESS", onClick: () => setDialog({ attemptId: a.attemptId, action: "force" }) },
            { label: t("attemptMenu.cancel"), icon: "bi-x-circle", danger: true, show: canManage && a.status !== "CANCELLED", onClick: () => setDialog({ attemptId: a.attemptId, action: "cancel" }) },
          ]}
        />
      ),
    },
  ];

  return (
    <>
      <Row className="g-2 mb-3">
        <Col md={4}>
          <SearchBox value={list.state.keyword ?? ""} onSearch={(keyword) => list.setFilter({ keyword })} placeholder="Tìm theo mã, tên học viên..." />
        </Col>
        <Col md={3}>
          <Form.Select size="sm" aria-label={t("common.status")} value={String(list.state.status ?? "")} onChange={(e) => list.setFilter({ status: e.target.value })}>
            <option value="">{t("common.all")}</option>
            {(["IN_PROGRESS", "SUBMITTED", "AUTO_SUBMITTED", "CANCELLED"] as const).map((s) => (
              <option key={s} value={s}>{t(`enums.attemptStatus.${s}`)}</option>
            ))}
          </Form.Select>
        </Col>
      </Row>
      <div className="attempts-list">
        <DataTable data={query.data} columns={columns} rowKey={(a) => a.attemptId} isLoading={query.isLoading} error={query.error} sort={list.state} onSort={list.toggleSort} onPage={list.setPage} />
      </div>
      {dialog && <AttemptActionDialogs {...dialog} onClose={() => setDialog(null)} />}
    </>
  );
}

/** Số ký tự đầu của nội dung câu mà API thống kê trả về (contentPreview). */
const PREVIEW_LENGTH = 200;

/**
 * Đoạn trích một dòng, giữ nguyên công thức $…$ để vẽ bằng KaTeX.
 * Nội dung bị API cắt giữa một công thức thì bỏ phần công thức dở và thêm dấu "…".
 */
function mathExcerpt(preview: string): string {
  const formulas: string[] = [];
  let text = preview.replace(/\\[\s\S]|\$\$[\s\S]+?\$\$|\$[^$]+\$/g, (m) => {
    formulas.push(m.replace(/\s+/g, " "));
    return `\uE000${formulas.length - 1}\uE001`;
  });
  const open = text.indexOf("$");
  if (open >= 0 && preview.length >= PREVIEW_LENGTH) {
    text = `${text.slice(0, open).trimEnd()}…`;
  }
  return markdownExcerpt(text).replace(/\uE000(\d+)\uE001/g, (_, i: string) => formulas[Number(i)] ?? "");
}

function StatsTab({ examId }: { examId: string }) {
  const { t } = useTranslation();
  const query = useQuery({ queryKey: ["question-stats", examId], queryFn: () => adminApi.questionStats(examId) });
  if (query.error) {
    return <ErrorAlert error={query.error} />;
  }
  if (!query.data) {
    return <Loading />;
  }
  return (
    <div className="table-responsive">
      <Table size="sm" className="align-middle">
        <thead>
          <tr>
            <th>Câu</th>
            <th>Nội dung</th>
            <th>Lượt làm</th>
            <th>Đúng / Sai / Bỏ trống</th>
            <th style={{ minWidth: 160 }}>Tỉ lệ đúng</th>
            <th>Phân bố lựa chọn</th>
          </tr>
        </thead>
        <tbody>
          {query.data.map((s) => (
            <tr key={s.examQuestionId}>
              <td>{s.order}{s.isVoided && <Badge bg="dark" className="ms-1">hủy</Badge>}</td>
              <td className="small">
                <Badge bg="light" text="dark">{t(`enums.questionType.${s.type}`)}</Badge> <MarkdownView content={mathExcerpt(s.contentPreview)} inline />
              </td>
              <td>{s.attemptCount}</td>
              <td>{s.correctCount} / {s.wrongCount} / {s.blankCount}</td>
              <td>
                {s.correctRate == null ? "—" : (
                  <ProgressBar
                    now={s.correctRate}
                    label={`${formatNumber(s.correctRate)}%`}
                    variant={s.correctRate < 30 ? "danger" : s.correctRate < 60 ? "warning" : "success"}
                    aria-label={`Tỉ lệ đúng ${formatNumber(s.correctRate)}%`}
                  />
                )}
              </td>
              <td className="small">{s.optionDistribution.map((o) => `${o.optionCode}: ${o.selectedCount}`).join(" · ") || "—"}</td>
            </tr>
          ))}
        </tbody>
      </Table>
      <p className="small text-secondary">Câu có tỉ lệ đúng rất thấp có thể là câu quá khó hoặc sai đáp án.</p>
    </div>
  );
}

/** Lịch sử sửa đáp án / hủy câu của mọi phiên bản (D-11); điểm cũ nằm ở lịch sử điểm của từng lượt thi. */
function CorrectionsTab({ examId }: { examId: string }) {
  const query = useQuery({ queryKey: ["answer-key-corrections", examId], queryFn: () => examsApi.answerKeyCorrections(examId) });
  if (query.error) {
    return <ErrorAlert error={query.error} />;
  }
  if (!query.data) {
    return <Loading />;
  }
  if (query.data.length === 0) {
    return <p className="text-secondary">Chưa có lần sửa đáp án hay hủy câu nào.</p>;
  }
  return (
    <div className="table-responsive">
      <Table size="sm" bordered className="align-middle">
        <thead>
          <tr>
            <th>Thời điểm</th>
            <th>Câu</th>
            <th>Thao tác</th>
            <th>Đáp án cũ</th>
            <th>Đáp án mới</th>
            <th>Lý do</th>
            <th className="text-end">Bài chấm lại</th>
            <th>Người thực hiện</th>
          </tr>
        </thead>
        <tbody>
          {query.data.map((c) => (
            <tr key={c.id}>
              <td className="text-nowrap">{formatDateTime(c.correctedAt)}</td>
              <td className="text-nowrap">v{c.versionNumber} · câu {c.questionOrder}</td>
              <td>
                {c.correctionType === "VOID" ? <Badge bg="danger">Hủy câu</Badge> : <Badge bg="primary">Sửa đáp án</Badge>}
              </td>
              <td className="small">{describeAnswerKey(c.oldKeyJson)}</td>
              <td className="small">{c.correctionType === "VOID" ? "—" : describeAnswerKey(c.newKeyJson)}</td>
              <td className="small">{c.reason}</td>
              <td className="text-end">{c.affectedAttemptCount}</td>
              <td>{c.correctedByName}</td>
            </tr>
          ))}
        </tbody>
      </Table>
    </div>
  );
}

const answerKeyLabels: Record<string, string> = {
  correctOptions: "Đáp án đúng",
  acceptedAnswers: "Chấp nhận",
  correctAnswerNumber: "Số",
  numericTolerance: "Sai số",
  isVoided: "Đã hủy",
};

/** Hiển thị gọn đáp án lưu dạng JSON: "Đáp án đúng: A, C · Sai số: 0". */
function describeAnswerKey(json: string): string {
  try {
    const value: unknown = JSON.parse(json);
    if (value === null || typeof value !== "object" || Array.isArray(value)) {
      return String(value);
    }
    return Object.entries(value as Record<string, unknown>)
      .filter(([, v]) => v !== null && v !== undefined && !(Array.isArray(v) && v.length === 0))
      .map(([k, v]) => `${answerKeyLabels[k] ?? k}: ${Array.isArray(v) ? v.join(", ") : typeof v === "boolean" ? (v ? "có" : "không") : String(v)}`)
      .join(" · ");
  } catch {
    return json;
  }
}

/** Chi tiết một lượt thi cho admin: câu trả lời, đáp án, sự kiện, thao tác (docs/06-frontend.md mục 3.4). */
export function AttemptAdminPage() {
  const { t } = useTranslation();
  const { attemptId = "" } = useParams();
  const { hasPermission } = useAuth();
  const query = useQuery({ queryKey: ["admin-attempt", attemptId], queryFn: () => adminApi.attempt(attemptId) });
  const [dialog, setDialog] = useState<AttemptAction | null>(null);

  if (query.error) {
    return <ErrorAlert error={query.error} />;
  }
  if (!query.data) {
    return <Loading />;
  }
  const a = query.data;
  const canManage = hasPermission(Permissions.AttemptManage);
  const correctCount = a.correctCount ?? a.answers.filter((q) => q.isCorrect === true).length;
  const durationSeconds = a.submittedAt ? Math.max(0, Math.round((Date.parse(a.submittedAt) - Date.parse(a.startedAt)) / 1000)) : null;

  return (
    <>
      <BackLink to={`/admin/exams/${a.examId}/results`} label={a.examName} />
      <PageHeader
        title={`${a.fullName} (${a.userName}) — lượt #${a.attemptNumber}`}
        actions={
          canManage && (
            <>
              {a.status === "IN_PROGRESS" && <Button variant="outline-primary" onClick={() => setDialog("extend")}>Gia hạn</Button>}
              {a.status === "IN_PROGRESS" && <Button variant="outline-warning" onClick={() => setDialog("force")}>Buộc nộp</Button>}
              {a.status !== "CANCELLED" && <Button variant="outline-danger" onClick={() => setDialog("cancel")}>Hủy lượt</Button>}
            </>
          )
        }
      >
        {/* Nền cam / xanh trời cần chữ tối mới đủ tương phản */}
        <Badge bg={attemptVariant[a.status]} text={a.status === "IN_PROGRESS" || a.status === "AUTO_SUBMITTED" ? "dark" : undefined}>
          {t(`enums.attemptStatus.${a.status}`)}
        </Badge>{" "}
        {a.submitReason && <span className="small text-secondary">{t(`enums.submitReason.${a.submitReason}`)}</span>}
      </PageHeader>
      <Card className="result-summary mb-3">
        <Card.Body>
          <div className="result-summary-head">
            <div className="min-w-0">
              <div className="result-summary-exam text-truncate">
                {a.examName} · v{a.versionNumber}
              </div>
              <h2 className="result-summary-title">Kết quả bài làm</h2>
              <div className="result-summary-meta">
                <span>Bắt đầu {formatDateTime(a.startedAt)}</span>
                <span>Nộp lúc {formatDateTime(a.submittedAt)}</span>
                {a.gradingRevision != null && a.gradingRevision > 1 && <span>Đã chấm lại lần {a.gradingRevision - 1}</span>}
              </div>
            </div>
            {a.totalScore != null && (
              <div className="result-summary-score">
                <div className="result-score-value">
                  {formatScore(a.totalScore, a.maxScore)}
                  <small> điểm</small>
                </div>
                {a.passed != null && <span className={`result-verdict ${a.passed ? "is-pass" : "is-fail"}`}>{a.passed ? "Đạt" : "Chưa đạt"}</span>}
              </div>
            )}
          </div>
          {a.totalScore != null && (
            <>
              <div className="result-progress" role="img" aria-label={`Tỉ lệ ${formatNumber(a.percentage)}%`}>
                <span style={{ width: `${Math.min(100, Math.max(0, a.percentage ?? 0))}%` }} />
              </div>
              <dl className="result-figures">
                <div>
                  <dt>Tỉ lệ</dt>
                  <dd>{formatNumber(a.percentage)}%</dd>
                </div>
                <div>
                  <dt>Số câu đúng</dt>
                  <dd>
                    {correctCount}/{a.answers.length}
                  </dd>
                </div>
                <div>
                  <dt>Câu chưa đúng</dt>
                  <dd>{a.answers.filter((q) => q.isCorrect === false && !q.isVoided).length}</dd>
                </div>
                <div>
                  <dt>Thời gian làm bài</dt>
                  <dd>{durationSeconds == null ? "—" : formatDuration(durationSeconds)}</dd>
                </div>
              </dl>
            </>
          )}
        </Card.Body>
      </Card>

      <Row className="g-3 mb-3">
        <Col md={6}>
          <Card className="h-100">
            <Card.Body className="small">
              <h2 className="h6">Thông tin lượt thi</h2>
              <dl className="row mb-0">
                <dt className="col-5 fw-normal text-secondary">Hạn nộp</dt><dd className="col-7">{formatDateTime(a.expiredAt)} {a.timeExtensionMinutes > 0 && `(gia hạn ${a.timeExtensionMinutes} phút)`}</dd>
                <dt className="col-5 fw-normal text-secondary">IP bắt đầu / nộp</dt><dd className="col-7">{a.startedIp ?? "—"} / {a.submittedIp ?? "—"}</dd>
                <dt className="col-5 fw-normal text-secondary">Trình duyệt</dt><dd className="col-7 text-break">{a.startedUserAgent ?? "—"}</dd>
                {a.cancelReason && (<><dt className="col-5 fw-normal text-secondary">Lý do hủy</dt><dd className="col-7">{a.cancelReason}</dd></>)}
              </dl>
            </Card.Body>
          </Card>
        </Col>
        <Col md={6}>
          <Card className="h-100">
            <Card.Body>
              <h2 className="h6">Sự kiện ({a.events.length})</h2>
              <div style={{ maxHeight: 220, overflowY: "auto" }}>
                <Table size="sm" className="small mb-0">
                  <tbody>
                    {a.events.map((e, i) => (
                      <tr key={i}>
                        <td>{formatDateTime(e.serverTime)}</td>
                        <td><code>{e.type}</code></td>
                        <td>{e.ipAddress}</td>
                      </tr>
                    ))}
                  </tbody>
                </Table>
              </div>
            </Card.Body>
          </Card>
        </Col>
      </Row>

      <AttemptFeedbackCard
        audience="teacher"
        questions={a.answers.map((q) => ({
          order: q.order,
          // Tự luận không tính điểm (D-70): không xếp vào câu đúng / sai
          isCorrect: q.type === "ESSAY" ? null : q.isCorrect,
          isVoided: q.isVoided,
          answered: q.isAnswered,
          timeSpentSeconds: q.timeSpentSeconds,
          slowThresholdSeconds: q.slowThresholdSeconds,
        }))}
      />

      <MediaUrls value={a.media}>
        <div className="review-section-head">
          <h2 className="h6 mb-0">Chi tiết từng câu</h2>
          <span className="small text-secondary">{a.answers.length} câu</span>
        </div>
        <nav className="review-jump mb-3" aria-label="Đi tới câu">
          {a.answers.map((q) => (
            <a key={q.attemptQuestionId} href={`#review-q-${q.order}`} className={`review-jump-item ${reviewStatus(q)}`} aria-label={`Đi tới câu ${q.order}`}>
              {q.order}
            </a>
          ))}
        </nav>
        {a.answers.map((q) => (
          <ReviewQuestionView
            key={q.attemptQuestionId}
            audience="teacher"
            extra={q.isMarkedForReview ? <span className="q-time">{t("result.markedForReview")}</span> : undefined}
            q={{
              id: q.attemptQuestionId,
              order: q.order,
              content: q.content,
              contentFormat: "MARKDOWN",
              type: q.type,
              answerDataType: q.answerDataType,
              maxScore: q.maxScore,
              options: (q.options ?? []).map((o) => ({ code: o.optionCode, content: o.content })),
              selectedOptions: q.selectedOptions,
              answerText: q.answerText,
              correctOptions: q.options?.length ? q.options.filter((o) => o.isCorrect).map((o) => o.optionCode) : q.correctOptions,
              acceptedAnswers: q.acceptedAnswers,
              correctAnswerNumber: q.correctAnswerNumber,
              isCorrect: q.isCorrect,
              // Đề chấm tay mà chưa có điểm: hiện "chờ chấm" thay vì 0 điểm (D-80)
              score: q.type === "ESSAY" && q.maxScore > 0 && q.isAnswered && q.manualScore == null ? null : q.score,
              images: q.images,
              gradedImages: q.gradedImages,
              isVoided: q.isVoided,
              explanation: q.explanation ?? null,
              theoryBasis: q.theoryBasis ?? null,
              manualComment: q.manualComment ?? null,
              timeSpentSeconds: q.timeSpentSeconds,
              slowThresholdSeconds: q.slowThresholdSeconds,
            }}
          />
        ))}
      </MediaUrls>

      <AttemptActionDialogs attemptId={attemptId} action={dialog} onClose={() => setDialog(null)} />
    </>
  );
}

export function AuditLogsPage() {
  const { t } = useTranslation();
  const list = useListQuery({ pageSize: 50 });
  const query = useQuery({ queryKey: ["audit", list.params], queryFn: () => adminApi.auditLogs(list.params) });
  const [detail, setDetail] = useState<AuditLog | null>(null);

  const columns: Column<AuditLog>[] = [
    { key: "time", header: "Thời điểm", render: (l) => formatDateTime(l.createdAt) },
    { key: "user", header: "Người thực hiện", render: (l) => l.userName ?? "—" },
    { key: "action", header: "Thao tác", render: (l) => <code>{l.action}</code> },
    { key: "entity", header: "Đối tượng", render: (l) => (l.entityName ? `${l.entityName}` : "—") },
    { key: "reason", header: t("common.reason"), render: (l) => l.reason ?? "" },
    { key: "ip", header: "IP", render: (l) => l.ipAddress ?? "" },
    { key: "detail", header: "", className: "text-nowrap", render: (l) => (l.oldValue || l.newValue ? <Button size="sm" variant="link" onClick={() => setDetail(l)}>{t("common.detail")}</Button> : null) },
  ];

  return (
    <>
      <PageHeader title={t("nav.auditLogs")} />
      <Row className="g-2 mb-3">
        <Col md={4}>
          <Form.Control size="sm" aria-label="Thao tác" placeholder="Mã thao tác, ví dụ EXAM_PUBLISHED" defaultValue="" onBlur={(e) => list.setFilter({ action: e.target.value.trim() })} />
        </Col>
        <Col md={3}>
          <Form.Control size="sm" type="date" aria-label="Từ ngày" onChange={(e) => list.setFilter({ from: e.target.value ? new Date(`${e.target.value}T00:00:00+07:00`).toISOString() : "" })} />
        </Col>
        <Col md={3}>
          <Form.Control size="sm" type="date" aria-label="Đến ngày" onChange={(e) => list.setFilter({ to: e.target.value ? new Date(`${e.target.value}T23:59:59+07:00`).toISOString() : "" })} />
        </Col>
      </Row>
      <DataTable data={query.data} columns={columns} rowKey={(l) => String(l.id)} isLoading={query.isLoading} error={query.error} onPage={list.setPage} />
      <ConfirmDialog show={!!detail} title={detail?.action ?? ""} onCancel={() => setDetail(null)} onConfirm={() => setDetail(null)} confirmText={t("common.close")}>
        {detail && (
          <>
            <div className="small text-secondary">Trước</div>
            <MarkdownView content={"```json\n" + pretty(detail.oldValue) + "\n```"} />
            <div className="small text-secondary">Sau</div>
            <MarkdownView content={"```json\n" + pretty(detail.newValue) + "\n```"} />
          </>
        )}
      </ConfirmDialog>
    </>
  );
}

function pretty(json: string | null): string {
  if (!json) {
    return "—";
  }
  try {
    return JSON.stringify(JSON.parse(json), null, 2);
  } catch {
    return json;
  }
}
