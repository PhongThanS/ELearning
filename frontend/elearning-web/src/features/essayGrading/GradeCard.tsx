import { Alert, Badge, Button, Card, Col, Form, Row, Spinner } from "react-bootstrap";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { AnswerImageGallery } from "../../components/common/AnswerImageGallery";
import { useBackState } from "../../components/common/BackLink";
import { MarkdownView } from "../../components/common/MarkdownView";
import { TheoryBasisBox } from "../../components/common/TheoryBasisBox";
import { Permissions } from "../../constants/permissions";
import { BUSINESS_TIME_ZONE, formatDateTime, formatNumber } from "../../utils/format";
import { useAuth } from "../auth/useAuth";
import type { ManualGradingItem } from "../../types/api";
import { gradeValue } from "./gradeDrafts";
import { useGradeAutosave } from "./useGradeAutosave";

/**
 * Một câu tự luận của một lượt thi: đề, bài làm, ô điểm và nhận xét. Dùng ở tab "Chấm tự luận" trong trang đề và ở trang
 * Chấm tự luận (D-90). Điểm và nhận xét tự lưu, không có nút Lưu (D-96). `hideStudent`: trang đã ghi tên học sinh ở đầu.
 */
export function GradeCard({ examId, item, hideStudent = false }: { examId: string; item: ManualGradingItem; hideStudent?: boolean }) {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const back = useBackState(t("manualGrading.tab"));
  const autosave = useGradeAutosave(examId, item);
  const { text, grade } = autosave;
  const invalid = text.score.trim() !== "" && gradeValue(text.score, item.maxScore) === null;
  const scoreId = `score-${item.attemptQuestionId}`;
  const commentId = `comment-${item.attemptQuestionId}`;

  return (
    <Card className="mb-3">
      <Card.Body>
        <div className="d-flex justify-content-between flex-wrap gap-2 mb-2">
          <div className="small">
            {!hideStudent && (
              <>
                <strong>{item.userName}</strong> — {item.fullName} ·{" "}
              </>
            )}
            lượt #{item.attemptNumber} · câu {item.questionOrder} · nộp {formatDateTime(item.submittedAt)}{" "}
            {/* Trang chi tiết cần quyền xem lượt thi; giáo viên chỉ có quyền chấm thì không thấy */}
            {hasPermission(Permissions.AttemptView) && (
              <Link to={`/admin/attempts/${item.attemptId}`} state={back}>chi tiết lượt thi</Link>
            )}
          </div>
          {grade.manualScore != null ? (
            <Badge bg="success">
              Đã chấm {formatNumber(grade.manualScore)} / {formatNumber(item.maxScore)} · {formatDateTime(grade.manualGradedAt)}
            </Badge>
          ) : (
            <Badge bg="warning" text="dark">Chờ chấm</Badge>
          )}
        </div>
        <MarkdownView content={item.content} format={item.contentFormat} media={item.media} />
        <TheoryBasisBox content={item.theoryBasis} media={item.media} className="mb-2" />
        {item.explanation && (
          <details className="small mb-2">
            <summary>Đáp án mẫu / hướng dẫn chấm</summary>
            <MarkdownView content={item.explanation} media={item.media} />
          </details>
        )}
        {item.answerText && <div className="border rounded p-2 mb-2 bg-body-tertiary" style={{ whiteSpace: "pre-wrap" }}>{item.answerText}</div>}
        <div className="mb-2">
          <AnswerImageGallery images={item.images} />
        </div>
        {!!item.gradedImages?.length && (
          <section className="mb-2" aria-label={t("answerImages.graded")}>
            <div className="small fw-semibold">{t("answerImages.graded")}</div>
            <AnswerImageGallery images={item.gradedImages} />
          </section>
        )}
        <Form
          onSubmit={(e) => {
            e.preventDefault();
            autosave.flush();
          }}
        >
          <Row className="g-2 align-items-start">
            <Col sm={3}>
              <Form.Label htmlFor={scoreId} className="small mb-0">Điểm (tối đa {formatNumber(item.maxScore)})</Form.Label>
              <Form.Control id={scoreId} size="sm" inputMode="decimal" value={text.score} isInvalid={invalid}
                onChange={(e) => autosave.setScore(e.target.value)} onBlur={autosave.flush} />
              <Form.Control.Feedback type="invalid">{t("manualGrading.scoreRange", { max: formatNumber(item.maxScore) })}</Form.Control.Feedback>
            </Col>
            <Col sm={9}>
              <Form.Label htmlFor={commentId} className="small mb-0">Nhận xét (học viên thấy khi được xem lại bài)</Form.Label>
              <Form.Control id={commentId} as="textarea" rows={2} size="sm" maxLength={2000} value={text.comment}
                onChange={(e) => autosave.setComment(e.target.value)} onBlur={autosave.flush} />
            </Col>
          </Row>
        </Form>
        <GradeSaveStatus autosave={autosave} maxScore={item.maxScore} />
      </Card.Body>
    </Card>
  );
}

