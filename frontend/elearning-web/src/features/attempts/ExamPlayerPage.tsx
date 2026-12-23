import { useCallback, useEffect, useReducer, useRef, useState, type CSSProperties, type ReactNode } from "react";
import { Alert, Badge, Button, Card, Form, Modal, Spinner } from "react-bootstrap";
import { useNavigate, useParams } from "react-router";
import { useTranslation } from "react-i18next";
import type { TFunction } from "i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { studentApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { describeError } from "../../utils/errors";
import { MarkdownView } from "../../components/common/MarkdownView";
import { MediaUrls } from "../../components/common/MediaUrls";
import { useToast } from "../../components/common/toast";
import { TheoryBasisBox } from "../../components/common/TheoryBasisBox";
import { formatDuration, formatNumber, optionLabel } from "../../utils/format";
import type { Attempt, AttemptQuestion } from "../../types/api";
import {
  clearBackup,
  initPlayerState,
  isAnswered,
  isUnsaved,
  isUntimedAttempt,
  loadBackup,
  playerReducer,
  type AnswerDraft,
  type PlayerState,
} from "./playerState";
import { AnswerImageField } from "./AnswerImageField";
import { useAnswerImages } from "./useAnswerImages";
import { refreshExamLists } from "../student/studentQueries";
import "../student/student-portal.css";
import { useAttemptEvents, useAutosave, useCountdown, useQuestionTimer, type SaveStatus } from "./playerHooks";

/** Khớp giới hạn server (AttemptContracts.MaxAnswerTextLength). */
const ESSAY_MAX_LENGTH = 20_000;

/** Hết giờ mà ảnh còn đang tải: chờ thêm trong thời gian ân hạn của server (30 giây) rồi mới tự nộp. */
const UPLOAD_WAIT_AT_TIMEOUT_MS = 20_000;

/** Trang làm bài (docs/06-frontend.md mục 4). */
export function ExamPlayerPage() {
  const { attemptId = "" } = useParams();
  const navigate = useNavigate();
  const query = useQuery({
    queryKey: ["attempt", attemptId],
    queryFn: () => studentApi.attempt(attemptId),
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });

  useEffect(() => {
    if (query.data && query.data.status !== "IN_PROGRESS") {
      navigate(`/student/results/${attemptId}`, { replace: true });
    }
  }, [query.data, attemptId, navigate]);

  if (query.error) {
    return <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />;
  }
  if (!query.data || query.data.status !== "IN_PROGRESS") {
    return <Loading />;
  }
  return (
    <MediaUrls value={query.data.media}>
      <Player attempt={query.data} />
    </MediaUrls>
  );
}

/**
 * Trình làm bài nhúng trong khung khác (Luyện đề cạnh video, D-75): không chuyển trang khi nộp, báo lại qua onFinished.
 * Lượt đã kết thúc thì gọi onFinished ngay.
 */
export function EmbeddedExamPlayer({ attemptId, onFinished }: { attemptId: string; onFinished: (attemptId: string) => void }) {
  const query = useQuery({
    queryKey: ["attempt", attemptId],
    queryFn: () => studentApi.attempt(attemptId),
    staleTime: Infinity,
    refetchOnWindowFocus: false,
  });
  const done = query.data && query.data.status !== "IN_PROGRESS";
  useEffect(() => {
    if (done) onFinished(attemptId);
  }, [done, attemptId, onFinished]);
  if (query.error) {
    return <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />;
  }
  if (!query.data || done) {
    return <Loading />;
  }
  return (
    <div className="player-embedded">
      <MediaUrls value={query.data.media}>
        <Player attempt={query.data} onFinished={onFinished} />
      </MediaUrls>
    </div>
  );
}

