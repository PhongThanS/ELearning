import { useState } from "react";
import { Badge, Button, Card, Col, Form, Row } from "react-bootstrap";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { adminApi } from "../../services/api";
import { AnswerImageGallery } from "../../components/common/AnswerImageGallery";
import { useBackState } from "../../components/common/BackLink";
import { MarkdownView } from "../../components/common/MarkdownView";
import { TheoryBasisBox } from "../../components/common/TheoryBasisBox";
import { useToast } from "../../components/common/toast";
import { Permissions } from "../../constants/permissions";
import { formatDateTime, formatNumber } from "../../utils/format";
import { parseTwoDecimals } from "../../utils/score";
import { useAuth } from "../auth/useAuth";
import type { ManualGradingItem } from "../../types/api";

/**
 * Một câu tự luận của một lượt thi: đề, bài làm, ô điểm và nhận xét. Dùng ở tab "Chấm tự luận" trong trang đề và ở trang
 * Chấm tự luận (D-90). `hideStudent`: trang đã ghi tên học sinh ở đầu.
 */
export function GradeCard({ examId, item, hideStudent = false }: { examId: string; item: ManualGradingItem; hideStudent?: boolean }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const back = useBackState(t("manualGrading.tab"));
  const [score, setScore] = useState(item.manualScore == null ? "" : String(item.manualScore));
  const [comment, setComment] = useState(item.manualComment ?? "");
  // Từ 0 đến điểm tối đa, tối đa 2 chữ số thập phân (D-82)
  const value = parseTwoDecimals(score);
  const valid = value !== null && value <= item.maxScore;
  const scoreId = `score-${item.attemptQuestionId}`;
  const commentId = `comment-${item.attemptQuestionId}`;

  const save = useMutation({
    mutationFn: (graded: number) => adminApi.manualGrade(item.attemptId, item.attemptQuestionId, graded, comment.trim() || null),
    onSuccess: (r) => {
      toast.success(
        r.pendingManualCount > 0
          ? `Đã lưu. Lượt thi còn ${r.pendingManualCount} câu tự luận chờ chấm.`
          : `Đã lưu. Tổng điểm lượt thi: ${formatNumber(r.totalScore)} / ${formatNumber(r.maxScore)}.`,
      );
      void queryClient.invalidateQueries({ queryKey: ["manual-grading", examId] });
      // Số đỏ trên menu, trang tổng và danh sách học sinh (D-90)
      void queryClient.invalidateQueries({ queryKey: ["essay-grading"] });
      void queryClient.invalidateQueries({ queryKey: ["results", examId] });
      void queryClient.invalidateQueries({ queryKey: ["attempts", examId] });
    },
    onError: (e) => toast.error(e),
  });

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
          {item.manualScore != null ? (
            <Badge bg="success">
              Đã chấm {formatNumber(item.manualScore)} / {formatNumber(item.maxScore)} · {formatDateTime(item.manualGradedAt)}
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
        <Form
          onSubmit={(e) => {
            e.preventDefault();
            if (value !== null && valid) save.mutate(value);
          }}
        >
          <Row className="g-2 align-items-start">
            <Col sm={3}>
              <Form.Label htmlFor={scoreId} className="small mb-0">Điểm (tối đa {formatNumber(item.maxScore)})</Form.Label>
              <Form.Control id={scoreId} size="sm" inputMode="decimal" value={score} isInvalid={score !== "" && !valid}
                onChange={(e) => setScore(e.target.value)} />
              <Form.Control.Feedback type="invalid">{t("manualGrading.scoreRange", { max: formatNumber(item.maxScore) })}</Form.Control.Feedback>
            </Col>
            <Col sm={7}>
              <Form.Label htmlFor={commentId} className="small mb-0">Nhận xét (học viên thấy khi được xem lại bài)</Form.Label>
              <Form.Control id={commentId} as="textarea" rows={2} size="sm" maxLength={2000} value={comment}
                onChange={(e) => setComment(e.target.value)} />
            </Col>
            <Col sm={2} className="d-grid">
              <Form.Label className="small mb-0 invisible">Lưu</Form.Label>
              <Button type="submit" size="sm" disabled={!valid || save.isPending}>Lưu điểm</Button>
            </Col>
          </Row>
        </Form>
      </Card.Body>
    </Card>
  );
}
