import { useState, type CSSProperties } from "react";
import { Alert, Badge, Button, Card, Col, ListGroup, Nav, ProgressBar, Row, Table } from "react-bootstrap";
import { Link, useNavigate, useParams, useSearchParams } from "react-router";
import { useTranslation } from "react-i18next";
import { keepPreviousData, useInfiniteQuery, useMutation, useQuery } from "@tanstack/react-query";
import { studentApi } from "../../services/api";
import { ConfirmDialog, Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { describeError } from "../../utils/errors";
import { availabilityVariant } from "../../constants/ui";
import { MarkdownView } from "../../components/common/MarkdownView";
import { TheoryBasisBox } from "../../components/common/TheoryBasisBox";
import { MediaUrls } from "../../components/common/MediaUrls";
import { Pager, SearchBox } from "../../components/common/DataTable";
import { InfiniteSentinel } from "../../components/common/InfiniteScroll";
import { formatAnswerNumber, formatDateRange, formatDateTime, formatDuration, formatNumber, formatScore, optionLabel } from "../../utils/format";
import { useAuth } from "../auth/useAuth";
import {
  QuestionReportCard,
  QuestionReportDialog,
  ReportQuestionButton,
  useMyQuestionReports,
} from "../questionReports/StudentQuestionReports";
import type { ExamAvailability, ExamKind, StudentExamDetail, StudentExamItem, StudentPracticeSection } from "../../types/api";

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

/** Phòng luyện (D-49, D-52): mục gốc là tiêu đề; mục con hiện thành các nút tag để chọn ngay bên dưới. */
export function StudentExamsPage() {
  const { t } = useTranslation();
  const [keyword, setKeyword] = useState("");
  const sections = useQuery({ queryKey: ["student-practice-room"], queryFn: () => studentApi.practiceRoom() });
  // Dòng chào đếm trên mọi đề trong Phòng luyện, không phụ thuộc mục / ô tìm kiếm
  const overview = useQuery({
    queryKey: ["student-exams", "overview"],
    queryFn: () => studentApi.exams({ page: 1, pageSize: 100, inPracticeRoom: true }),
  });
  const { user } = useAuth();
  const ready = (overview.data?.items ?? []).filter((e) => e.availability === "AVAILABLE" || e.availability === "IN_PROGRESS").length;
  const list = sections.data ?? [];
  const roots = list.filter((s) => s.parentId === null);

  return (
    <>
      <section className="page-hero mb-4">
        <div className="position-relative" style={{ zIndex: 1 }}>
          <div className="opacity-75 small">{t("student.greeting")}</div>
          <h1 className="h3 fw-bold mb-1">{user?.fullName}</h1>
          <p className="mb-0 opacity-75">{overview.data ? t("student.readyCount", { count: ready }) : t("student.exams")}</p>
        </div>
      </section>
      {sections.error && <ErrorAlert error={sections.error} onRetry={() => void sections.refetch()} />}
      {sections.isLoading && <Loading />}
      {sections.data && list.length === 0 && <Empty text={t("student.noSections")} />}
      {list.length > 0 && (
        <div className="d-flex justify-content-end mb-3">
          <div style={{ maxWidth: 360, width: "100%" }}>
            <SearchBox value={keyword} onSearch={setKeyword} placeholder={t("student.searchExams")} />
          </div>
        </div>
      )}
      {roots.map((section) => (
        <PracticeSectionGroup key={section.id} section={section} subsections={list.filter((s) => s.parentId === section.id)} keyword={keyword} />
      ))}
    </>
  );
}

/**
 * Một mục gốc: tiêu đề + mô tả; nếu có mục con thì hiện các nút tag bên dưới, chọn tag nào hiện đề của mục con đó.
 * "Chung" là đề đặt thẳng vào mục gốc (chỉ hiện khi có đề).
 */
function PracticeSectionGroup({
  section,
  subsections,
  keyword,
}: {
  section: StudentPracticeSection;
  subsections: StudentPracticeSection[];
  keyword: string;
}) {
  const { t } = useTranslation();
  // Mục con không có đề nào dành cho học viên thì không cần hiện nút
  const tags = subsections.filter((c) => c.examCount > 0);
  const hasOwn = section.examCount > 0;
  const [picked, setPicked] = useState<string | null>(null);

  if (tags.length === 0) {
    return <PracticeSectionExams section={section} keyword={keyword} />;
  }

  const options = [
    ...(hasOwn ? [{ id: section.id, name: t("student.sectionGeneral"), examCount: section.examCount }] : []),
    ...tags.map((c) => ({ id: c.id, name: c.name, examCount: c.examCount })),
  ];
  const activeId = options.some((o) => o.id === picked) ? picked! : options[0]!.id;

  return (
    <section className="mb-4" aria-label={section.name}>
      <h2 className={`h5 ${section.description ? "mb-1" : "mb-2"}`}>
        <i className="bi bi-journal-text text-primary me-2" aria-hidden="true" />
        {section.name}
      </h2>
      {section.description && <p className="small text-secondary mb-2">{section.description}</p>}
      <div className="d-flex flex-wrap gap-3 my-3" role="tablist" aria-label={section.name}>
        {options.map((o) => (
          <Button
            key={o.id}
            role="tab"
            aria-selected={o.id === activeId}
            className="section-tab"
            variant={o.id === activeId ? "primary" : "outline-primary"}
            onClick={() => setPicked(o.id)}
          >
            <i className={`bi ${o.id === activeId ? "bi-folder2-open" : "bi-folder2"}`} aria-hidden="true" />
            {o.name}
            <span className="section-tab-count">{o.examCount}</span>
          </Button>
        ))}
      </div>
      <PracticeSectionExams key={activeId} section={activeId === section.id ? section : tags.find((c) => c.id === activeId)!} keyword={keyword} bare />
    </section>
  );
}

/** Số đề xem trước của mỗi mục ở trang Phòng luyện (một hàng 3 cột). */
const PRACTICE_PREVIEW_SIZE = 3;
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

/** Vài đề đầu của một mục, theo thứ tự quản trị sắp; còn nữa thì có nút "Xem thêm". bare: không vẽ tiêu đề (đã có ở mục cha). */
function PracticeSectionExams({ section, keyword, bare = false }: { section: StudentPracticeSection; keyword: string; bare?: boolean }) {
  const { t } = useTranslation();
  const query = useSectionExams(section.id, keyword, 1, PRACTICE_PREVIEW_SIZE);
  const items = query.data?.items ?? [];

  return (
    <section className={bare ? undefined : "mb-4"} aria-label={section.name}>
      {!bare && (
        <>
          <h2 className={`h5 ${section.description ? "mb-1" : "mb-3"}`}>
            <i className="bi bi-journal-text text-primary me-2" aria-hidden="true" />
            {section.name}
          </h2>
          {section.description && <p className="small text-secondary mb-3">{section.description}</p>}
        </>
      )}
      {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
      {query.isLoading && <Loading />}
      {/* Nhiều mục xếp chồng nhau: mục trống chỉ ghi một dòng cho gọn */}
      {query.data && items.length === 0 && (
        <p className="text-secondary small">{t(keyword ? "student.noSearchResult" : "student.noExamsInSection")}</p>
      )}
      <ExamGrid items={items} busy={query.isFetching} />
      {query.data && query.data.totalCount > PRACTICE_PREVIEW_SIZE && (
        <div className="text-center mt-3">
          <Link
            to={{ pathname: `/student/exams/sections/${section.id}`, search: keyword ? `?q=${encodeURIComponent(keyword)}` : "" }}
            className="btn btn-sm btn-outline-primary rounded-pill px-4"
            aria-label={t("student.seeMoreOf", { name: section.name })}
          >
            {t("student.seeMore")}
            <i className="bi bi-arrow-right ms-1" aria-hidden="true" />
          </Link>
        </div>
      )}
    </section>
  );
}

/** Trang riêng của một mục Phòng luyện: chỉ đề của mục đó, 9 đề mỗi trang. Trang và từ khóa nằm trên URL. */
export function StudentPracticeSectionPage() {
  const { t } = useTranslation();
  const { sectionId = "" } = useParams();
  const [params, setParams] = useSearchParams();
  const keyword = params.get("q") ?? "";
  const page = Math.max(1, Math.trunc(Number(params.get("page"))) || 1);
  const sections = useQuery({ queryKey: ["student-practice-room"], queryFn: () => studentApi.practiceRoom() });
  const section = sections.data?.find((s) => s.id === sectionId);
  const parent = sections.data?.find((s) => s.id === section?.parentId);
  const query = useSectionExams(sectionId, keyword, page, PRACTICE_PAGE_SIZE);
  const items = query.data?.items ?? [];

  const go = (nextKeyword: string, nextPage: number) =>
    setParams({ ...(nextKeyword ? { q: nextKeyword } : {}), ...(nextPage > 1 ? { page: String(nextPage) } : {}) });

  return (
    <>
      <Link to="/student/exams" className="small d-inline-block mb-2">
        ← {t("student.backToPracticeRoom")}
      </Link>
      {sections.error && <ErrorAlert error={sections.error} onRetry={() => void sections.refetch()} />}
      {sections.isLoading && <Loading />}
      {sections.data && !section && <Empty text={t("student.sectionNotFound")} />}
      {section && (
        <>
          <section className="page-hero mb-4">
            <div className="position-relative" style={{ zIndex: 1 }}>
              <div className="opacity-75 small">{parent?.name ?? t("nav.practiceRoom")}</div>
              <h1 className="h3 fw-bold mb-1">{section.name}</h1>
              {section.description && <p className="mb-0 opacity-75">{section.description}</p>}
            </div>
          </section>
          <div className="d-flex justify-content-end mb-3">
            <div style={{ maxWidth: 360, width: "100%" }}>
              <SearchBox value={keyword} onSearch={(next) => go(next, 1)} placeholder={t("student.searchExams")} />
            </div>
          </div>
          {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
          {query.isLoading && <Loading />}
          {query.data && items.length === 0 && <Empty text={t(keyword ? "student.noSearchResult" : "student.noExamsInSection")} />}
          <ExamGrid items={items} busy={query.isFetching} />
          {query.data && query.data.totalPages > 1 && (
            <div className="mt-3">
              <Pager
                data={query.data}
                onPage={(next) => go(keyword, next)}
                label={t("practiceRoom.examCount", { count: query.data.totalCount })}
              />
            </div>
          )}
        </>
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
            <Badge bg={availabilityVariant[exam.availability]}>{t(`enums.availability.${exam.availability}`)}</Badge>
            <ExamKindBadge kind={exam.kind} />
          </div>
        </div>
        <ul className="list-unstyled small text-secondary mb-3 d-grid gap-1">
          <li>
            <i className="bi bi-stopwatch me-2" aria-hidden="true" />
            {exam.durationMinutes === 0
              ? "Không giới hạn thời gian (Đề luyện tập)"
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

export function StudentExamDetailPage() {
  const { t } = useTranslation();
  const { examId = "" } = useParams();
  const navigate = useNavigate();
  const [confirm, setConfirm] = useState(false);
  const [openedAt] = useState(() => Date.now());
  const query = useQuery({ queryKey: ["student-exam", examId], queryFn: () => studentApi.exam(examId) });
  const start = useMutation({
    mutationFn: () => studentApi.start(examId),
    onSuccess: (attempt) => navigate(`/student/attempts/${attempt.attemptId}`),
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
                    ? "Thời lượng: Không giới hạn (Đề luyện tập tự do)"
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
              <Badge bg={availabilityVariant[exam.availability]} className="mb-3">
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
                    <td data-label="Lượt" className="fw-semibold">{a.attemptNumber}</td>
                    <td data-label={t("common.status")}>{t(`enums.attemptStatus.${a.status}`)}</td>
                    <td data-label="Bắt đầu">{formatDateTime(a.startedAt)}</td>
                    <td data-label="Nộp bài">{formatDateTime(a.submittedAt)}</td>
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
        onConfirm={() => start.mutate()}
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
      <Link to={`/student/exams/${r.examId}`} className="small">← {r.examName}</Link>
      {/* Phần đầu: màu theo kết quả (xanh: đạt, hồng: chưa đạt, xanh dương: đề không xét đạt / chưa công bố điểm) */}
      <section className={`result-hero mt-2 mb-3 accent-${!r.scoreVisible || r.passed == null ? "blue" : r.passed ? "green" : "pink"}`}>
        {r.scoreVisible && (
          <div
            className="score-ring"
            style={{ "--value": Math.min(100, Math.max(0, r.percentage ?? 0)) } as CSSProperties}
            role="img"
            aria-label={`${t("result.percentage")} ${formatNumber(r.percentage)}%`}
          >
            <span>{formatNumber(r.percentage)}%</span>
          </div>
        )}
        <div className="min-w-0 flex-grow-1">
          <div className="result-hero-exam text-truncate">{r.examName}</div>
          <h1 className="result-hero-title">{t("result.title")}</h1>
          <p className="result-hero-message">
            {!r.scoreVisible || r.passed == null ? t("result.done") : r.passed ? t("result.congrats") : t("result.encourage")}
          </p>
          <div className="result-hero-meta">
            <span>
              <i className="bi bi-check2-square me-1" aria-hidden="true" />
              {t(`enums.attemptStatus.${r.status}`)}
              {r.submitReason && r.submitReason !== "STUDENT" && ` (${t(`enums.submitReason.${r.submitReason}`)})`}
            </span>
            <span>
              <i className="bi bi-clock-history me-1" aria-hidden="true" />
              {t("result.submittedAt")} {formatDateTime(r.submittedAt)}
            </span>
            <span>
              <i className="bi bi-hourglass-split me-1" aria-hidden="true" />
              {t("result.duration")}: {formatDuration(r.durationSeconds)}
            </span>
          </div>
        </div>
        {r.scoreVisible && r.passed != null && (
          <div className="result-medal d-none d-md-flex" aria-hidden="true">
            <i className={`bi ${r.passed ? "bi-trophy-fill" : "bi-emoji-smile"}`} />
          </div>
        )}
      </section>
      <Card className="mb-3">
        <Card.Body>
          {r.scoreVisible ? (
            <Row xs={2} md={r.passed != null ? 4 : 3} className="g-3">
              <Col>
                <div className="result-stat accent-indigo">
                  <span className="stat-icon" aria-hidden="true"><i className="bi bi-star-fill" /></span>
                  <div>
                    <div className="stat-value">{formatScore(r.totalScore, r.maxScore)}</div>
                    <div className="small text-secondary">{t("result.score")}</div>
                  </div>
                </div>
              </Col>
              <Col>
                <div className="result-stat accent-green">
                  <span className="stat-icon" aria-hidden="true"><i className="bi bi-check-circle-fill" /></span>
                  <div>
                    <div className="stat-value">
                      {r.correctCount}/{r.totalQuestion}
                    </div>
                    <div className="small text-secondary">{t("result.correct")}</div>
                  </div>
                </div>
              </Col>
              <Col>
                <div className="result-stat accent-pink">
                  <span className="stat-icon" aria-hidden="true"><i className="bi bi-x-circle-fill" /></span>
                  <div>
                    <div className="stat-value">{r.correctCount == null ? "—" : Math.max(0, r.totalQuestion - r.correctCount)}</div>
                    <div className="small text-secondary">{t("result.wrong")}</div>
                  </div>
                </div>
              </Col>
              {r.passed != null && (
                <Col>
                  <div className={`result-stat accent-${r.passed ? "teal" : "orange"}`}>
                    <span className="stat-icon" aria-hidden="true">
                      <i className={`bi ${r.passed ? "bi-trophy-fill" : "bi-arrow-repeat"}`} />
                    </span>
                    <div>
                      <div className="stat-value">{r.passed ? t("result.passed") : t("result.failed")}</div>
                      <div className="small text-secondary">{t("result.percentage")} {formatNumber(r.percentage)}%</div>
                    </div>
                  </div>
                </Col>
              )}
            </Row>
          ) : (
            <Alert variant="info" className="mb-0">
              {r.pendingManualGrading
                ? t("result.pendingManual")
                : r.reviewAvailableAt ? t("result.hiddenUntil", { time: formatDateTime(r.reviewAvailableAt) }) : t("result.hidden")}
            </Alert>
          )}
          {r.scoreVisible && !r.reviewAvailable && r.reviewAvailableAt && (
            <p className="small text-secondary mt-3 mb-0">{t("result.reviewUntil", { time: formatDateTime(r.reviewAvailableAt) })}</p>
          )}
          {r.scoreVisible && !r.reviewAvailable && !r.reviewAvailableAt && (
            <Alert variant="warning" className="mt-3 mb-0 d-flex align-items-center gap-2">
              <i className="bi bi-shield-lock-fill fs-5 text-warning-emphasis" />
              <div>
                <strong>Kết quả bài thi đã được ghi nhận.</strong> Chi tiết câu hỏi và đáp án sẽ hiển thị sau khi giáo viên / quản trị viên mở quyền xem lại.
              </div>
            </Alert>
          )}
        </Card.Body>
      </Card>

      {canReport && <QuestionReportCard reports={reports} onReport={setReportOrder} />}

      {r.reviewAvailable && r.questions && (
        <MediaUrls value={r.media}>
          <div className="d-flex align-items-center justify-content-between mb-3 mt-4">
            <h2 className="h5 mb-0 section-title">
              <span className="section-title-icon accent-indigo" aria-hidden="true">
                <i className="bi bi-card-checklist" />
              </span>
              <span>{t("result.review")} - Chi tiết câu hỏi và đáp án</span>
            </h2>
            <Badge bg="secondary" className="px-2 py-1">
              {r.questions.length} câu hỏi
            </Badge>
          </div>

          {/* Đi nhanh tới từng câu: xanh đúng, hồng sai, xám câu bị hủy */}
          <nav className="review-jump mb-3" aria-label={t("result.jumpTo")}>
            {r.questions.map((q) => (
              <a
                key={q.id}
                href={`#review-q-${q.order}`}
                className={`review-jump-item ${q.isVoided ? "is-voided" : q.isCorrect ? "is-correct" : "is-wrong"}`}
                aria-label={`${t("result.jumpTo")} ${q.order}`}
              >
                {q.order}
              </a>
            ))}
          </nav>

          {r.questions.map((q) => (
            <Card
              key={q.id}
              id={`review-q-${q.order}`}
              className={`mb-3 review-card ${q.isVoided ? "is-voided" : q.isCorrect ? "is-correct" : "is-wrong"}`}
            >
              <Card.Body>
                <div className="d-flex justify-content-between align-items-center mb-2 pb-2 border-bottom">
                  <div className="d-flex align-items-center gap-2">
                    <span className="review-number">{q.order}</span>
                    <strong className="fs-6">Câu {q.order}</strong>
                    {q.isVoided ? (
                      <Badge bg="secondary">{t("result.voided")}</Badge>
                    ) : q.isCorrect ? (
                      <Badge bg="success" className="px-2 py-1 d-inline-flex align-items-center gap-1">
                        <i className="bi bi-check-circle-fill" /> Đúng (+{formatNumber(q.score)}/{formatNumber(q.maxScore)} đ)
                      </Badge>
                    ) : (
                      <Badge bg="danger" className="px-2 py-1 d-inline-flex align-items-center gap-1">
                        <i className="bi bi-x-circle-fill" /> Sai ({formatNumber(q.score)}/{formatNumber(q.maxScore)} đ)
                      </Badge>
                    )}
                  </div>
                  <div className="d-flex align-items-center gap-2">
                    {canReport && (
                      <ReportQuestionButton
                        order={q.order}
                        report={reports.find((x) => x.questionOrder === q.order)}
                        onReport={setReportOrder}
                      />
                    )}
                    <div className={`fs-4 ${q.isCorrect ? "text-success" : "text-danger"}`} title={q.isCorrect ? "Đúng" : "Sai"}>
                      <i className={`bi ${q.isCorrect ? "bi-check-circle-fill" : "bi-x-circle-fill"}`} />
                    </div>
                  </div>
                </div>

                {q.isVoided && <Alert variant="secondary" className="py-1 small my-2">{t("result.voided")}</Alert>}

                <div className="mb-3 fs-6">
                  <MarkdownView content={q.content} format={q.contentFormat} />
                </div>

                {q.type === "TRUE_FALSE" ? (
                  q.options.length === 1 ? (
                    <SingleTrueFalseReview question={q} />
                  ) : (
                    <TrueFalseReviewTable question={q} />
                  )
                ) : q.type === "FILL_IN" ? (
                  <div className="d-flex flex-column gap-3 mb-2 p-3 border rounded bg-light">
                    {/* Dãy ô vuông bài làm của học sinh */}
                    <div>
                      <div className="d-flex justify-content-between align-items-center mb-1">
                        <span className="small fw-bold text-secondary">
                          {t("result.yourAnswer")} (các ô vuông điền):
                        </span>
                        <Badge bg={q.isCorrect ? "success" : "danger"} className="py-1 px-2 d-inline-flex align-items-center gap-1">
                          <i className={`bi ${q.isCorrect ? "bi-check-circle-fill" : "bi-x-circle-fill"}`} />
                          <span>{q.isCorrect ? "Bạn trả lời đúng" : "Bạn trả lời sai"}</span>
                        </Badge>
                      </div>
                      <div className="d-flex align-items-center gap-3">
                        <SquareGridDisplay value={q.answerText || ""} isCorrect={q.isCorrect} variant="student" />
                        {q.answerText && (
                          <span className="text-muted small">({q.answerText})</span>
                        )}
                      </div>
                    </div>

                    {/* Dãy ô vuông đáp án đúng nếu trả lời sai */}
                    {!q.isCorrect && (
                      <div className="pt-2 border-top">
                        <div className="small fw-bold text-success mb-1">
                          {t("result.correctAnswer")} (chuẩn các ô vuông):
                        </div>
                        {(() => {
                          const correctStr =
                            q.answerDataType === "NUMBER"
                              ? formatAnswerNumber(q.correctAnswerNumber)
                              : q.acceptedAnswers[0] || "";
                          return (
                            <div className="d-flex align-items-center gap-3">
                              <SquareGridDisplay value={correctStr} variant="correct" />
                              <span className="text-success fw-bold small">({correctStr})</span>
                            </div>
                          );
                        })()}
                      </div>
                    )}
                  </div>
                ) : (
                  <div className="d-flex flex-column gap-2 mb-2">
                    {q.options.map((o, index) => {
                      const selected = q.selectedOptions.includes(o.code);
                      const correct = q.correctOptions.includes(o.code);

                      let containerClass = "border border-light-subtle bg-body-tertiary text-body-secondary";
                      let iconBadge = null;
                      let statusBadge = null;

                      if (selected && correct) {
                        // Tích đúng: icon check xanh
                        containerClass = "border border-2 border-success bg-success-subtle text-success-emphasis fw-medium";
                        iconBadge = (
                          <span
                            className="badge bg-success text-white d-inline-flex align-items-center justify-content-center me-2"
                            style={{ width: "36px", height: "32px" }}
                            title="Bạn chọn đúng"
                          >
                            <i className="bi bi-check-lg fs-5" />
                          </span>
                        );
                        statusBadge = (
                          <Badge bg="success" className="ms-auto py-1 px-2 d-inline-flex align-items-center gap-1">
                            <i className="bi bi-check2-circle" /> Bạn chọn đúng
                          </Badge>
                        );
                      } else if (selected && !correct) {
                        // Tích sai: icon X đỏ
                        containerClass = "border border-2 border-danger bg-danger-subtle text-danger-emphasis fw-medium";
                        iconBadge = (
                          <span
                            className="badge bg-danger text-white d-inline-flex align-items-center justify-content-center me-2"
                            style={{ width: "36px", height: "32px" }}
                            title="Bạn chọn sai"
                          >
                            <i className="bi bi-x-lg fs-5" />
                          </span>
                        );
                        statusBadge = (
                          <Badge bg="danger" className="ms-auto py-1 px-2 d-inline-flex align-items-center gap-1">
                            <i className="bi bi-x-circle" /> Bạn chọn sai
                          </Badge>
                        );
                      } else if (!selected && correct) {
                        // Đáp án đúng: icon check xanh
                        containerClass = "border border-2 border-success bg-success-subtle text-success-emphasis fw-medium";
                        iconBadge = (
                          <span
                            className="badge bg-success text-white d-inline-flex align-items-center justify-content-center me-2"
                            style={{ width: "36px", height: "32px" }}
                            title="Đáp án đúng"
                          >
                            <i className="bi bi-check-lg fs-5" />
                          </span>
                        );
                        statusBadge = (
                          <Badge bg="success" className="ms-auto py-1 px-2 d-inline-flex align-items-center gap-1">
                            <i className="bi bi-check-lg" /> Đáp án đúng
                          </Badge>
                        );
                      } else {
                        // Phương án không chọn và không phải đáp án đúng
                        iconBadge = (
                          <span
                            className="badge bg-white text-muted border me-2 d-inline-flex align-items-center justify-content-center"
                            style={{ width: "36px", height: "32px", fontSize: "0.85rem" }}
                          >
                            {optionLabel(index)}
                          </span>
                        );
                      }

                      return (
                        <div
                          key={o.code}
                          className={`p-2 px-3 rounded d-flex align-items-center justify-content-between ${containerClass}`}
                        >
                          <div className="d-flex align-items-center flex-grow-1 me-2">
                            {iconBadge}
                            {(selected || correct) && (
                              <strong className="me-2">{optionLabel(index)}.</strong>
                            )}
                            <div className="flex-grow-1">
                              <MarkdownView content={o.content} inline />
                            </div>
                          </div>
                          {statusBadge}
                        </div>
                      );
                    })}
                  </div>
                )}

                <TheoryBasisBox content={q.theoryBasis} />

                {q.explanation && (
                  <div className="mt-2 p-2 px-3 rounded bg-info-subtle border border-info text-info-emphasis small">
                    <strong>
                      <i className="bi bi-lightbulb me-1" />
                      {t("result.explanation")}:
                    </strong>{" "}
                    <MarkdownView content={q.explanation} />
                  </div>
                )}

                {!q.isCorrect && !q.isVoided && <PracticeSimilarButton attemptId={attemptId} questionId={q.id} />}
              </Card.Body>
            </Card>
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
export function PracticeAttemptButton({ attemptId }: { attemptId: string }) {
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
    <div className="mt-1">
      <Button size="sm" variant="outline-primary" disabled={practice.isPending} onClick={() => practice.mutate()}>
        <i className="bi bi-bullseye me-1" aria-hidden="true" />
        {t(practice.isPending ? "result.practiceCreating" : "student.practiceWrong")}
      </Button>
      {practice.error && <div className="small text-danger mt-1">{describeError(practice.error)}</div>}
    </div>
  );
}

export function HistoryPage() {
  const { t } = useTranslation();
  const [kind, setKind] = useState<ExamKind>("GRADED");
  const query = useInfiniteQuery({
    queryKey: ["history", "scroll", kind],
    initialPageParam: 1,
    queryFn: ({ pageParam }) => studentApi.history({ page: pageParam, pageSize: 18, kind }),
    getNextPageParam: (last) => (last.page < last.totalPages ? last.page + 1 : undefined),
  });
  const historyItems = query.data?.pages.flatMap((p) => p.items) ?? [];

  return (
    <>
      <h1 className="h4 mb-3">{t("nav.history")}</h1>
      <Nav variant="tabs" className="mb-3" activeKey={kind} onSelect={(k) => k && setKind(k as ExamKind)}>
        <Nav.Item>
          <Nav.Link eventKey="GRADED">Đề chấm điểm</Nav.Link>
        </Nav.Item>
        <Nav.Item>
          <Nav.Link eventKey="PRACTICE">Đề luyện</Nav.Link>
        </Nav.Item>
      </Nav>
      {query.error && <ErrorAlert error={query.error} />}
      {query.isLoading && <Loading />}
      {query.data && historyItems.length === 0 && <Empty />}
      {query.data && historyItems.length > 0 && (
        <>
          <div className="table-card table-responsive table-stack">
            <Table size="sm" hover className="align-middle mb-0">
              <thead>
                <tr>
                  <th>Đề thi</th>
                  <th>Lượt</th>
                  <th>{t("common.status")}</th>
                  <th>Bắt đầu</th>
                  <th>Nộp bài</th>
                  <th>{t("result.score")}</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {historyItems.map((h) => (
                  <tr key={h.attemptId}>
                    <td data-label="Đề thi" className="fw-semibold">{h.examName}</td>
                    <td data-label="Lượt">{h.attemptNumber}</td>
                    <td data-label={t("common.status")}>{t(`enums.attemptStatus.${h.status}`)}</td>
                    <td data-label="Bắt đầu">{formatDateTime(h.startedAt)}</td>
                    <td data-label="Nộp bài">{formatDateTime(h.submittedAt)}</td>
                    <td data-label={t("result.score")}>
                      {h.scoreVisible ? formatScore(h.totalScore, h.maxScore) : h.pendingManualGrading ? <Badge bg="warning" text="dark">{t("result.grading")}</Badge> : "—"}
                      {h.passed != null && h.scoreVisible && (
                        <Badge bg={h.passed ? "success" : "danger"} className="ms-2">
                          {h.passed ? t("result.passed") : t("result.failed")}
                        </Badge>
                      )}
                    </td>
                    <td>
                      {h.status === "IN_PROGRESS" ? (
                        <Link to={`/student/attempts/${h.attemptId}`}>{t("student.continue")}</Link>
                      ) : h.status !== "CANCELLED" ? (
                        <Link to={`/student/results/${h.attemptId}`}>{t("student.viewResult")}</Link>
                      ) : null}
                      {(h.status === "SUBMITTED" || h.status === "AUTO_SUBMITTED") && h.scoreVisible && (h.percentage ?? 100) < 100 && (
                        <PracticeAttemptButton attemptId={h.attemptId} />
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </Table>
          </div>
          <InfiniteSentinel hasMore={!!query.hasNextPage} loading={query.isFetchingNextPage} onReach={() => void query.fetchNextPage()} />
        </>
      )}
    </>
  );
}

/**
 * Bảng xem lại kết quả câu hỏi trắc nghiệm Đúng / Sai đa mệnh đề
 */
function TrueFalseReviewTable({
  question,
}: {
  question: {
    options: { code: string; content: string }[];
    answerText: string | null;
    selectedOptions: string[];
    correctOptions: string[];
  };
}) {
  let parsedUserChoices: Record<string, boolean> = {};
  if (question.answerText && question.answerText.trim().startsWith("{")) {
    try {
      parsedUserChoices = JSON.parse(question.answerText);
    } catch {
      // ignore
    }
  } else if (question.selectedOptions && question.selectedOptions.length > 0) {
    for (const opt of question.options) {
      parsedUserChoices[opt.code] = question.selectedOptions.includes(opt.code);
    }
  }

  return (
    <div className="table-responsive rounded border mb-2 overflow-hidden shadow-sm">
      <table className="table table-bordered mb-0 align-middle">
        <thead style={{ backgroundColor: "#064e3b", color: "#ffffff" }}>
          <tr>
            <th style={{ backgroundColor: "#064e3b", color: "#ffffff", padding: "10px 14px" }}>
              Phát biểu
            </th>
            <th style={{ backgroundColor: "#064e3b", color: "#ffffff", width: "120px", textAlign: "center", padding: "10px" }}>
              Bạn chọn
            </th>
            <th style={{ backgroundColor: "#064e3b", color: "#ffffff", width: "120px", textAlign: "center", padding: "10px" }}>
              Đáp án
            </th>
          </tr>
        </thead>
        <tbody>
          {question.options.map((opt) => {
            const hasAnswered = parsedUserChoices[opt.code] !== undefined;
            const studentSaysTrue = parsedUserChoices[opt.code] === true;
            const isCorrectTrue = question.correctOptions.includes(opt.code);
            const isItemCorrect = hasAnswered && studentSaysTrue === isCorrectTrue;

            return (
              <tr key={opt.code} className={isItemCorrect ? "table-success-subtle" : "table-danger-subtle"}>
                <td className="py-2 px-3">
                  <div className="d-flex align-items-baseline gap-2">
                    <span
                      className="badge rounded-circle text-white fw-bold d-inline-flex align-items-center justify-content-center flex-shrink-0"
                      style={{
                        backgroundColor: "#064e3b",
                        width: "24px",
                        height: "24px",
                        fontSize: "0.82rem",
                      }}
                    >
                      {opt.code}
                    </span>
                    <div className="flex-grow-1">
                      <MarkdownView content={opt.content} inline />
                    </div>
                  </div>
                </td>
                <td className="text-center">
                  {!hasAnswered ? (
                    <span className="text-muted small fst-italic">Chưa chọn</span>
                  ) : studentSaysTrue ? (
                    <Badge bg="primary" className="px-2 py-1">Đúng</Badge>
                  ) : (
                    <Badge bg="secondary" className="px-2 py-1">Sai</Badge>
                  )}
                </td>
                <td className="text-center">
                  {isCorrectTrue ? (
                    <Badge bg="success" className="px-2 py-1">Đúng</Badge>
                  ) : (
                    <Badge bg="danger" className="px-2 py-1">Sai</Badge>
                  )}
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}

/**
 * Hiển thị các ô vuông điền đáp án ngắn cho câu hỏi điền số (đồng bộ giao diện làm bài và kết quả)
 */
function SquareGridDisplay({
  value,
  isCorrect,
  variant,
}: {
  value: string;
  isCorrect?: boolean;
  variant: "student" | "correct";
}) {
  const chars = (value || "").split("");
  if (chars.length === 0) {
    chars.push("");
  }

  const isGreen = variant === "correct" || isCorrect;
  const borderColor = isGreen ? "#059669" : "#dc2626";
  const bgColor = isGreen ? "#ecfdf5" : "#fef2f2";
  const textColor = isGreen ? "#065f46" : "#991b1b";

  return (
    <div className="d-flex gap-2">
      {chars.map((c, i) => (
        <div
          key={i}
          className="d-flex align-items-center justify-content-center fw-bold fs-4 rounded border shadow-sm"
          style={{
            width: "44px",
            height: "48px",
            backgroundColor: c ? bgColor : "#f8fafc",
            borderColor: c ? borderColor : "#cbd5e1",
            borderWidth: "2px",
            color: textColor,
          }}
        >
          {c || <span className="text-muted small opacity-25">_</span>}
        </div>
      ))}
    </div>
  );
}

/**
 * Xem lại câu hỏi Đúng / Sai đơn (1 mệnh đề)
 */
function SingleTrueFalseReview({
  question,
}: {
  question: {
    options: { code: string; content: string }[];
    answerText: string | null;
    selectedOptions: string[];
    correctOptions: string[];
    isCorrect: boolean;
  };
}) {
  const opt = question.options[0]!;
  let studentChoice: boolean | null = null;
  if (question.answerText && question.answerText.trim().startsWith("{")) {
    try {
      const parsed = JSON.parse(question.answerText);
      if (parsed[opt.code] === true) studentChoice = true;
      else if (parsed[opt.code] === false) studentChoice = false;
    } catch {
      // ignore
    }
  } else if (question.selectedOptions.includes(opt.code)) {
    studentChoice = true;
  } else if (question.answerText?.trim().toLowerCase() === "false" || question.answerText?.trim().toLowerCase() === "sai") {
    studentChoice = false;
  } else if (question.answerText?.trim().toLowerCase() === "true" || question.answerText?.trim().toLowerCase() === "đúng") {
    studentChoice = true;
  }

  const isCorrectTrue = question.correctOptions.includes(opt.code);

  return (
    <div className="p-3 rounded border mb-2 bg-light">
      {opt.content && (
        <div className="mb-2 pb-2 border-bottom">
          <strong className="text-secondary small d-block mb-1">Mệnh đề:</strong>
          <MarkdownView content={opt.content} inline />
        </div>
      )}
      <div className="d-flex flex-wrap align-items-center justify-content-between gap-3">
        <div className="d-flex align-items-center gap-2">
          <span className="text-secondary small">Bạn chọn:</span>
          {studentChoice === null ? (
            <Badge bg="secondary">Chưa chọn</Badge>
          ) : studentChoice ? (
            <Badge bg="primary" className="px-2 py-1 fs-6">Đúng</Badge>
          ) : (
            <Badge bg="secondary" className="px-2 py-1 fs-6">Sai</Badge>
          )}
        </div>
        <div className="d-flex align-items-center gap-2">
          <span className="text-secondary small">Đáp án đúng:</span>
          {isCorrectTrue ? (
            <Badge bg="success" className="px-2 py-1 fs-6">Đúng</Badge>
          ) : (
            <Badge bg="danger" className="px-2 py-1 fs-6">Sai</Badge>
          )}
        </div>
        <div>
          {question.isCorrect ? (
            <Badge bg="success" className="py-2 px-3 d-inline-flex align-items-center gap-1">
              <i className="bi bi-check-circle-fill" /> Bạn trả lời đúng
            </Badge>
          ) : (
            <Badge bg="danger" className="py-2 px-3 d-inline-flex align-items-center gap-1">
              <i className="bi bi-x-circle-fill" /> Bạn trả lời sai
            </Badge>
          )}
        </div>
      </div>
    </div>
  );
}



/** Nhãn loại đề cho học viên (D-33). */
function ExamKindBadge({ kind }: { kind?: string }) {
  return kind === "PRACTICE" ? (
    <Badge bg="info" className="ms-1">
      Đề luyện
    </Badge>
  ) : (
    <Badge bg="primary" className="ms-1">
      Tính điểm
    </Badge>
  );
}
