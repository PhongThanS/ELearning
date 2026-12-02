import { useState } from "react";
import { Alert, Badge, Button, Form, Modal, Spinner, Table } from "react-bootstrap";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { examsApi } from "../../services/api";
import { useToast } from "../../components/common/toast";
import { ErrorAlert } from "../../components/common/Feedback";
import { describeError } from "../../utils/errors";
import { examStatusVariant } from "../../constants/ui";

/**
 * Xóa nhiều đề thi (D-54). Kiểm tra từng đề trước khi xóa:
 * - có học sinh đang thi → phải bắt nộp bài (đóng đề và buộc nộp) mới xóa được;
 * - đã có học sinh làm → cảnh báo kết quả của học sinh sẽ bị xóa hết, phải tích xác nhận.
 */
export function BulkDeleteExamsModal({
  examIds,
  show,
  onHide,
  onDeleted,
}: {
  examIds: string[];
  show: boolean;
  onHide: () => void;
  onDeleted: () => void;
}) {
  return (
    <Modal show={show} onHide={onHide} size="lg" centered scrollable>
      {show && <Body examIds={examIds} onHide={onHide} onDeleted={onDeleted} />}
    </Modal>
  );
}

function Body({ examIds, onHide, onDeleted }: { examIds: string[]; onHide: () => void; onDeleted: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [confirmed, setConfirmed] = useState(false);
  const check = useQuery({
    queryKey: ["exam-delete-check", examIds],
    queryFn: () => examsApi.deleteCheck(examIds),
    gcTime: 0,
  });

  const exams = check.data ?? [];
  const active = exams.filter((e) => e.activeAttemptCount > 0);
  const withAttempts = exams.filter((e) => e.attemptCount > 0);
  const totalAttempts = withAttempts.reduce((sum, e) => sum + e.attemptCount, 0);
  const totalStudents = withAttempts.reduce((sum, e) => sum + e.studentCount, 0);

  // Bắt nộp bài: đóng đề và buộc nộp mọi lượt đang làm (chức năng "Đóng đề" có sẵn)
  const forceSubmit = useMutation({
    mutationFn: async () => {
      for (const e of active) {
        await examsApi.close(e.id, true);
      }
    },
    onSuccess: () => {
      toast.success(`Đã đóng đề và buộc nộp bài ở ${active.length} đề.`);
      void queryClient.invalidateQueries({ queryKey: ["exams"] });
      void check.refetch();
    },
    onError: (e) => {
      toast.error(e);
      void check.refetch();
    },
  });

  const remove = useMutation({
    mutationFn: () => examsApi.bulkDelete(examIds, withAttempts.length > 0),
    onSuccess: (result) => {
      toast.success(
        result.deletedAttempts > 0
          ? `Đã xóa ${result.deleted} đề thi và ${result.deletedAttempts} lượt thi của học sinh.`
          : `Đã xóa ${result.deleted} đề thi.`,
      );
      void queryClient.invalidateQueries({ queryKey: ["exams"] });
      onDeleted();
    },
    onError: () => void check.refetch(),
  });

  const canDelete = check.isSuccess && exams.length > 0 && active.length === 0 && (withAttempts.length === 0 || confirmed);

  return (
    <>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          <i className="bi bi-trash me-2 text-danger" aria-hidden="true" />
          Xóa {examIds.length} đề thi
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        {check.isLoading ? (
          <div className="text-center py-4">
            <Spinner size="sm" className="me-2" />
            Đang kiểm tra các đề thi…
          </div>
        ) : check.error ? (
          <ErrorAlert error={check.error} onRetry={() => void check.refetch()} />
        ) : (
          <>
            {active.length > 0 && (
              <Alert variant="danger">
                <div className="fw-semibold mb-1">
                  <i className="bi bi-exclamation-octagon me-1" aria-hidden="true" />
                  Có học sinh đang làm bài ở {active.length} đề. Phải bắt nộp bài mới xóa được.
                </div>
                <div className="small mb-2">
                  Bấm “Buộc nộp bài” để <strong>đóng các đề này</strong> và nộp ngay bài của học sinh đang làm (bài được chấm với các câu đã
                  làm). Sau đó mới xóa được.
                </div>
                <Button size="sm" variant="danger" disabled={forceSubmit.isPending} onClick={() => forceSubmit.mutate()}>
                  {forceSubmit.isPending ? "Đang buộc nộp…" : `Buộc nộp bài ở ${active.length} đề`}
                </Button>
              </Alert>
            )}
            {active.length === 0 && withAttempts.length > 0 && (
              <Alert variant="warning">
                <div className="fw-semibold mb-1">
                  <i className="bi bi-exclamation-triangle me-1" aria-hidden="true" />
                  {withAttempts.length} đề thi đã có học sinh làm ({totalStudents} học sinh, {totalAttempts} lượt thi).
                </div>
                <div className="small mb-2">Nếu xóa, toàn bộ kết quả của học sinh ở các đề đó cũng bị xóa hết và không khôi phục được.</div>
                <Form.Check
                  id="bulk-delete-confirm"
                  label="Tôi hiểu, xóa cả kết quả của học sinh"
                  checked={confirmed}
                  onChange={(e) => setConfirmed(e.target.checked)}
                />
              </Alert>
            )}
            {active.length === 0 && withAttempts.length === 0 && exams.length > 0 && (
              <Alert variant="info" className="py-2">
                Chưa có học sinh nào làm các đề này. Xóa đề không ảnh hưởng tới kết quả của ai.
              </Alert>
            )}

            <Table size="sm" bordered className="small align-middle mb-0">
              <thead className="table-light">
                <tr>
                  <th>Đề thi</th>
                  <th className="text-center">Trạng thái</th>
                  <th className="text-center">Học sinh đã làm</th>
                  <th className="text-center">Đang thi</th>
                </tr>
              </thead>
              <tbody>
                {exams.map((e) => (
                  <tr key={e.id} className={e.activeAttemptCount > 0 ? "table-danger" : e.attemptCount > 0 ? "table-warning" : undefined}>
                    <td>
                      <div className="fw-semibold">{e.name}</div>
                      <div className="text-secondary font-monospace">{e.code}</div>
                    </td>
                    <td className="text-center">
                      <Badge bg={examStatusVariant[e.status]}>{t(`enums.examStatus.${e.status}`)}</Badge>
                    </td>
                    <td className="text-center">
                      {e.attemptCount > 0 ? `${e.studentCount} HS (${e.attemptCount} lượt)` : <span className="text-secondary">Chưa có</span>}
                    </td>
                    <td className="text-center">
                      {e.activeAttemptCount > 0 ? <strong className="text-danger">{e.activeAttemptCount} lượt</strong> : "—"}
                    </td>
                  </tr>
                ))}
              </tbody>
            </Table>
            {exams.length < examIds.length && (
              <div className="small text-secondary mt-2">{examIds.length - exams.length} đề không còn tồn tại (đã bị xóa trước đó).</div>
            )}
            {remove.error && (
              <Alert variant="danger" className="mt-3 mb-0">
                {describeError(remove.error)}
              </Alert>
            )}
          </>
        )}
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>
          {t("common.cancel")}
        </Button>
        <Button variant="danger" disabled={!canDelete || remove.isPending} onClick={() => remove.mutate()}>
          {remove.isPending ? "Đang xóa…" : `Xóa ${exams.length} đề`}
        </Button>
      </Modal.Footer>
    </>
  );
}
