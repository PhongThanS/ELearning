import { Form } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { examsApi } from "../../services/api";
import { useToast } from "../../components/common/toast";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import type { ExamDetail, ReviewPolicy } from "../../types/api";

const policies: ReviewPolicy[] = ["NEVER", "AFTER_SUBMIT", "AFTER_EXAM_END", "AFTER_LAST_ATTEMPT"];

/** Quyền xem lại bài và đáp án riêng cho từng lớp được gán đề (D-65). Không có lớp nào thì không hiện. */
export function ClassReviewPolicies({ exam }: { exam: ExamDetail }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const assignments = useQuery({ queryKey: ["assignments", exam.id], queryFn: () => examsApi.assignments(exam.id) });
  const save = useMutation({
    mutationFn: (next: { classroomId: string; code: string; policy: ReviewPolicy | null }) =>
      examsApi.setClassroomReviewPolicy(exam.id, next.classroomId, next.policy),
    onSuccess: (data, next) => {
      queryClient.setQueryData(["assignments", exam.id], data);
      toast.success(t("classReview.saved", { code: next.code }));
    },
    onError: (e) => toast.error(e),
  });

  const classrooms = assignments.data?.classrooms ?? [];
  if (classrooms.length === 0) {
    return null;
  }

  const inheritLabel = exam.publishedReviewPolicy
    ? t("classReview.inheritNamed", { policy: t(`enums.reviewPolicy.${exam.publishedReviewPolicy}`) })
    : t("classReview.inherit");

  return (
    <div className="mt-3">
      <h3 className="h6 mb-1">{t("classReview.title")}</h3>
      <p className="small text-secondary mb-2">{t("classReview.hint")}</p>
      {classrooms.map((c) => (
        <div key={c.id} className="mb-2">
          <div className="d-flex align-items-center gap-2">
            <span className="small flex-grow-1 text-break">{c.code} — {c.name}</span>
            <Form.Select
              size="sm"
              className="w-auto"
              aria-label={t("classReview.select", { code: c.code })}
              disabled={!hasPermission(Permissions.ExamUpdate) || save.isPending}
              value={c.reviewPolicy ?? ""}
              onChange={(e) => save.mutate({ classroomId: c.id, code: c.code, policy: (e.target.value || null) as ReviewPolicy | null })}
            >
              <option value="">{inheritLabel}</option>
              {policies.map((p) => (
                <option key={p} value={p}>{t(`enums.reviewPolicy.${p}`)}</option>
              ))}
            </Form.Select>
          </div>
          {c.reviewPolicy === "AFTER_SUBMIT" && exam.maxAttempts > 1 && exam.kind !== "PRACTICE" && (
            <div className="small text-warning-emphasis">{t("classReview.retakeWarning")}</div>
          )}
          {c.reviewPolicy === "AFTER_EXAM_END" && !exam.endAt && (
            <div className="small text-warning-emphasis">{t("classReview.noEndWarning")}</div>
          )}
        </div>
      ))}
    </div>
  );
}