function Player({ attempt, onFinished }: { attempt: Attempt; onFinished?: (attemptId: string) => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [state, dispatch] = useReducer(playerReducer, attempt, (a) => initPlayerState(a, Date.now(), loadBackup(a.attemptId)));
  const [showConfirm, setShowConfirm] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);
  const [multiTab, setMultiTab] = useState(false);
  const [timeUp, setTimeUp] = useState(false);

  const questions = [...attempt.questions].sort((a, b) => a.order - b.order);
  const current = questions[state.currentIndex]!;

  const finish = useCallback(() => {
    clearBackup(attempt.attemptId);
    refreshExamLists(queryClient);
    if (onFinished) {
      onFinished(attempt.attemptId);
      return;
    }
    navigate(`/student/results/${attempt.attemptId}`, { replace: true });
  }, [attempt.attemptId, navigate, onFinished, queryClient]);

  const autosave = useAutosave(state, dispatch, finish);
  const events = useAttemptEvents(attempt.attemptId, () => setMultiTab(true));
  const toast = useToast();
  const images = useAnswerImages(attempt.attemptId);
  const questionTimer = useQuestionTimer(attempt.attemptId, attempt.questions, current.id);

  const { settle, discardAll } = images;
  const submit = useCallback(async (withoutPendingImages = false) => {
    setSubmitting(true);
    setSubmitError(null);
    if (withoutPendingImages) {
      discardAll();
    }
    // Nút nộp chỉ bấm được khi không còn ảnh đang tải; ở đây chỉ còn trường hợp hết giờ
    const missingImages = await settle(UPLOAD_WAIT_AT_TIMEOUT_MS);
    await Promise.all([autosave.flush(), questionTimer.flush()]);
    // Nộp bài là idempotent: lỗi mạng thì thử lại tối đa 3 lần
    for (let i = 0; i < 3; i++) {
      try {
        await studentApi.submit(attempt.attemptId);
        autosave.stop();
        if (missingImages > 0) {
          toast.error(t("answerImages.notSubmitted", { count: missingImages }));
        }
        finish();
        return;
      } catch (error) {
        if (i === 2) {
          setSubmitError(describeError(error));
        }
      }
    }
    setSubmitting(false);
  }, [attempt.attemptId, autosave, questionTimer, finish, settle, discardAll, toast, t]);

  // Trước đây đọc attempt.durationMinutes (API không trả) nên mọi đề bị coi là không giới hạn giờ: không đếm ngược, không tự nộp
  const isUntimed = isUntimedAttempt(attempt);

  const remaining = useCountdown(state, () => {
    if (isUntimed) {
      return;
    }
    setTimeUp(true);
    void submit();
  });

  // Cảnh báo khi rời trang còn câu chưa lưu
  const unsavedCount = Object.values(state.answers).filter(isUnsaved).length;
  const pendingImageCount = images.pending.length;
  const uploadingCount = images.pending.filter((p) => p.status === "uploading").length;
  const hasUnsaved = unsavedCount + pendingImageCount > 0;
  useEffect(() => {
    if (!hasUnsaved) {
      return;
    }
    const handler = (e: BeforeUnloadEvent) => {
      e.preventDefault();
    };
    window.addEventListener("beforeunload", handler);
    return () => window.removeEventListener("beforeunload", handler);
  }, [hasUnsaved]);

  const answeredCount = questions.filter((q) => isAnswered(state.answers[q.id], q.images?.length)).length;
  const missingCount = questions.length - answeredCount;
  // Chỉ tô đỏ con số trong câu "còn N câu bỏ trống"
  const [missingBefore, missingAfter] = t("player.confirmMissing", { missing: missingCount }).split(String(missingCount));
  const markedCount = questions.filter((q) => state.answers[q.id]?.isMarkedForReview).length;

  return (
    <>
      <header className="player-header sticky-top">
        <div className="container-fluid d-flex align-items-center gap-3 py-2">
          <span className="player-header-icon d-none d-sm-inline-flex" aria-hidden="true">
            <i className="bi bi-journal-text" />
          </span>
          <div className="flex-grow-1 min-w-0">
            <h1 className="h6 mb-0 text-truncate">{attempt.examName}</h1>
            <div className="player-header-sub d-none d-sm-block">
              {t("player.answeredCount", { answered: answeredCount, total: questions.length })}
            </div>
          </div>
          <SaveIndicator status={autosave.status} online={state.online} />
          <Timer remainingMs={remaining} isUntimed={isUntimed} isPractice={attempt.kind === "PRACTICE"} />
        </div>
        {/* Thanh tiến độ: số câu đã trả lời */}
        <div className="player-progress" aria-hidden="true">
          <div className="player-progress-bar" style={{ width: `${questions.length ? (answeredCount / questions.length) * 100 : 0}%` }} />
        </div>
      </header>

      <div className="container-fluid py-3 player-body">
        {multiTab && <Alert variant="warning">{t("player.multiTab")}</Alert>}
        {!state.online && <Alert variant="warning">{t("player.offline")}</Alert>}
        {/* Danh sách câu luôn hiện: cột bên phải, hoặc nằm trên câu hỏi khi khung hẹp (cạnh video, điện thoại) */}
        <div className="player-grid">
          <div className="player-main">
            <QuestionCard
              question={current}
              total={questions.length}
              draft={state.answers[current.id]!}
              onSelect={(options) => dispatch({ type: "select", questionId: current.id, options })}
              onText={(text) => dispatch({ type: "text", questionId: current.id, text })}
              onMark={(marked) => dispatch({ type: "mark", questionId: current.id, marked })}
              onPaste={events.recordPaste}
              attachments={<AnswerImageField questionId={current.id} images={current.images ?? []} uploads={images} />}
            />
            <PlayerHint key={current.id} attempt={attempt} question={current} />
            <div className="d-flex justify-content-between mt-3">
              <Button
                variant="outline-primary"
                className="player-step"
                disabled={state.currentIndex === 0}
                onClick={() => dispatch({ type: "goto", index: state.currentIndex - 1 })}
              >
                {t("player.previous")}
              </Button>
              <Button
                variant="primary"
                className="player-step"
                disabled={state.currentIndex >= questions.length - 1}
                onClick={() => dispatch({ type: "goto", index: state.currentIndex + 1 })}
              >
                {t("player.next")}
              </Button>
            </div>
          </div>
          <aside className="player-side" aria-label={t("player.navigator")}>
            <Card className="player-navigator">
              <Card.Body>
                <Navigator questions={questions} state={state} onGoto={(index) => dispatch({ type: "goto", index })} />
              </Card.Body>
            </Card>
          </aside>
        </div>
        <div className="player-finish mt-4">
          <span className="player-finish-icon" aria-hidden="true">
            <i className="bi bi-flag-fill" />
          </span>
          <div className="flex-grow-1 min-w-0">
            <div className="player-finish-title">{t("player.finishTitle")}</div>
            <div className="small text-secondary">{t("player.answeredCount", { answered: answeredCount, total: questions.length })}</div>
          </div>
          <Button size="lg" variant="success" className="btn-cta px-4" onClick={() => setShowConfirm(true)} disabled={submitting}>
            <i className="bi bi-send-check me-2" aria-hidden="true" />
            {t("player.submit")}
          </Button>
        </div>
      </div>

      <Modal show={showConfirm} onHide={() => !submitting && setShowConfirm(false)} centered className="player-modal">
        <Modal.Header closeButton={!submitting}>
          <Modal.Title as="h2" className="h5">
            {t("player.confirmTitle")}
          </Modal.Title>
        </Modal.Header>
        <Modal.Body>
          {submitError && <Alert variant="danger">{submitError}</Alert>}
          <p className="mb-2">
            {t("player.confirmSummary", { answered: answeredCount, total: questions.length })}
            {missingCount > 0 && (
              <>
                , {missingBefore}
                <b className="player-missing">{missingCount}</b>
                {missingAfter}
              </>
            )}
            .
          </p>
          {(markedCount > 0 || unsavedCount > 0) && (
            <ul className="mb-2">
              {markedCount > 0 && <li>{t("player.confirmMarked", { count: markedCount })}</li>}
              {unsavedCount > 0 && <li>{t("player.confirmUnsaved", { count: unsavedCount })}</li>}
            </ul>
          )}
          <p className="mb-0">{t("player.confirmText")}</p>
          {questions.some((q) => q.type === "ESSAY" && q.score > 0) && <p className="mt-2 mb-0">{t("player.confirmEssay")}</p>}
          {pendingImageCount > 0 && (
            <Alert variant="warning" className="mt-3 mb-0">
              <div>{uploadingCount > 0 ? t("answerImages.stillUploading", { count: uploadingCount }) : t("answerImages.failedBeforeSubmit", { count: pendingImageCount })}</div>
              <div className="d-flex flex-wrap gap-2 mt-2">
                {uploadingCount === 0 && (
                  <Button size="sm" variant="outline-primary" disabled={submitting} onClick={() => images.pending.forEach(images.retry)}>
                    {t("answerImages.retry")}
                  </Button>
                )}
                <Button size="sm" variant="outline-danger" disabled={submitting} onClick={() => void submit(true)}>
                  {t("answerImages.submitWithout")}
                </Button>
              </div>
            </Alert>
          )}
        </Modal.Body>
        <Modal.Footer>
          <Button variant="outline-primary" className="player-step" onClick={() => setShowConfirm(false)} disabled={submitting}>
            {t("player.keepWorking")}
          </Button>
          <Button variant="success" className="btn-strong player-step" onClick={() => void submit()} disabled={submitting || pendingImageCount > 0}>
            {submitting && <Spinner size="sm" animation="border" className="me-2" />}
            {t("player.submit")}
          </Button>
        </Modal.Footer>
      </Modal>

      <Modal show={timeUp} backdrop="static" keyboard={false} centered>
        <Modal.Body className="text-center py-4" role="alert">
          <Spinner animation="border" className="mb-3" />
          <p className="mb-0">{t("player.timeUp")}</p>
          {submitError && <Alert variant="danger" className="mt-3">{submitError}</Alert>}
        </Modal.Body>
      </Modal>
    </>
  );
}

