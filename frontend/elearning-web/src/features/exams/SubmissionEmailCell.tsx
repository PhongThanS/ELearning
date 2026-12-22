import { Badge, Button } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useToast } from "../../components/common/toast";
import { Permissions } from "../../constants/permissions";
import { adminApi } from "../../services/api";
import type { AdminAttemptRow, SubmissionEmailStatus } from "../../types/api";
import { useAuth } from "../auth/useAuth";

const VARIANT: Record<SubmissionEmailStatus, string> = { PENDING: "info", SENDING: "info", SENT: "success", FAILED: "danger", SKIPPED: "secondary" };

/** Trạng thái email bài nộp gửi giáo viên chủ nhiệm và nút "Gửi lại" (D-80). */
export function SubmissionEmailCell({ attempt }: { attempt: Pick<AdminAttemptRow, "attemptId" | "status" | "emailStatus" | "emailErrorCode"> }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const resend = useMutation({
    mutationFn: () => adminApi.resendSubmissionEmail(attempt.attemptId),
    onSuccess: (r) => {
      toast.success(t("submissionEmail.queued", { count: r.queuedCount }));
      void queryClient.invalidateQueries({ queryKey: ["attempts"] });
    },
    onError: (e) => toast.error(e),
  });
  const status = attempt.emailStatus;
  if (!status) {
    return <>—</>;
  }
  const canResend = (status === "FAILED" || status === "SKIPPED") && attempt.status !== "CANCELLED" && hasPermission(Permissions.AttemptGrade);
  const reason = attempt.emailErrorCode && status !== "SENT" ? t(`submissionEmail.reason.${attempt.emailErrorCode}`, { defaultValue: attempt.emailErrorCode }) : undefined;
  return (
    <div className="d-flex flex-wrap align-items-center gap-1">
      <Badge bg={VARIANT[status]}>{t(`submissionEmail.status.${status}`)}</Badge>
      {canResend && (
        <Button size="sm" variant="link" className="p-0" disabled={resend.isPending} onClick={() => resend.mutate()}>
          {t("submissionEmail.resend")}
        </Button>
      )}
      {reason && <div className="small text-secondary w-100">{reason}</div>}
    </div>
  );
}
