import { Badge, Button, Modal } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { adminApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { AnswerImageGallery } from "../../components/common/AnswerImageGallery";
import { MarkdownView } from "../../components/common/MarkdownView";
import { MediaUrls } from "../../components/common/MediaUrls";
import { formatDateTime, formatDuration, formatNumber, formatScore } from "../../utils/format";
import type { AdminAnswer, AdminAttemptDetail } from "../../types/api";
import { answerState, correctAnswerText, formatQuestionTime, studentAnswerText, type AnswerState } from "./answerText";
import "./examPages.css";

/** Hộp "Bài làm của …" mở từ bảng học sinh × câu. Số câu là số gốc trong phiên bản nên trùng với cột của bảng. */
export function AttemptAnswersModal({ attempt, onHide }: { attempt: { attemptId: string; name: string } | null; onHide: () => void }) {
  return (
    <Modal show={attempt !== null} onHide={onHide} size="lg" scrollable contentClassName="sw-modal">
      {attempt && <AttemptAnswers key={attempt.attemptId} {...attempt} onHide={onHide} />}
    </Modal>
  );
}

function AttemptAnswers({ attemptId, name, onHide }: { attemptId: string; name: string; onHide: () => void }) {
  const { t } = useTranslation();
  const query = useQuery({ queryKey: ["admin-attempt", attemptId], queryFn: () => adminApi.attempt(attemptId) });
  return (
    <>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          {query.data ? t("resultMatrix.attemptTitle", { name, code: query.data.examCode }) : name}
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        {query.error ? <ErrorAlert error={query.error} onRetry={() => void query.refetch()} /> : query.data ? <Answers attempt={query.data} /> : <Loading />}
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>{t("common.close")}</Button>
      </Modal.Footer>
    </>
  );
}

function Answers({ attempt: a }: { attempt: AdminAttemptDetail }) {
  const { t } = useTranslation();
  const answers = [...a.answers].sort((x, y) => x.questionOrder - y.questionOrder);
  const count = (state: AnswerState) => answers.filter((q) => answerState(q) === state).length;
  const seconds = a.submittedAt ? Math.max(0, Math.round((Date.parse(a.submittedAt) - Date.parse(a.startedAt)) / 1000)) : null;
  const stateLabel: Record<AnswerState, { className: string; text: string }> = {
    ok: { className: "sm-ok", text: `✓ ${t("resultMatrix.correct")}` },
    no: { className: "sm-no", text: `✗ ${t("resultMatrix.wrong")}` },
    blank: { className: "sm-bl", text: `– ${t("resultMatrix.blank")}` },
    essay: { className: "sm-bl", text: t("resultMatrix.essay") },
  };
  // Tự luận của đề chấm tay (D-80): điểm giáo viên cho, hoặc chờ chấm
  const essayLabel = (q: AdminAnswer) =>
    !(q.maxScore > 0) || (!q.isAnswered && !q.isVoided) ? stateLabel.essay.text
    : q.manualScore == null && !q.isVoided ? t("resultMatrix.essayPending")
    : t("resultMatrix.essayScore", { score: formatNumber(q.score ?? 0) });
  return (
    <MediaUrls value={a.media}>
      <div className="sw-sum">
        <div>{t("resultMatrix.score")}<b>{formatScore(a.totalScore, a.maxScore)}</b></div>
        <div>{t("resultMatrix.correct")}<b className="text-success">{count("ok")}</b></div>
        <div>{t("resultMatrix.wrong")}<b className="text-danger">{count("no")}</b></div>
        <div>{t("resultMatrix.blank")}<b className="text-secondary">{count("blank")}</b></div>
        <div>{t("resultMatrix.duration")}<b>{formatDuration(seconds)}</b></div>
        <div>{t("resultMatrix.submittedAt")}<b>{formatDateTime(a.submittedAt)}</b></div>
      </div>
      {answers.map((q) => {
        const state = answerState(q);
        const correct = correctAnswerText(q);
        const text = studentAnswerText(q);
        const imageCount = q.images?.length ?? 0;
        return (
          <article key={q.attemptQuestionId} className={`sw-q ${state}`} aria-label={t("resultMatrix.question", { order: q.questionOrder })}>
            <div className="hd">
              <b>{t("resultMatrix.question", { order: q.questionOrder })}</b>
              <Badge bg="light" text="dark">{t(`enums.questionType.${q.type}`)}</Badge>
              {q.isVoided && <Badge bg="danger">{t("answerEdit.voided")}</Badge>}
              <span className={`ms-auto ${stateLabel[state].className}`}>{state === "essay" ? essayLabel(q) : stateLabel[state].text}</span>
            </div>
            <div className="ct"><MarkdownView content={q.content} /></div>
            <div className="an">
              <span className="me">{t("resultMatrix.answer")}: <b>{text ?? (imageCount > 0 ? t("resultMatrix.imageCount", { count: imageCount }) : `(${t("resultMatrix.blank").toLowerCase()})`)}</b></span>
              {correct !== null && <span>{t("resultMatrix.correctAnswer")}: <b>{correct}</b></span>}
              <span>
                {t("resultMatrix.questionTime")}:{" "}
                <b>{q.timeSpentSeconds ? formatQuestionTime(q.timeSpentSeconds) : `-- (${t("resultMatrix.notSeen")})`}</b>
              </span>
            </div>
            <AnswerImageGallery images={q.images} />
          </article>
        );
      })}
    </MediaUrls>
  );
}