/**
 * Gợi ý trong lúc làm bài (đề luyện, D-63): bấm mới mở. Nội dung vừa mở được ghi vào cache của lượt thi
 * để chuyển câu qua lại vẫn còn; tải lại trang thì server trả lại các câu đã mở.
 */
function PlayerHint({ attempt, question }: { attempt: Attempt; question: AttemptQuestion }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const open = useMutation({
    mutationFn: () => studentApi.openHint(attempt.attemptId, question.id),
    onSuccess: (hint) =>
      queryClient.setQueryData<Attempt>(["attempt", attempt.attemptId], (old) =>
        old && {
          ...old,
          hintsUsed: hint.hintsUsed,
          media: { ...old.media, ...hint.media },
          questions: old.questions.map((q) => (q.id === question.id ? { ...q, theoryBasis: hint.theoryBasis, hintAvailable: false } : q)),
        },
      ),
  });

  if (!question.hintAvailable) {
    return <TheoryBasisBox content={question.theoryBasis} className="mt-3" />;
  }

  const limit = attempt.hintLimit ?? null;
  const left = limit === null ? null : Math.max(0, limit - (attempt.hintsUsed ?? 0));
  return (
    <div className="mt-3">
      <Button variant="warning" disabled={open.isPending || left === 0} onClick={() => open.mutate()}>
        <i className="bi bi-lightbulb me-1" aria-hidden="true" />
        {t("result.openHint")}
      </Button>
      {left !== null && <span className="small text-secondary ms-2">{t("result.hintsLeft", { left, limit })}</span>}
      {open.error && <div className="small text-danger mt-1">{describeError(open.error)}</div>}
    </div>
  );
}

