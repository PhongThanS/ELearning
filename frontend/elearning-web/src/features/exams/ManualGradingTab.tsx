import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { adminApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { Pager } from "../../components/common/DataTable";
import { GradeCard } from "../essayGrading/GradeCard";
import { GradingStatusFilter } from "../essayGrading/GradingStatusFilter";
import type { GradingStatus } from "../../types/api";

/**
 * Chấm tay câu tự luận (docs/02-nghiep-vu.md mục 2.3). Mỗi thẻ là một bài làm của một học viên cho một câu;
 * lưu điểm thì server chấm lại cả lượt thi và cập nhật kết quả.
 */
export function ManualGradingTab({ examId }: { examId: string }) {
  const [status, setStatus] = useState<GradingStatus>("PENDING");
  const [page, setPage] = useState(1);
  const query = useQuery({
    queryKey: ["manual-grading", examId, status, page],
    queryFn: () => adminApi.manualGrading(examId, { status, page, pageSize: 10 }),
  });
  // Chấm xong câu cuối của trang cuối: lùi về trang còn bài, không báo nhầm là đã chấm hết
  if (query.data && page > Math.max(1, query.data.totalPages)) {
    setPage(Math.max(1, query.data.totalPages));
  }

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
      {query.data && query.data.totalPages > 1 && <Pager data={query.data} onPage={setPage} />}
    </>
  );
}
