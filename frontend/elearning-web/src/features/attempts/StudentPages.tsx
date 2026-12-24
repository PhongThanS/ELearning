import { useEffect, useState, type ReactNode } from "react";
import { Alert, Badge, Button, Card, Col, ListGroup, ProgressBar, Row, Table } from "react-bootstrap";
import { Link, useLocation, useNavigate, useParams, useSearchParams } from "react-router";
import { useTranslation } from "react-i18next";
import { keepPreviousData, useInfiniteQuery, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { studentApi } from "../../services/api";
import { ConfirmDialog, Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { describeError } from "../../utils/errors";
import { availabilityText, availabilityVariant } from "../../constants/ui";
import { MarkdownView } from "../../components/common/MarkdownView";
import { MediaUrls } from "../../components/common/MediaUrls";
import { Pager } from "../../components/common/DataTable";
import { InfiniteSentinel } from "../../components/common/InfiniteScroll";
import { formatDateRange, formatDateTime, formatDuration, formatNumber, formatScore } from "../../utils/format";
import {
  QuestionReportCard,
  QuestionReportDialog,
  ReportQuestionButton,
  useMyQuestionReports,
} from "../questionReports/StudentQuestionReports";
import type { ExamAvailability, ExamKind, StudentExamDetail, StudentExamItem, StudentPracticeSection } from "../../types/api";
import { SubmittedCard } from "./SubmittedCard";
import { ReviewQuestionView, reviewStatus } from "./ReviewQuestionView";
import { AttemptFeedbackCard } from "./AttemptFeedbackCard";
import { AssignedExamsCard } from "../student/AssignedExams";
import { PracticeLeaderboard } from "../student/StudentPortal";
import { LiveSearch, SpBadge } from "../student/StudentUi";
import { refreshExamLists } from "../student/studentQueries";
import { evaluateScore, score10, sortHistory, type HistorySort } from "../student/studentPortalLogic";

export { AssignedExamsPage } from "../student/AssignedExams";

/** Màu nhấn cố định theo đề (cùng đề luôn cùng màu), xem .accent-* trong theme.scss. */
const EXAM_ACCENTS = ["indigo", "sky", "teal", "violet", "orange", "pink", "green", "amber"];
function examAccent(examId: string): string {
  let hash = 0;
  for (const ch of examId) {
    hash = (hash * 31 + ch.charCodeAt(0)) >>> 0;
  }
  return EXAM_ACCENTS[hash % EXAM_ACCENTS.length]!;
}

const AVAILABILITY_ICON: Record<ExamAvailability, string> = {
  AVAILABLE: "bi-play-circle-fill",
  IN_PROGRESS: "bi-hourglass-split",
  NOT_STARTED: "bi-calendar-event",
  NO_ATTEMPTS_LEFT: "bi-check2-circle",
  ENDED: "bi-flag-fill",
  CLOSED: "bi-lock-fill",
};

/**
 * Phòng luyện (D-49, D-52): mỗi mục gốc là một ô (giống thẻ đề); bấm ô để mở trang riêng của mục với danh sách đề.
 * Gõ tìm kiếm thì tìm đề trong toàn Phòng luyện và hiện kết quả thay cho lưới ô.
 */
export function StudentExamsPage() {
  const { t } = useTranslation();
  const [keyword, setKeyword] = useState("");
  // Nút lọc theo mục gốc như file thiết kế (D-75): "" = tất cả
  const [chip, setChip] = useState("");
  const sections = useQuery({ queryKey: ["student-practice-room"], queryFn: () => studentApi.practiceRoom() });
  const search = useQuery({
    queryKey: ["student-exams", "practice-search", keyword],
    queryFn: () => studentApi.exams({ page: 1, pageSize: 30, inPracticeRoom: true, keyword }),
    enabled: keyword.trim() !== "",
    placeholderData: keepPreviousData,
  });
  const list = sections.data ?? [];
  const roots = list.filter((s) => s.parentId === null);

  return (
    <>
      <h1 className="visually-hidden">{t("student.exams")}</h1>
      <PracticeLeaderboard />
      {sections.error && <ErrorAlert error={sections.error} onRetry={() => void sections.refetch()} />}
      {sections.isLoading && <Loading />}
      {sections.data && list.length === 0 && <Empty text={t("student.noSections")} />}
      {list.length > 0 && (
        <div className="sp-searchbar">
          <LiveSearch value={keyword} onSearch={setKeyword} placeholder={t("student.searchExams")} />
          {!keyword.trim() && (
            <div className="sp-pills" role="group" aria-label={t("student.filterSections")}>
              {[{ id: "", name: t("common.all") }, ...roots].map((r) => (
                <button
                  key={r.id || "all"}
                  type="button"
                  className={`sp-pill ${chip === r.id ? "active" : ""}`}
                  aria-pressed={chip === r.id}
                  onClick={() => setChip(r.id)}
                >
                  {r.name}
                </button>
              ))}
            </div>
          )}
        </div>
      )}
      {keyword.trim() ? (
        <>
          {search.error && <ErrorAlert error={search.error} onRetry={() => void search.refetch()} />}
          {search.isLoading && <Loading />}
          {search.data && search.data.items.length === 0 && <Empty text={t("student.noSearchResultAll")} />}
          <ExamGrid items={search.data?.items ?? []} busy={search.isFetching} />
        </>
      ) : (
        <div className="sp-grid3">
          {roots
            .filter((section) => !chip || section.id === chip)
            .map((section) => (
              <SectionCard key={section.id} section={section} subsections={list.filter((s) => s.parentId === section.id)} />
            ))}
          {!chip && <AssignedExamsCard />}
        </div>
      )}
    </>
  );
}

/** Ô một mục (file thiết kế, D-76): tên, nhãn gộp số đề và số mục con, tiến độ. Không có nút: cả ô là một liên kết. */
function SectionCard({
  section,
  subsections,
  to,
}: {
  section: StudentPracticeSection;
  subsections: StudentPracticeSection[];
  /** Mặc định: trang của mục. */
  to?: string;
}) {
  const { t } = useTranslation();
  const total = section.examCount + subsections.reduce((sum, c) => sum + c.examCount, 0);
  const children = subsections.filter((c) => c.examCount > 0).length;
  const empty = total === 0;
  const done = (section.doneCount ?? 0) + subsections.reduce((sum, c) => sum + (c.doneCount ?? 0), 0);
  const percent = total > 0 ? Math.floor((done * 100) / total) : 0;
  return (
    <Card className={`h-100 sp-subj accent-${examAccent(section.id)}`}>
      <h2>{section.name}</h2>
      <SpBadge tone={empty ? "gray" : percent >= 50 ? "green" : percent > 0 ? "orange" : "purple"}>
        {t("student.sectionExams", { count: total })}{children > 0 && ` • ${t("student.sectionChildCount", { count: children })}`}
      </SpBadge>
      {section.description && <p className="section-card-desc">{section.description}</p>}
      {empty ? (
        <span className="sp-empty">{t("student.sectionNoExam")}</span>
      ) : (
        <div className="sp-prog">
          <div className="sp-prog-h">
            <span>{t("student.progress")}</span>
            <span>
              {t("student.progressValue", { done, total, percent })}
            </span>
          </div>
          <div
            className={`sp-bar ${percent >= 50 ? "is-high" : ""}`}
            role="progressbar"
            aria-label={t("student.progressOf", { name: section.name })}
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={percent}
          >
            <i style={{ width: `${percent}%` }} />
          </div>
        </div>
      )}
      <Link
        to={to ?? `/student/exams/sections/${section.id}`}
        className="sp-subj-link"
        aria-label={t("student.openSection", { name: section.name })}
      />
    </Card>
  );
}

/** Số đề mỗi trang ở trang riêng của một mục (3 cột × 3 hàng). */
const PRACTICE_PAGE_SIZE = 9;

function useSectionExams(sectionId: string, keyword: string, page: number, pageSize: number) {
  return useQuery({
    queryKey: ["student-exams", "section", sectionId, keyword, page, pageSize],
    queryFn: () => studentApi.exams({ page, pageSize, sectionId, keyword: keyword || undefined }),
    placeholderData: keepPreviousData,
  });
}

function ExamGrid({ items, busy }: { items: StudentExamItem[]; busy: boolean }) {
  return (
    <Row xs={1} md={2} lg={3} className="g-3" aria-busy={busy}>
      {items.map((exam) => (
        <Col key={exam.examId}>
          <ExamCard exam={exam} />
        </Col>
      ))}
    </Row>
  );
}

/**
 * Trang riêng của một mục Phòng luyện.
 * - Mục có mục con: lưới ô mục con (cùng kiểu ô ở trang Phòng luyện), thêm ô "Đề chung" nếu mục có đề đặt thẳng vào nó.
 * - Mục không có mục con, hoặc mở "Đề chung" (?own=1): danh sách đề, 9 đề mỗi trang; trang và từ khóa nằm trên URL.
 */
export function StudentPracticeSectionPage() {
  const { t } = useTranslation();
  const { sectionId = "" } = useParams();
  const [params, setParams] = useSearchParams();
  const keyword = params.get("q") ?? "";
  const page = Math.max(1, Math.trunc(Number(params.get("page"))) || 1);
  const ownOnly = params.get("own") === "1";
  const sections = useQuery({ queryKey: ["student-practice-room"], queryFn: () => studentApi.practiceRoom() });
  const section = sections.data?.find((s) => s.id === sectionId);
  const parent = sections.data?.find((s) => s.id === section?.parentId);
  const children = (sections.data ?? []).filter((s) => s.parentId === sectionId);
  const showChildren = children.length > 0 && !ownOnly;

  const go = (next: { keyword?: string; page?: number }) => {
    const k = next.keyword ?? keyword;
    const p = next.page ?? page;
    // Từ khóa đổi theo từng lần gõ: không thêm mỗi lần một mục vào lịch sử trình duyệt
    setParams(
      { ...(ownOnly ? { own: "1" } : {}), ...(k ? { q: k } : {}), ...(p > 1 ? { page: String(p) } : {}) },
      { replace: next.keyword !== undefined },
    );
  };

  // Quay lại: "Đề chung" → trang mục; mục con → mục cha; mục gốc → Phòng luyện
  const back = ownOnly && children.length > 0
    ? { to: `/student/exams/sections/${sectionId}`, label: section?.name ?? t("student.backToPracticeRoom") }
    : parent
      ? { to: `/student/exams/sections/${parent.id}`, label: parent.name }
      : { to: "/student/exams", label: t("student.backToPracticeRoom") };

  return (
    <>
      <Link to={back.to} className="small d-inline-block mb-2">
        ← {back.label}
      </Link>
      {sections.error && <ErrorAlert error={sections.error} onRetry={() => void sections.refetch()} />}
      {sections.isLoading && <Loading />}
      {sections.data && !section && <Empty text={t("student.sectionNotFound")} />}
      {section && (
        <>
          <section className="page-hero mb-4">
            <div className="position-relative" style={{ zIndex: 1 }}>
              <div className="opacity-75 small">{parent?.name ?? t("nav.practiceRoom")}</div>
              <h1 className="h3 fw-bold mb-1">
                {section.name}
                {ownOnly && children.length > 0 && ` — ${t("student.sectionGeneral")}`}
              </h1>
              {section.description && <p className="mb-0 opacity-75">{section.description}</p>}
            </div>
          </section>
          {showChildren ? (
            <div className="sp-grid3">
              {section.examCount > 0 && (
                <SectionCard
                  section={{ ...section, name: t("student.sectionGeneral"), description: null }}
                  subsections={[]}
                  to={`/student/exams/sections/${section.id}?own=1`}
                />
              )}
              {children.map((c) => (
                <SectionCard key={c.id} section={c} subsections={[]} />
              ))}
            </div>
          ) : (
            <SectionExamList sectionId={sectionId} keyword={keyword} page={page} onKeyword={(k) => go({ keyword: k, page: 1 })} onPage={(p) => go({ page: p })} />
          )}
        </>
      )}
    </>
  );
}

/** Danh sách đề của một mục (chỉ đề đặt thẳng vào mục đó), có tìm kiếm và phân trang. */
function SectionExamList({
  sectionId,
  keyword,
  page,
  onKeyword,
  onPage,
}: {
  sectionId: string;
  keyword: string;
  page: number;
  onKeyword: (keyword: string) => void;
  onPage: (page: number) => void;
}) {
  const { t } = useTranslation();
  const query = useSectionExams(sectionId, keyword, page, PRACTICE_PAGE_SIZE);
  const items = query.data?.items ?? [];
  return (
    <>
      <div className="sp-searchbar">
        <LiveSearch value={keyword} onSearch={onKeyword} placeholder={t("student.searchExams")} />
      </div>
      {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
      {query.isLoading && <Loading />}
      {query.data && items.length === 0 && <Empty text={t(keyword ? "student.noSearchResult" : "student.noExamsInSection")} />}
      <ExamGrid items={items} busy={query.isFetching} />
      {query.data && query.data.totalPages > 1 && (
        <div className="mt-3">
          <Pager data={query.data} onPage={onPage} label={t("practiceRoom.examCount", { count: query.data.totalCount })} />
        </div>
      )}
    </>
  );
}

function ExamCard({ exam }: { exam: StudentExamItem }) {
  const { t } = useTranslation();
  const accent = examAccent(exam.examId);
  const actionable = exam.availability === "AVAILABLE" || exam.availability === "IN_PROGRESS";
  return (
    <Card className={`h-100 exam-card accent-${accent}`}>
      <div className="exam-card-band" />
      <Card.Body className="d-flex flex-column">
        <div className="d-flex align-items-start gap-3 mb-3">
          <span className="stat-icon" aria-hidden="true">
            <i className={`bi ${AVAILABILITY_ICON[exam.availability]}`} />
          </span>
          <div className="min-w-0 flex-grow-1">
            <Card.Title as="h3" className="h6 mb-1">{exam.name}</Card.Title>
            <Badge bg={availabilityVariant[exam.availability]} text={availabilityText[exam.availability]}>{t(`enums.availability.${exam.availability}`)}</Badge>
            <ExamKindBadge kind={exam.kind} />
          </div>
        </div>
        <ul className="list-unstyled small text-secondary mb-3 d-grid gap-1">
          <li>
            <i className="bi bi-stopwatch me-2" aria-hidden="true" />
            {exam.durationMinutes === 0
              ? t(exam.kind === "PRACTICE" ? "student.unlimitedTimePractice" : "student.unlimitedTime")
              : t("student.duration", { minutes: exam.durationMinutes })} · {t("student.questions", { count: exam.questionCount })}
          </li>
          {(exam.startAt || exam.endAt) && (
            <li>
              <i className="bi bi-calendar3 me-2" aria-hidden="true" />
              {formatDateTime(exam.startAt)} – {formatDateTime(exam.endAt)}
            </li>
          )}
          {exam.officialScore != null && (
            <li className="text-body fw-semibold">
              <i className="bi bi-star-fill text-warning me-2" aria-hidden="true" />
              {t("student.officialScore", { score: formatNumber(exam.officialScore) })}
            </li>
          )}
        </ul>
        {exam.kind === "PRACTICE" ? (
          <div className="small text-secondary mb-3">
            <i className="bi bi-arrow-repeat me-1" aria-hidden="true" />
            Đã làm {exam.usedAttempts} lần · làm lại không giới hạn
          </div>
        ) : (
          <>
            <div className="small text-secondary mb-1">{t("student.attempts", { used: exam.usedAttempts, max: exam.maxAttempts })}</div>
            <ProgressBar
              now={exam.maxAttempts > 0 ? (exam.usedAttempts / exam.maxAttempts) * 100 : 0}
              className="mb-3"
              aria-label={t("student.attempts", { used: exam.usedAttempts, max: exam.maxAttempts })}
            />
          </>
        )}
        <Link to={`/student/exams/${exam.examId}`} className={`btn btn-sm mt-auto ${actionable ? "btn-primary" : "btn-outline-primary"}`}>
          {exam.availability === "IN_PROGRESS" ? t("student.continue") : actionable ? t("student.start") : t("common.detail")}
          <i className="bi bi-arrow-right ms-1" aria-hidden="true" />
        </Link>
      </Card.Body>
    </Card>
  );
}

// ======================= Lớp của tôi (D-28) =======================

export function MyClassesPage() {
  const { t } = useTranslation();
  const query = useQuery({ queryKey: ["student-classes"], queryFn: studentApi.classes });

  return (
    <>
      <h1 className="h4 mb-3">
        <i className="bi bi-easel2-fill text-primary me-2" aria-hidden="true" />
        {t("nav.myClasses")}
      </h1>
      {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
      {query.isLoading && <Loading />}
      {query.data && query.data.length === 0 && <Empty text={t("student.noClasses")} />}
      <Row xs={1} md={2} lg={3} className="g-3">
        {query.data?.map((c) => (
          <Col key={c.id}>
            <Card className={`h-100 exam-card accent-${examAccent(c.id)}`}>
              <div className="exam-card-band" />
              <Card.Body className="d-flex flex-column">
                <div className="d-flex align-items-start gap-3 mb-3">
                  <span className="stat-icon" aria-hidden="true">
                    <i className="bi bi-easel2-fill" />
                  </span>
                  <div className="min-w-0 flex-grow-1">
                    <Card.Title as="h2" className="h6 mb-1">{c.name}</Card.Title>
                    <Badge bg="light" text="dark" className="border">{c.code}</Badge>
                  </div>
                </div>
                <ul className="list-unstyled small text-secondary mb-3 d-grid gap-1">
                  {c.schoolYear && (
                    <li>
                      <i className="bi bi-calendar2-range me-2" aria-hidden="true" />
                      {t("student.schoolYear", { year: c.schoolYear })}
                    </li>
                  )}
                  {(c.startDate || c.endDate) && (
                    <li>
                      <i className="bi bi-calendar-week me-2" aria-hidden="true" />
                      {formatDateRange(c.startDate, c.endDate)}
                    </li>
                  )}
                  <li>
                    <i className="bi bi-people me-2" aria-hidden="true" />
                    {t("student.classStats", { students: c.studentCount, exams: c.examCount })}
                  </li>
                </ul>
                {c.description && <p className="small mb-3">{c.description}</p>}
                <Link to={`/student/classes/${c.id}`} className="btn btn-sm btn-outline-primary mt-auto">
                  {t("student.classExams")}
                  <i className="bi bi-arrow-right ms-1" aria-hidden="true" />
                </Link>
              </Card.Body>
            </Card>
          </Col>
        ))}
      </Row>
    </>
  );
}

export function MyClassDetailPage() {
  const { t } = useTranslation();
  const { classId = "" } = useParams();
  const classes = useQuery({ queryKey: ["student-classes"], queryFn: studentApi.classes });
  const exams = useInfiniteQuery({
    queryKey: ["student-exams", "class", classId],
    initialPageParam: 1,
    queryFn: ({ pageParam }) => studentApi.exams({ page: pageParam, pageSize: 18, classroomId: classId }),
    getNextPageParam: (last) => (last.page < last.totalPages ? last.page + 1 : undefined),
  });
  const classExams = exams.data?.pages.flatMap((p) => p.items) ?? [];
  const classroom = classes.data?.find((c) => c.id === classId);

  return (
    <>
      <Link to="/student/classes" className="small">← {t("nav.myClasses")}</Link>
      <h1 className="h4 mt-2 mb-1">{classroom ? `${classroom.name} (${classroom.code})` : t("nav.myClasses")}</h1>
      {classroom?.schoolYear && <p className="text-secondary small">{t("student.schoolYear", { year: classroom.schoolYear })}</p>}
      {classes.data && !classroom && <Alert variant="warning">{t("student.classNotFound")}</Alert>}
      {exams.error && <ErrorAlert error={exams.error} onRetry={() => void exams.refetch()} />}
      {exams.isLoading && <Loading />}
      {exams.data && classExams.length === 0 && <Empty text={t("student.noClassExams")} />}
      <Row xs={1} md={2} lg={3} className="g-3 mt-1">
        {classExams.map((exam) => (
          <Col key={exam.examId}>
            <ExamCard exam={exam} />
          </Col>
        ))}
      </Row>
      <InfiniteSentinel hasMore={!!exams.hasNextPage} loading={exams.isFetchingNextPage} onReach={() => void exams.fetchNextPage()} />
    </>
  );
}

const EXAM_ID = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

/**
 * Trang đề mở bằng mã đề hoặc bằng địa chỉ theo tên (D-91). Mở bằng mã, hoặc sai hoa / thường, thì thanh địa chỉ tự đổi
 * sang địa chỉ theo tên mà không thêm bước vào lịch sử trình duyệt.
 */
function useStudentExam() {
  const { examId: address = "" } = useParams();
  const { search, hash, state } = useLocation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const query = useQuery({
    queryKey: ["student-exam", address],
    queryFn: () => (EXAM_ID.test(address) ? studentApi.exam(address) : studentApi.examBySlug(address)),
  });
  const { data, dataUpdatedAt, isFetching } = query;
  const slug = data?.slug;
  useEffect(() => {
    // Đang tải lại thì chờ số liệu mới: không chép số lượt cũ sang địa chỉ mới (vừa làm lại đề luyện từ video)
    if (!slug || slug === address || isFetching) return;
    const key = ["student-exam", slug];
    if ((queryClient.getQueryState(key)?.dataUpdatedAt ?? 0) < dataUpdatedAt) {
      queryClient.setQueryData(key, data, { updatedAt: dataUpdatedAt });
    }
    void navigate({ pathname: `/student/exams/${encodeURIComponent(slug)}`, search, hash }, { replace: true, state });
  }, [slug, address, isFetching, data, dataUpdatedAt, queryClient, navigate, search, hash, state]);
  return query;
}

export function StudentExamDetailPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [confirm, setConfirm] = useState(false);
  const [openedAt] = useState(() => Date.now());
  const query = useStudentExam();
  const start = useMutation({
    // Bắt đầu làm bài chỉ nhận mã đề, còn địa chỉ trang có thể là tên
    mutationFn: (examId: string) => studentApi.start(examId),
    onSuccess: (attempt) => {
      refreshExamLists(queryClient);
      navigate(`/student/attempts/${attempt.attemptId}`);
    },
  });

  if (query.error) {
    return <ErrorAlert error={query.error} />;
  }
  if (!query.data) {
    return <Loading />;
  }
  const exam: StudentExamDetail = query.data;
  const canStart = exam.availability === "AVAILABLE" || exam.availability === "IN_PROGRESS";
  const minutesUntilEnd = exam.endAt ? Math.floor((new Date(exam.endAt).getTime() - openedAt) / 60000) : null;
  const shortTime = exam.durationMinutes > 0 && minutesUntilEnd != null && minutesUntilEnd < exam.durationMinutes && exam.availability === "AVAILABLE";

  return (
    <>
      <Link to="/student/exams" className="small">← {t("student.exams")}</Link>
      <h1 className="h4 mt-2">{exam.name}</h1>
      <Row className="g-3">
        <Col md={8}>
          <Card>
            <Card.Body>
              {exam.description && <p>{exam.description}</p>}
              {exam.instructions && <MarkdownView content={exam.instructions} />}
              <ListGroup variant="flush" className="mt-2">
                <ListGroup.Item>
                  {exam.durationMinutes === 0
                    ? t(exam.kind === "PRACTICE" ? "student.durationUnlimitedPractice" : "student.durationUnlimited")
                    : t("student.duration", { minutes: exam.durationMinutes })}
                </ListGroup.Item>
                <ListGroup.Item>{t("student.questions", { count: exam.questionCount })} · {formatNumber(exam.maxScore)} điểm</ListGroup.Item>
                {exam.passPercentage != null && <ListGroup.Item>Điểm đạt: {formatNumber(exam.passPercentage)}%</ListGroup.Item>}
                <ListGroup.Item>
                  {exam.kind === "PRACTICE"
                    ? `Đề luyện: đã làm ${exam.usedAttempts} lần, làm lại không giới hạn`
                    : t("student.attempts", { used: exam.usedAttempts, max: exam.maxAttempts })}
                </ListGroup.Item>
                <ListGroup.Item>
                  {t("student.window")}: {exam.startAt || exam.endAt ? `${formatDateTime(exam.startAt)} – ${formatDateTime(exam.endAt)}` : t("student.noWindow")}
                </ListGroup.Item>
              </ListGroup>
              <p className="small text-secondary mt-3 mb-0">{t("player.tracking")}</p>
            </Card.Body>
          </Card>
        </Col>
        <Col md={4}>
          <Card>
            <Card.Body>
              <Badge bg={availabilityVariant[exam.availability]} text={availabilityText[exam.availability]} className="mb-3">
                {t(`enums.availability.${exam.availability}`)}
              </Badge>
              {shortTime && exam.endAt && (
                <Alert variant="warning" className="small">
                  {t("student.shortTime", { end: formatDateTime(exam.endAt), minutes: Math.max(0, minutesUntilEnd!) })}
                </Alert>
              )}
              {start.error && <Alert variant="danger">{describeError(start.error)}</Alert>}
              {canStart && (
                <Button
                  className="w-100"
                  size="lg"
                  disabled={start.isPending}
                  onClick={() => (exam.inProgressAttemptId ? navigate(`/student/attempts/${exam.inProgressAttemptId}`) : setConfirm(true))}
                >
                  {exam.inProgressAttemptId ? t("student.continue") : t("student.start")}
                </Button>
              )}
            </Card.Body>
          </Card>
        </Col>
      </Row>

      {exam.attempts.length > 0 && (
        <>
          <h2 className="h5 mt-4">{t("student.myAttempts")}</h2>
          <div className="table-card table-responsive table-stack">
            <Table size="sm" className="align-middle mb-0">
              <thead>
                <tr>
                  <th>#</th>
                  <th>{t("common.status")}</th>
                  <th>Bắt đầu</th>
                  <th>Nộp bài</th>
                  <th>{t("result.score")}</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {exam.attempts.map((a) => (
                  <tr key={a.attemptId}>
                    <td data-label={t("studentPortal.attempt")} className="fw-semibold">{a.attemptNumber}</td>
                    <td data-label={t("common.status")}>{t(`enums.attemptStatus.${a.status}`)}</td>
                    <td data-label={t("studentPortal.startedAt")}>{formatDateTime(a.startedAt)}</td>
                    <td data-label={t("studentPortal.submittedAt")}>{formatDateTime(a.submittedAt)}</td>
                    <td data-label={t("result.score")}>{a.scoreVisible ? formatScore(a.totalScore, a.maxScore) : a.pendingManualGrading ? <Badge bg="warning" text="dark">{t("result.grading")}</Badge> : "—"}</td>
                    <td>
                      {a.status === "SUBMITTED" || a.status === "AUTO_SUBMITTED" ? (
                        <Link to={`/student/results/${a.attemptId}`}>{t("student.viewResult")}</Link>
                      ) : null}
                    </td>
                  </tr>
                ))}
              </tbody>
            </Table>
          </div>
        </>
      )}

      <ConfirmDialog
        show={confirm}
        title={t("student.start")}
        body={t("student.startConfirm")}
        busy={start.isPending}
        onCancel={() => setConfirm(false)}
        onConfirm={() => start.mutate(exam.examId)}
      />
    </>
  );
}

export function ResultPage() {
  const { t } = useTranslation();
  const { attemptId = "" } = useParams();
  const query = useQuery({ queryKey: ["result", attemptId], queryFn: () => studentApi.result(attemptId) });
  // Báo câu hỏi lỗi chỉ sau khi đã nộp bài (D-46); undefined = hộp thoại đóng, null = học sinh tự chọn câu
  const canReport = query.data?.status === "SUBMITTED" || query.data?.status === "AUTO_SUBMITTED";
  const myReports = useMyQuestionReports(attemptId, canReport);
  const reports = myReports.data ?? [];
  const [reportOrder, setReportOrder] = useState<number | null | undefined>(undefined);

  if (query.error) {
    return <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />;
  }
  if (!query.data) {
    return <Loading />;
  }
  const r = query.data;

  return (
    <>
      <Link to={`/student/exams/${r.examId}`} className="small text-secondary text-decoration-none">
        <i className="bi bi-arrow-left me-1" aria-hidden="true" />
        {r.examName}
      </Link>

      <Card className="result-summary mt-2 mb-3">
        <Card.Body>
          <div className="result-summary-head">
            <div className="min-w-0">
              <div className="result-summary-exam text-truncate">{r.examName}</div>
              <h1 className="result-summary-title">{t("result.title")}</h1>
              <div className="result-summary-meta">
                <span>
                  {t(`enums.attemptStatus.${r.status}`)}
                  {r.submitReason && r.submitReason !== "STUDENT" && ` (${t(`enums.submitReason.${r.submitReason}`)})`}
                </span>
                <span>
                  {t("result.submittedAt")} {formatDateTime(r.submittedAt)}
                </span>
              </div>
            </div>
            {r.scoreVisible && (
              <div className="result-summary-score">
                <div className="result-score-value">
                  {formatScore(r.totalScore, r.maxScore)}
                  <small> {t("result.points")}</small>
                </div>
                {r.passed != null && (
                  <span className={`result-verdict ${r.passed ? "is-pass" : "is-fail"}`}>{r.passed ? t("result.passed") : t("result.failed")}</span>
                )}
              </div>
            )}
          </div>

          {r.scoreVisible ? (
            <>
              <div
                className="result-progress"
                role="img"
                aria-label={`${t("result.percentage")} ${formatNumber(r.percentage)}%`}
              >
                <span style={{ width: `${Math.min(100, Math.max(0, r.percentage ?? 0))}%` }} />
              </div>
              <dl className="result-figures">
                <div>
                  <dt>{t("result.percentage")}</dt>
                  <dd>{formatNumber(r.percentage)}%</dd>
                </div>
                <div>
                  <dt>{t("result.correct")}</dt>
                  <dd>
                    {r.correctCount}/{r.totalQuestion}
                  </dd>
                </div>
                <div>
                  <dt>{t("result.wrong")}</dt>
                  <dd>{r.correctCount == null ? "—" : Math.max(0, r.totalQuestion - r.correctCount)}</dd>
                </div>
                <div>
                  <dt>{t("result.duration")}</dt>
                  <dd>{formatDuration(r.durationSeconds)}</dd>
                </div>
              </dl>
            </>
          ) : (
            <Alert variant="light" className="border mt-3 mb-0">
              {r.pendingManualGrading
                ? t("result.pendingManual")
                : r.reviewAvailableAt ? t("result.hiddenUntil", { time: formatDateTime(r.reviewAvailableAt) }) : t("result.hidden")}
            </Alert>
          )}
          {r.scoreVisible && !r.reviewAvailable && r.reviewAvailableAt && (
            <p className="small text-secondary mt-3 mb-0">{t("result.reviewUntil", { time: formatDateTime(r.reviewAvailableAt) })}</p>
          )}
          {r.scoreVisible && !r.reviewAvailable && !r.reviewAvailableAt && (
            <Alert variant="light" className="border mt-3 mb-0 small">
              <strong>Kết quả bài thi đã được ghi nhận.</strong> Chi tiết câu hỏi và đáp án sẽ hiển thị sau khi giáo viên / quản trị viên mở quyền xem lại.
            </Alert>
          )}
        </Card.Body>
      </Card>

      {canReport && <SubmittedCard result={r} />}

      {r.reviewAvailable && r.questions && (
        <AttemptFeedbackCard
          questions={r.questions.map((q) => ({
            order: q.order,
            // Tự luận không tính điểm (D-70): không xếp vào câu đúng / sai
            isCorrect: q.type === "ESSAY" ? null : q.isCorrect,
            isVoided: q.isVoided,
            answered: q.selectedOptions.length > 0 || !!q.answerText?.trim() || !!q.images?.length,
            timeSpentSeconds: q.timeSpentSeconds,
            slowThresholdSeconds: q.slowThresholdSeconds,
          }))}
        />
      )}

      {canReport && <QuestionReportCard reports={reports} onReport={setReportOrder} />}

      {r.reviewAvailable && r.questions && (
        <MediaUrls value={r.media}>
          <div className="review-section-head">
            <h2 className="h6 mb-0">{t("result.reviewDetail")}</h2>
            <span className="small text-secondary">{t("result.questionCount", { count: r.questions.length })}</span>
          </div>

          {/* Đi nhanh tới từng câu: viền xanh đúng, đỏ sai, gạch ngang câu bị hủy */}
          <nav className="review-jump mb-3" aria-label={t("result.jumpTo")}>
            {r.questions.map((q) => (
              <a key={q.id} href={`#review-q-${q.order}`} className={`review-jump-item ${reviewStatus(q)}`} aria-label={`${t("result.jumpTo")} ${q.order}`}>
                {q.order}
              </a>
            ))}
          </nav>

          {r.questions.map((q) => (
            <ReviewQuestionView
              key={q.id}
              q={q}
              footer={!q.isCorrect && !q.isVoided && q.type !== "ESSAY" ? <PracticeSimilarButton attemptId={attemptId} questionId={q.id} /> : undefined}
              actions={
                canReport ? (
                  <ReportQuestionButton order={q.order} report={reports.find((x) => x.questionOrder === q.order)} onReport={setReportOrder} />
                ) : undefined
              }
            />
          ))}
        </MediaUrls>
      )}

      {canReport && (
        <QuestionReportDialog
          attemptId={attemptId}
          show={reportOrder !== undefined}
          order={reportOrder ?? null}
          totalQuestion={r.totalQuestion}
          reports={reports}
          onHide={() => setReportOrder(undefined)}
        />
      )}
    </>
  );
}

/** Tạo đề luyện 5 câu cùng dạng với câu làm sai rồi vào làm ngay (D-64). */
function PracticeSimilarButton({ attemptId, questionId }: { attemptId: string; questionId: string }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const practice = useMutation({
    mutationFn: async () => {
      const exam = await studentApi.createPractice(attemptId, questionId);
      return studentApi.start(exam.examId);
    },
    onSuccess: (attempt) => navigate(`/student/attempts/${attempt.attemptId}`),
  });

  return (
    <div className="mt-3">
      <Button size="sm" variant="outline-primary" disabled={practice.isPending} onClick={() => practice.mutate()}>
        <i className="bi bi-bullseye me-1" aria-hidden="true" />
        {t(practice.isPending ? "result.practiceCreating" : "result.practiceSimilar")}
      </Button>
      {practice.error && <div className="small text-danger mt-1">{describeError(practice.error)}</div>}
    </div>
  );
}

/** Tạo một đề luyện gồm 5 câu tương tự cho mỗi câu sai của lượt thi rồi vào làm ngay (D-68). */
export function PracticeAttemptButton({ attemptId, className = "sp-btn-act btn-outline-primary", icon = "bi-gear" }: { attemptId: string; className?: string; icon?: string }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const practice = useMutation({
    mutationFn: async () => {
      const exam = await studentApi.createAttemptPractice(attemptId);
      return studentApi.start(exam.examId);
    },
    onSuccess: (attempt) => navigate(`/student/attempts/${attempt.attemptId}`),
  });

  return (
    <div>
      <Button variant="light" className={className} disabled={practice.isPending} onClick={() => practice.mutate()}>
        <i className={`bi ${icon} me-1`} aria-hidden="true" />
        {t(practice.isPending ? "result.practiceCreating" : "student.practiceWrong")}
      </Button>
      {practice.error && <div className="small text-danger mt-1">{describeError(practice.error)}</div>}
    </div>
  );
}

/** Lịch sử thi theo file thiết kế (D-75): hai khung "Đề chấm điểm" và "Đề luyện", mỗi khung có số đề và sắp xếp theo Điểm / Đánh giá. */
export function HistoryPage() {
  const { t } = useTranslation();
  return (
    <>
      <h1 className="visually-hidden">{t("nav.history")}</h1>
      <HistoryCard kind="GRADED" title="Đề chấm điểm" icon="bi-file-earmark-text text-primary" unit="đề thi" />
      <HistoryCard kind="PRACTICE" title="Đề luyện" icon="bi-pencil-square text-warning" unit="đề luyện" />
    </>
  );
}

function HistoryCard({ kind, title, icon, unit }: { kind: ExamKind; title: string; icon: string; unit: string }) {
  const { t } = useTranslation();
  const [sort, setSort] = useState<HistorySort | null>(null);
  const query = useInfiniteQuery({
    queryKey: ["history", "scroll", kind],
    initialPageParam: 1,
    queryFn: ({ pageParam }) => studentApi.history({ page: pageParam, pageSize: 20, kind }),
    getNextPageParam: (last) => (last.page < last.totalPages ? last.page + 1 : undefined),
  });
  const loaded = query.data?.pages.flatMap((p) => p.items) ?? [];
  const items = sort ? sortHistory(loaded, sort.key, sort.desc) : loaded;
  const total = query.data?.pages[0]?.totalCount;
  // Bấm lần đầu: giảm dần; bấm lại: tăng dần; lần thứ ba: về thứ tự mới nhất trước
  const toggle = (key: HistorySort["key"]) =>
    setSort((cur) => (cur?.key !== key ? { key, desc: true } : cur.desc ? { key, desc: false } : null));
  const arrow = (key: HistorySort["key"]) => (sort?.key !== key ? "↕" : sort.desc ? "↓" : "↑");
  const sortHeader = (key: HistorySort["key"], label: ReactNode) => (
    <th className="text-center" aria-sort={sort?.key !== key ? "none" : sort.desc ? "descending" : "ascending"}>
      <button type="button" className="sp-sort" onClick={() => toggle(key)}>
        {label} <span aria-hidden="true">{arrow(key)}</span>
      </button>
    </th>
  );

  return (
    <Card className="sp-hist">
      <div className="sp-panel-h">
        <i className={`bi ${icon}`} aria-hidden="true" />
        <h2>{title}</h2>
        {total != null && <SpBadge tone="gray">{total} {unit}</SpBadge>}
      </div>
      {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
      {query.isLoading && <Loading />}
      {query.data && items.length === 0 && <Empty />}
      {items.length > 0 && (
        // Mỗi khung cuộn riêng, tiêu đề cột dính trên; tabIndex để cuộn được bằng bàn phím
        <div className="table-card table-stack sp-scroll" tabIndex={0} role="region" aria-label={title}>
          <Table hover className="align-middle mb-0 sp-table">
            <thead>
              <tr>
                <th>{t("studentPortal.exam")}</th>
                <th className="text-center">{t("studentPortal.attempt")}</th>
                <th className="text-center">{t("studentPortal.startedAt")}</th>
                <th className="text-center">{t("studentPortal.submittedAt")}</th>
                {sortHeader("score", t("result.score"))}
                {sortHeader("evaluation", t("studentPortal.evaluation"))}
                <th className="text-center">{t("studentPortal.actions")}</th>
              </tr>
            </thead>
            <tbody>
              {items.map((h) => (
                <tr key={h.attemptId}>
                  <td data-label={t("studentPortal.exam")} className="sp-cell-title">{h.examName}</td>
                  <td data-label={t("studentPortal.attempt")} className="text-center">{h.attemptNumber}</td>
                  <td data-label={t("studentPortal.startedAt")} className="text-center">{formatDateTime(h.startedAt)}</td>
                  <td data-label={t("studentPortal.submittedAt")} className="text-center">{h.status === "CANCELLED" ? t("enums.attemptStatus.CANCELLED") : formatDateTime(h.submittedAt)}</td>
                  <td data-label={t("result.score")} className="text-center">
                    {h.scoreVisible ? formatScore(h.totalScore, h.maxScore) : h.pendingManualGrading ? <SpBadge tone="orange">{t("result.grading")}</SpBadge> : "—"}
                  </td>
                  <td data-label={t("studentPortal.evaluation")} className="text-center">
                    <HistoryEvaluation status={h.status} score={score10(h)} />
                  </td>
                  <td className="text-center">
                    <div className="sp-act">
                      {h.status === "IN_PROGRESS" ? (
                        <Link to={`/student/attempts/${h.attemptId}`} className="btn sp-btn-act sp-btn-orange">{t("student.continue")}</Link>
                      ) : h.status !== "CANCELLED" ? (
                        <Link to={`/student/results/${h.attemptId}`} className="sp-act-link">{t("student.viewResult")}</Link>
                      ) : null}
                      {(h.status === "SUBMITTED" || h.status === "AUTO_SUBMITTED") && h.scoreVisible && (h.percentage ?? 100) < 100 && (
                        <PracticeAttemptButton attemptId={h.attemptId} />
                      )}
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </Table>
        </div>
      )}
      {query.hasNextPage && (
        <div className="text-center mt-3">
          <Button size="sm" variant="outline-secondary" disabled={query.isFetchingNextPage} onClick={() => void query.fetchNextPage()}>
            {query.isFetchingNextPage ? t("common.loading") : t("studentPortal.loadMore", { loaded: loaded.length, total: total ?? "…" })}
          </Button>
        </div>
      )}
    </Card>
  );
}

/** Cột Đánh giá của lịch sử thi (D-75): Đang làm, hoặc nhãn theo điểm thang 10 khi được xem điểm. */
function HistoryEvaluation({ status, score }: { status: string; score: number | null }) {
  const { t } = useTranslation();
  if (status === "IN_PROGRESS") return <SpBadge tone="orange" dot>{t("assignedExams.doing")}</SpBadge>;
  if (score == null) return <>—</>;
  const ev = evaluateScore(score);
  return <SpBadge tone={ev.tone} dot>{ev.label}</SpBadge>;
}

/** Nhãn loại đề cho học viên (D-33). */
function ExamKindBadge({ kind }: { kind?: string }) {
  return kind === "PRACTICE" ? (
    <Badge bg="info" text="dark" className="ms-1">
      Đề luyện
    </Badge>
  ) : (
    <Badge bg="primary" className="ms-1">
      Tính điểm
    </Badge>
  );
}