function Timer({ remainingMs, isUntimed, isPractice }: { remainingMs: number; isUntimed?: boolean; isPractice?: boolean }) {
  const { t } = useTranslation();
  if (isUntimed) {
    return (
      <div className="player-timer player-timer-free">
        <i className="bi bi-infinity" aria-hidden="true" />
        <span className="d-none d-md-inline">{t(isPractice ? "player.untimedPractice" : "player.untimed")}</span>
        <span className="d-md-none">{t(isPractice ? "player.untimedPracticeShort" : "player.untimedShort")}</span>
      </div>
    );
  }
  const seconds = Math.max(0, Math.floor(remainingMs / 1000));
  const warning = seconds <= 60;
  const caution = seconds <= 5 * 60;
  return (
    <div className={`player-timer ${warning ? "is-warning" : caution ? "is-caution" : ""}`} aria-label={t("player.timeLeft")}>
      <i className="bi bi-stopwatch" aria-hidden="true" />
      <span className="visually-hidden">{t("player.timeLeft")}: </span>
      {formatDuration(seconds)}
      {warning && <span className="ms-2 small">{t("player.timeWarning")}</span>}
      {(seconds === 300 || seconds === 60) && (
        <span className="visually-hidden" role="status">
          {t("player.timeWarning")}
        </span>
      )}
    </div>
  );
}

