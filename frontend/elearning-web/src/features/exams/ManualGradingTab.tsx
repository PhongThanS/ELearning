import { useState } from "react";
import { Button } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { adminApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { Pager } from "../../components/common/DataTable";
import { GradeCard } from "../essayGrading/GradeCard";
import { GradingStatusFilter } from "../essayGrading/GradingStatusFilter";
import type { GradingStatus } from "../../types/api";

/**
 * Chấm tay câu tự luận (docs/02-nghiep-vu.md mục 2.3). Mỗi thẻ là một bài làm của một học viên cho một câu;
 * lưu điểm thì server chấm lại cả lượt thi và cập nhật kết quả. Đang lọc "Chờ chấm", bài vừa chấm vẫn đứng yên cho tới khi
 * tải lại, đổi trang hoặc đổi bộ lọc, để thẻ đang gõ không biến mất hay nhảy chỗ (D-96).
 */
export function ManualGradingTab({ examId }: { examId: string }) {
  const { t } = useTranslation();
  const [status, setStatus] = useState<GradingStatus>("PENDING");
  const [page, setPage] = useState(1);
  const query = useQuery({
    queryKey: ["manual-grading", examId, status, page],
    queryFn: () => adminApi.manualGrading(examId, { status, page, pageSize: 10 }),
    refetchOnReconnect: false,
  });
  // Chấm xong câu cuối của trang cuối: lùi về trang còn bài, không báo nhầm là đã chấm hết
  if (query.data && page > Math.max(1, query.data.totalPages)) {
    setPage(Math.max(1, query.data.totalPages));
  }

  const gradedHere = status === "PENDING" ? (query.data?.items.filter((i) => i.manualScore !== null).length ?? 0) : 0;
  /** Bài vừa chấm đã rời danh sách trên server nên các trang sau dồn lên tối đa một trang: lùi một trang để không sót bài. */
  const openPage = (next: number) => {
    const target = gradedHere > 0 && next > page ? next - 1 : next;
    if (target === page) void query.refetch();
    else setPage(target);
  };

  return (
    <>
      <GradingStatusFilter
        value={status}
        onChange={(value) => {
          setStatus(value);
          setPage(1);
        }}
      />
      {query.error && <ErrorAlert error={query.error} />}
      {query.isLoading && <Loading />}
      {query.data && query.data.items.length === 0 && (
        <p className="text-secondary">{status === "PENDING" ? "Không còn bài tự luận nào chờ chấm." : "Không có bài nào."}</p>
      )}
      {query.data?.items.map((item) => (
        <GradeCard key={item.attemptQuestionId} examId={examId} item={item} />
      ))}
      {gradedHere > 0 && (
        <div className="d-flex flex-wrap align-items-center gap-2 small text-secondary mb-2">
          {t("manualGrading.gradedHere", { count: gradedHere })}
          <Button size="sm" variant="outline-primary" onClick={() => void query.refetch()}>{t("manualGrading.reloadPending")}</Button>
        </div>
      )}
      {query.data && query.data.totalPages > 1 && <Pager data={query.data} onPage={openPage} />}
    </>
  );
}