const savedTime = new Intl.DateTimeFormat("vi-VN", { hour: "2-digit", minute: "2-digit", second: "2-digit", timeZone: BUSINESS_TIME_ZONE });

function GradeSaveStatus({ autosave, maxScore }: { autosave: ReturnType<typeof useGradeAutosave>; maxScore: number }) {
  const { t } = useTranslation();
  const { draft, text, grade } = autosave;

  if (draft?.status === "conflict") {
    const { current } = draft;
    return (
      <Alert variant="warning" className="small mt-2 mb-0 py-2">
        <div>{t("manualGrading.conflict")}</div>
        {current && (
          <div>
            {t("manualGrading.conflictCurrent", { score: formatNumber(current.manualScore), max: formatNumber(maxScore), time: formatDateTime(current.manualGradedAt) })}
            {current.manualComment && <span style={{ whiteSpace: "pre-wrap" }}> {t("manualGrading.conflictComment", { comment: current.manualComment })}</span>}
          </div>
        )}
        <div className="d-flex flex-wrap gap-2 mt-2">
          {current ? (
            <>
              <Button size="sm" variant="outline-secondary" onClick={autosave.discard}>{t("manualGrading.useCurrent")}</Button>
              <Button size="sm" variant="outline-danger" disabled={gradeValue(text.score, maxScore) === null} onClick={autosave.overwrite}>
                {t("manualGrading.overwrite")}
              </Button>
            </>
          ) : (
            <Button size="sm" variant="outline-secondary" onClick={autosave.loadCurrent}>{t("manualGrading.loadCurrent")}</Button>
          )}
        </div>
      </Alert>
    );
  }
  if (draft?.status === "error") {
    return (
      <div className="d-flex flex-wrap align-items-center gap-2 small mt-1">
        <span className="text-danger" role="status">
          <i className="bi bi-exclamation-circle me-1" aria-hidden="true" />
          {t("manualGrading.saveFailed", { reason: draft.error })}
        </span>
        <Button size="sm" variant="outline-danger" className="py-0" onClick={autosave.retry}>{t("common.retry")}</Button>
        <Button size="sm" variant="outline-secondary" className="py-0" onClick={autosave.discard}>{t("manualGrading.discard")}</Button>
      </div>
    );
  }
  if (draft?.status === "saving") {
    return (
      <div className="small text-secondary mt-1" role="status">
        <Spinner size="sm" className="me-1" style={{ width: 10, height: 10 }} aria-hidden="true" />
        {t("manualGrading.saving")}
      </div>
    );
  }
  if (draft?.dirty) {
    const blocked = gradeValue(text.score, maxScore) === null;
    const key = !blocked ? "waitingSave" : text.score.trim() !== "" ? "notSavedInvalid" : grade.manualScore == null ? "needScore" : "scoreRequired";
    return <div className={`small mt-1 ${blocked ? "text-danger" : "text-secondary"}`} role="status">{t(`manualGrading.${key}`)}</div>;
  }
  if (draft?.status === "saved" && draft.result && draft.savedAt) {
    const { pendingManualCount, totalScore, maxScore: total } = draft.result;
    return (
      <div className="small text-secondary mt-1" role="status">
        <i className="bi bi-check2 me-1 text-success" aria-hidden="true" />
        {t("manualGrading.savedAt", { time: savedTime.format(draft.savedAt) })} ·{" "}
        {pendingManualCount > 0
          ? t("manualGrading.attemptPending", { count: pendingManualCount })
          : t("manualGrading.attemptTotal", { score: formatNumber(totalScore), max: formatNumber(total) })}
      </div>
    );
  }
  return <div className="small text-secondary mt-1">{t("manualGrading.autosaveHint")}</div>;
}
