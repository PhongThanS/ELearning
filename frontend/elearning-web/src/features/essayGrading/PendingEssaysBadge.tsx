import { Badge } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { adminApi } from "../../services/api";
import { PENDING_COUNT_KEY, PENDING_REFRESH } from "./pendingCount";

/** Số bài tự luận chờ chấm của mọi lớp (D-92), hiện cạnh mục menu cho mọi người có quyền chấm. */
export function PendingEssaysBadge() {
  const { t } = useTranslation();
  const query = useQuery({
    queryKey: PENDING_COUNT_KEY,
    queryFn: adminApi.essayGradingPendingCount,
    ...PENDING_REFRESH,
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
