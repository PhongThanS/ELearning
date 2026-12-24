import { useState } from "react";
import { Form } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { adminApi } from "../../services/api";
import { toApiError } from "../../services/apiClient";
import { ConfirmDialog } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import type { AdminAttemptDetail } from "../../types/api";

export type AttemptAction = "extend" | "force" | "cancel";

/** Ba thao tác quản lý lượt thi (gia hạn, buộc nộp, hủy), đều bắt buộc lý do. Dùng ở tab Lượt thi và trang chi tiết lượt. */
export function AttemptActionDialogs({ attemptId, action, onClose }: { attemptId: string; action: AttemptAction | null; onClose: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [minutes, setMinutes] = useState(10);
  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ["attempts"] });
    void queryClient.invalidateQueries({ queryKey: ["results"] });
    void queryClient.invalidateQueries({ queryKey: ["result-matrix"] });
    void queryClient.invalidateQueries({ queryKey: ["assignments"] });
    // Hủy / buộc nộp làm đổi số bài chờ chấm tự luận: số đỏ trên menu và các trang chấm (D-90)
    void queryClient.invalidateQueries({ queryKey: ["essay-grading"] });
    void queryClient.invalidateQueries({ queryKey: ["manual-grading"] });
  };
  const run = useMutation({
    mutationFn: (send: () => Promise<AdminAttemptDetail>) => send(),
    onSuccess: (data) => {
      queryClient.setQueryData(["admin-attempt", attemptId], data);
      refresh();
      toast.success(t("common.saved"));
      onClose();
    },
    onError: (e) => {
      toast.error(e);
      // Nhập sai (vd. số phút): để hộp thoại mở cho người dùng sửa
      if (toApiError(e).code === "VALIDATION_FAILED") return;
      // Còn lại thường do học viên vừa nộp: tải lại để thấy trạng thái mới
      void queryClient.invalidateQueries({ queryKey: ["admin-attempt", attemptId] });
      refresh();
      onClose();
    },
  });
  const common = { requireReason: true, busy: run.isPending, onCancel: onClose };

  return (
    <>
      <ConfirmDialog {...common} show={action === "extend"} title="Gia hạn lượt thi" onConfirm={(reason) => run.mutate(() => adminApi.extend(attemptId, minutes, reason))}>
        <Form.Group controlId="extend-minutes">
          <Form.Label>Số phút (1–240)</Form.Label>
          <Form.Control type="number" min={1} max={240} value={minutes} onChange={(e) => setMinutes(Number(e.target.value))} />
        </Form.Group>
      </ConfirmDialog>
      <ConfirmDialog
        {...common}
        show={action === "force"}
        title="Buộc nộp bài"
        body="Lượt thi sẽ được nộp và chấm ngay với các câu trả lời hiện có."
        variant="warning"
        onConfirm={(reason) => run.mutate(() => adminApi.forceSubmit(attemptId, reason))}
      />
      <ConfirmDialog
        {...common}
        show={action === "cancel"}
        title="Hủy lượt thi"
        body="Lượt bị hủy không tính vào số lượt đã dùng (học viên được thi lại) và bị loại khỏi điểm chính thức."
        variant="danger"
        onConfirm={(reason) => run.mutate(() => adminApi.cancel(attemptId, reason))}
      />
    </>
  );
}