function SaveIndicator({ status, online }: { status: SaveStatus; online: boolean }) {
  const { t } = useTranslation();
  const map: Record<SaveStatus, [string, string]> = {
    saved: ["success", t("player.saved")],
    saving: ["secondary", t("player.saving")],
    unsaved: ["warning", t("player.unsaved")],
  };
  // Mất mạng: câu đã lưu vẫn là đã lưu; câu đang chờ hiển thị "chưa lưu" (không phải "đang lưu").
  const effective = !online && status === "saving" ? "unsaved" : status;
  const [bg, text] = map[effective];
  const icon = effective === "saved" ? "bi-cloud-check-fill" : effective === "saving" ? "bi-arrow-repeat" : "bi-cloud-slash-fill";
  return (
    <Badge bg={bg} text={bg === "warning" ? "dark" : undefined} role="status" className="player-save">
      <i className={`bi ${icon} me-1`} aria-hidden="true" />
      {text}
    </Badge>
  );
}

function Navigator({ questions, state, onGoto }: { questions: AttemptQuestion[]; state: PlayerState; onGoto: (index: number) => void }) {
  const { t } = useTranslation();
  const answered = questions.filter((q) => isAnswered(state.answers[q.id], q.images?.length)).length;
  const percent = questions.length ? Math.round((answered / questions.length) * 100) : 0;
  return (
    <>
      <div className="navigator-summary">
        <div className="navigator-ring" style={{ "--value": percent } as CSSProperties} aria-hidden="true">
          <span>{percent}%</span>
        </div>
        <div className="min-w-0">
          <div className="navigator-title">{t("player.navigator")}</div>
          <div className="small text-secondary">{t("player.answeredCount", { answered, total: questions.length })}</div>
        </div>
      </div>
      <div className="navigator-grid" role="list">
        {questions.map((q, index) => {
          const draft = state.answers[q.id];
          const isDone = isAnswered(draft, q.images?.length);
          const marked = !!draft?.isMarkedForReview;
          const current = index === state.currentIndex;
          const label = `Câu ${q.order}, ${isDone ? t("player.legendAnswered") : t("player.legendUnanswered")}${marked ? `, ${t("player.legendMarked")}` : ""}`;
          return (
            <Button
              key={q.id}
              role="listitem"
              size="sm"
              variant={current ? "primary" : isDone ? "outline-success" : "outline-secondary"}
              className={`nav-question${isDone ? " is-answered" : ""}${marked ? " is-marked" : ""}${current ? " is-current" : ""}`}
              aria-label={label}
              aria-current={current ? "step" : undefined}
              onClick={() => onGoto(index)}
            >
              {q.order}
              {marked && <span className="nav-question-flag" aria-hidden>⚑</span>}
            </Button>
          );
        })}
      </div>
      <ul className="navigator-legend list-unstyled small text-secondary mt-3 mb-0">
        <li><span className="legend-swatch is-answered" aria-hidden="true" /> {t("player.legendAnswered")}</li>
        <li><span className="legend-swatch is-marked" aria-hidden="true" /> {t("player.legendMarked")}</li>
        <li><span className="legend-swatch" aria-hidden="true" /> {t("player.legendUnanswered")}</li>
      </ul>
    </>
  );
}

/**
 * Câu Đúng/Sai kiểu cũ (hai lựa chọn TRUE / FALSE): chọn một trong hai như câu chọn một.
 * Câu nhiều mệnh đề (A, B, C, D…) thì mỗi mệnh đề chọn Đúng hoặc Sai (docs/02-nghiep-vu.md mục 2).
 */
export function isClassicTrueFalse(options: readonly { code: string }[]): boolean {
  const codes = options.map((o) => o.code.toUpperCase());
  return codes.length === 2 && codes.includes("TRUE") && codes.includes("FALSE");
}

/** Chữ trong ngoặc ở đầu câu: loại câu (Đúng / Sai, trả lời ngắn) và điểm; tự luận không chấm tay thì không tính điểm (D-70, D-80). */
function questionTypeNote(t: TFunction, question: Pick<AttemptQuestion, "type" | "score">): string {
  if (question.type === "ESSAY") return question.score > 0 ? t("player.essayScore", { score: formatNumber(question.score) }) : t("player.essayNoScore");
  const points = t("player.points", { score: formatNumber(question.score) });
  if (question.type === "TRUE_FALSE") return `${t("player.typeTrueFalse")}, ${points}`;
  if (question.type === "FILL_IN") return `${t("player.typeShort")}, ${points}`;
  return points;
}

