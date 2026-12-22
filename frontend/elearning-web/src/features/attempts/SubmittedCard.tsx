import { Button, Card } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation } from "@tanstack/react-query";
import { useToast } from "../../components/common/toast";
import { studentApi } from "../../services/api";
import type { StudentResult } from "../../types/api";
import { formatDateTime, formatScore } from "../../utils/format";

/** Khối "Đã nộp bài" ở trang kết quả (D-80): điểm phần tự động chấm và file bài làm của chính học sinh (không có đáp án). */
export function SubmittedCard({ result }: { result: StudentResult }) {
  const { t } = useTranslation();
  const toast = useToast();
  const download = useMutation({ mutationFn: () => studentApi.submissionFile(result.attemptId), onError: (e) => toast.error(e) });
  return (
    <Card className="mb-3">
      <Card.Body className="d-flex flex-wrap align-items-center gap-3">
        <i className="bi bi-check-circle-fill text-success fs-3" aria-hidden="true" />
        <div className="flex-grow-1 min-w-0">
          <h2 className="h6 mb-1">{t("submission.title")}</h2>
          <div className="small text-secondary">
            {t("result.submittedAt")} {formatDateTime(result.submittedAt)}
          </div>
          {result.autoScore != null && (
            <div className="small">{t("submission.autoScore", { score: formatScore(result.autoScore, result.autoMaxScore ?? null) })}</div>
          )}
          {result.pendingManualGrading && <div className="small text-warning-emphasis">{t("submission.essayPending")}</div>}
        </div>
        <Button variant="outline-primary" size="sm" disabled={download.isPending} onClick={() => download.mutate()}>
          <i className="bi bi-download me-1" aria-hidden="true" />
          {t("submission.download")}
        </Button>
      </Card.Body>
    </Card>
  );
}
