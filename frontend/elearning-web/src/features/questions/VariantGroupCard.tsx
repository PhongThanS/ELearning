import { useState } from "react";
import { Badge, Button, Card } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { MarkdownView } from "../../components/common/MarkdownView";
import { useToast } from "../../components/common/toast";
import { similarPairsApi } from "../../services/api";
import type { QuestionDetail } from "../../types/api";
import { markdownExcerpt } from "../../utils/format";

/** Nhóm biến thể của câu đang sửa (D-105). Bỏ khỏi nhóm không đổi rowVersion nên phần đang soạn vẫn lưu được. */
export function VariantGroupCard({ question, canUpdate }: { question: QuestionDetail; canUpdate: boolean }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [confirming, setConfirming] = useState(false);
  const group = useQuery({ queryKey: ["variant-group", question.variantGroupId, question.id], queryFn: () => similarPairsApi.groupOf(question.id) });
  const others = group.data?.questions.filter((q) => q.id !== question.id) ?? [];

  const leave = useMutation({
    mutationFn: () => similarPairsApi.leaveGroup(question.id),
    onSuccess: () => {
      setConfirming(false);
      toast.success(t("variantGroup.left"));
      // Chỉ sửa phần nhóm trong cache: tải lại cả câu có thể lấy rowVersion do người khác vừa lưu, làm mất cảnh báo 409
      queryClient.setQueryData<QuestionDetail>(["question", question.id], (q) => q && { ...q, variantGroupId: null, variantGroupSize: null });
      ["variant-group", "similar-pairs", "version"].forEach((key) => void queryClient.invalidateQueries({ queryKey: [key] }));
      others.forEach((q) => void queryClient.invalidateQueries({ queryKey: ["question", q.id] }));
    },
    onError: (e) => {
      setConfirming(false);
      toast.error(e);
    },
  });

  return (
    <Card className="mb-3">
      <Card.Body>
        <div className="d-flex flex-wrap justify-content-between align-items-start gap-2">
          <h2 className="h6 mb-0">{t("variantGroup.title")}</h2>
          {canUpdate && (
            <Button size="sm" variant="outline-secondary" disabled={!group.data || leave.isPending} onClick={() => setConfirming(true)}>
              {t("variantGroup.leave")}
            </Button>
          )}
        </div>
        <p className="small text-secondary mb-2">{t("variantGroup.hint")}</p>
        {group.error ? (
          <ErrorAlert error={group.error} onRetry={() => void group.refetch()} />
        ) : !group.data ? (
          <Loading />
        ) : (
          <>
            <div className="small fw-semibold">{t("variantGroup.others", { value: others.length })}</div>
            <ul className="small mb-0 ps-3" style={{ maxHeight: 240, overflowY: "auto" }}>
              {others.map((q) => (
                <li key={q.id}>
                  {/* Tab mới để không mất phần đang soạn */}
                  <a href={`/admin/questions/${q.id}/edit`} target="_blank" rel="noopener">{q.code}</a>
                  {!q.isActive && <Badge bg="secondary" className="ms-1">{t("common.inactive")}</Badge>}{" "}
                  <MarkdownView content={markdownExcerpt(q.contentPreview)} inline />
                </li>
              ))}
            </ul>
          </>
        )}
      </Card.Body>
      <ConfirmDialog
        show={confirming}
        title={t("variantGroup.leaveTitle", { code: question.code })}
        body={`${t("variantGroup.leaveBody")}${others.length === 1 ? ` ${t("variantGroup.leaveDissolve")}` : ""}`}
        confirmText={t("variantGroup.leave")}
        busy={leave.isPending}
        onCancel={() => setConfirming(false)}
        onConfirm={() => confirming && leave.mutate()}
      />
    </Card>
  );
}