export function QuestionCard({
  question,
  total,
  draft,
  onSelect,
  onText,
  onMark,
  onPaste,
  readOnly = false,
  attachments,
}: {
  question: Pick<AttemptQuestion, "id" | "order" | "content" | "contentFormat" | "type" | "answerDataType" | "score" | "options" | "expectedLength">;
  total: number;
  draft: Pick<AnswerDraft, "selectedOptions" | "answerText" | "isMarkedForReview">;
  onSelect: (options: string[]) => void;
  onText: (text: string) => void;
  onMark: (marked: boolean) => void;
  onPaste?: () => void;
  readOnly?: boolean;
  /** Khối ảnh bài làm dưới ô gõ của câu tự luận (D-80). */
  attachments?: ReactNode;
}) {
  const { t } = useTranslation();
  const name = `q-${question.id}`;

  return (
    <Card>
      <Card.Body>
        <div className="d-flex justify-content-between align-items-center mb-2">
          <span className="fw-semibold">
            {t("player.question", { order: question.order, total })}{" "}
            <span className="text-secondary small">
              ({questionTypeNote(t, question)})
            </span>
          </span>
          {!readOnly && (
            <Form.Check
              type="switch"
              className="player-mark"
              id={`${name}-mark`}
              label={draft.isMarkedForReview ? t("player.marked") : t("player.mark")}
              checked={draft.isMarkedForReview}
              onChange={(e) => onMark(e.target.checked)}
            />
          )}
        </div>
        <MarkdownView content={question.content} format={question.contentFormat} />

        {question.type === "TRUE_FALSE" && !isClassicTrueFalse(question.options) ? (
          <TrueFalseStatements
            options={question.options}
            selectedOptions={draft.selectedOptions}
            answerText={draft.answerText}
            readOnly={readOnly}
            onSelect={onSelect}
            onText={onText}
          />
        ) : question.type === "ESSAY" ? (
          <>
          <Form.Group controlId={`${name}-essay`} className="mt-3">
            <Form.Label className="visually-hidden">{t("player.essayPlaceholder")}</Form.Label>
            <Form.Control
              as="textarea"
              rows={10}
              value={draft.answerText ?? ""}
              placeholder={t("player.essayPlaceholder")}
              maxLength={ESSAY_MAX_LENGTH}
              readOnly={readOnly}
              onChange={(e) => onText(e.target.value)}
              onPaste={onPaste}
            />
            <Form.Text>{t("player.essayCount", { count: (draft.answerText ?? "").length, max: ESSAY_MAX_LENGTH })}</Form.Text>
          </Form.Group>
          {attachments}
          </>
        ) : question.type === "FILL_IN" && question.answerDataType === "NUMBER" ? (
          <SquareGridAnswerBox
            value={draft.answerText ?? ""}
            expectedLength={question.expectedLength}
            readOnly={readOnly}
            onChange={onText}
            onPaste={onPaste}
          />
        ) : question.type === "FILL_IN" ? (
          <Form.Group controlId={`${name}-text`} className="mt-3">
            <Form.Label className="visually-hidden">{t("player.fillPlaceholder")}</Form.Label>
            <Form.Control
              value={draft.answerText ?? ""}
              placeholder={t("player.fillPlaceholder")}
              maxLength={1000}
              readOnly={readOnly}
              onChange={(e) => onText(e.target.value)}
              onPaste={onPaste}
            />
          </Form.Group>
        ) : (
          <fieldset className="mt-3">
            <legend className="visually-hidden">{t("player.question", { order: question.order, total })}</legend>
            {question.options.map((option, index) => {
              const multiple = question.type === "MULTIPLE_CHOICE";
              const checked = draft.selectedOptions.includes(option.code);
              return (
                <Form.Check
                  key={option.code}
                  id={`${name}-${option.code}`}
                  type={multiple ? "checkbox" : "radio"}
                  name={name}
                  className="option-item border rounded px-3 py-2 mb-2"
                  disabled={readOnly}
                  checked={checked}
                  onChange={() =>
                    onSelect(
                      multiple
                        ? checked
                          ? draft.selectedOptions.filter((c) => c !== option.code)
                          : [...draft.selectedOptions, option.code]
                        : [option.code],
                    )
                  }
                  label={
                    question.type === "TRUE_FALSE" ? (
                      <strong>{option.code === "TRUE" ? "Đúng" : "Sai"}</strong>
                    ) : (
                      <span className="d-flex gap-2">
                        <strong>{optionLabel(index)}.</strong>
                        <MarkdownView content={option.content} inline />
                      </span>
                    )
                  }
                />
              );
            })}
            {!readOnly && draft.selectedOptions.length > 0 && question.type !== "MULTIPLE_CHOICE" && (
              <Button variant="link" size="sm" className="px-0" onClick={() => onSelect([])}>
                Bỏ chọn
              </Button>
            )}
          </fieldset>
        )}
      </Card.Body>
    </Card>
  );
}

