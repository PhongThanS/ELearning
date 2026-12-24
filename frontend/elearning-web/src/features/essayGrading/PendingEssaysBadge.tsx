import { Badge } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { adminApi } from "../../services/api";

/** Số bài tự luận chờ chấm trong phạm vi người đang xem (D-90), hiện cạnh mục menu. */
export function PendingEssaysBadge() {
  const { t } = useTranslation();
  const query = useQuery({
    queryKey: ["essay-grading", "pending-count"],
    queryFn: adminApi.essayGradingPendingCount,
    refetchInterval: 5 * 60 * 1000,
  });
  // Lỗi (kể cả khi còn số cũ) thì ẩn: không hiện số có thể đã sai
  if (query.isError || !query.data) {
    return null;
  }
  return (
    <Badge bg="danger" pill className="ms-auto" title={t("essayGrading.waiting", { count: query.data })}>
      {query.data}
    </Badge>
  );
}