/** Lựa chọn Đúng / Sai đã lưu của từng mệnh đề (mã → true / false); mệnh đề chưa chọn không có trong kết quả. */
function parseStatementChoices(codes: string[], selectedOptions: string[], answerText: string | null): Record<string, boolean> {
  const text = answerText?.trim() ?? "";
  const choices: Record<string, boolean> = {};
  if (text.startsWith("{")) {
    try {
      const saved = JSON.parse(text) as Record<string, unknown>;
      for (const code of codes) {
        const value = saved[code];
        if (typeof value === "boolean") choices[code] = value;
      }
      return choices;
    } catch {
      return choices;
    }
  }
  for (const code of codes) {
    if (selectedOptions.includes(code)) choices[code] = true;
  }
  // Câu một mệnh đề ở các lượt cũ có thể lưu chữ thay cho JSON
  const only = codes.length === 1 ? codes[0]! : null;
  if (only && !(only in choices)) {
    if (["true", "đúng"].includes(text.toLowerCase())) choices[only] = true;
    if (["false", "sai"].includes(text.toLowerCase())) choices[only] = false;
  }
  return choices;
}

/**
 * Câu Đúng / Sai theo mệnh đề (file thiết kế, D-76): mỗi dòng "a) …" và hai nút chữ "Đúng", "Sai".
 * Gửi lên server: selectedOptions là mã các mệnh đề chọn Đúng, answerText là JSON đủ mọi mệnh đề đã chọn.
 */
function TrueFalseStatements({ options, selectedOptions, answerText, readOnly = false, onSelect, onText }: {
  options: { code: string; content: string }[];
  selectedOptions: string[];
  answerText: string | null;
  readOnly?: boolean;
  onSelect: (options: string[]) => void;
  onText: (text: string) => void;
}) {
  const { t } = useTranslation();
  const choices = parseStatementChoices(options.map((o) => o.code), selectedOptions, answerText);

  const choose = (code: string, value: boolean) => {
    const next = { ...choices, [code]: value };
    onSelect(Object.keys(next).filter((k) => next[k]));
    onText(JSON.stringify(next));
  };
  const clear = () => {
    onSelect([]);
    onText("");
  };

  return (
    <div className="mt-3">
      <ul className="tf-list">
        {options.map((option, index) => {
          const letter = optionLabel(index).toLowerCase();
          return (
            <li key={option.code}>
              {option.content && (
                <div className="tf-text">
                  <span>{letter})</span>
                  <MarkdownView content={option.content} inline />
                </div>
              )}
              <div className="tf-buttons" role="group" aria-label={t("player.statement", { letter })}>
                {([true, false] as const).map((value) => (
                  <button
                    key={String(value)}
                    type="button"
                    disabled={readOnly}
                    className={choices[option.code] === value ? "on" : undefined}
                    aria-pressed={choices[option.code] === value}
                    aria-label={t("player.statementChoice", { choice: t(value ? "result.true" : "result.false"), letter })}
                    onClick={() => choose(option.code, value)}
                  >
                    {t(value ? "result.true" : "result.false")}
                  </button>
                ))}
              </div>
            </li>
          );
        })}
      </ul>
      {!readOnly && options.length === 1 && Object.keys(choices).length > 0 && (
        <Button variant="link" size="sm" className="px-0" onClick={clear}>
          {t("player.clearSelection")}
        </Button>
      )}
    </div>
  );
}

/**
 * Ô vuông điền đáp án ngắn cho câu hỏi điền số / đáp án ngắn
 * Mỗi ô chỉ nhận số 0-9, dấu - hoặc dấu ,
 */
function SquareGridAnswerBox({
  value,
  expectedLength,
  readOnly,
  onChange,
  onPaste,
}: {
  value: string;
  expectedLength?: number | null;
  readOnly?: boolean;
  onChange: (val: string) => void;
  onPaste?: () => void;
}) {
  const { t } = useTranslation();
  const targetSize = expectedLength && expectedLength > 0 ? expectedLength : 4; // mặc định 4 ô
  const currentLength = (value || "").length;
  const GRID_SIZE = Math.max(targetSize, currentLength, 1);
  const [activeIndex, setActiveIndex] = useState(0);
  const inputRefs = useRef<(HTMLInputElement | null)[]>([]);

  const chars = (value || "").split("").slice(0, GRID_SIZE);
  while (chars.length < GRID_SIZE) {
    chars.push("");
  }

  const ALLOWED_CHARS = new Set([
    "0", "1", "2", "3", "4", "5", "6", "7", "8", "9",
    "-", ",", "."
  ]);

  const handleCharInput = (index: number, char: string) => {
    if (readOnly) return;
    const cleanChar = char === "." ? "," : char;
    if (!ALLOWED_CHARS.has(cleanChar)) return;

    const newChars = [...chars];
    newChars[index] = cleanChar;
    const result = newChars.join("").trimEnd();
    onChange(result);

    if (index < GRID_SIZE - 1) {
      inputRefs.current[index + 1]?.focus();
      setActiveIndex(index + 1);
    }
  };

  const handleKeyDown = (index: number, e: React.KeyboardEvent<HTMLInputElement>) => {
    if (readOnly) return;
    if (e.key === "Backspace") {
      e.preventDefault();
      const newChars = [...chars];
      if (newChars[index]) {
        newChars[index] = "";
        onChange(newChars.join("").trimEnd());
      } else if (index > 0) {
        newChars[index - 1] = "";
        onChange(newChars.join("").trimEnd());
        inputRefs.current[index - 1]?.focus();
        setActiveIndex(index - 1);
      }
    } else if (e.key === "ArrowLeft" && index > 0) {
      e.preventDefault();
      inputRefs.current[index - 1]?.focus();
      setActiveIndex(index - 1);
    } else if (e.key === "ArrowRight" && index < GRID_SIZE - 1) {
      e.preventDefault();
      inputRefs.current[index + 1]?.focus();
      setActiveIndex(index + 1);
    } else if (e.key === "Delete") {
      e.preventDefault();
      const newChars = [...chars];
      newChars[index] = "";
      onChange(newChars.join("").trimEnd());
    }
  };

  return (
    <div className="mt-3 p-3 border rounded bg-light">
      <div className="small text-secondary fw-semibold mb-2 d-flex align-items-center gap-1">
        <i className="bi bi-grid-3x3-gap-fill text-primary" />
        <span>Điền đáp án vào các ô vuông bên dưới (chỉ nhận số 0-9, dấu âm - và dấu phẩy ,):</span>
      </div>

      <div className="d-flex justify-content-center gap-2 my-3" role="group" aria-label={t("player.numberGrid")}>
        {chars.map((char, index) => {
          const isActive = index === activeIndex;
          return (
            <input
              key={index}
              ref={(el) => { inputRefs.current[index] = el; }}
              type="text"
              // Gõ bằng bàn phím của thiết bị (máy tính hoặc bàn phím điện thoại); bàn phím thường để gõ được cả dấu âm và dấu phẩy
              inputMode="text"
              autoComplete="off"
              readOnly={readOnly}
              aria-label={t("player.numberCell", { index: index + 1 })}
              className={`form-control text-center fw-bold fs-3 rounded-2 shadow-sm ${
                isActive ? "border-primary border-2 bg-white" : "border-secondary-subtle bg-white"
              }`}
              style={{
                width: "48px",
                height: "58px",
                caretColor: "transparent",
                color: "#1e293b",
                fontFamily: "monospace",
              }}
              value={char}
              onFocus={() => setActiveIndex(index)}
              onKeyDown={(e) => handleKeyDown(index, e)}
              onChange={(e) => {
                const val = e.target.value;
                const lastChar = val.slice(-1);
                if (lastChar) handleCharInput(index, lastChar);
              }}
              onPaste={onPaste}
            />
          );
        })}
      </div>

      {value && (
        <div className="text-center mt-2 small text-secondary">
          Đáp án đang nhập: <strong className="text-dark font-monospace fs-6">{value}</strong>
        </div>
      )}
    </div>
  );
}
