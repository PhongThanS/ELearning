import { useState } from "react";
import { Button, ListGroup, Modal, Spinner } from "react-bootstrap";
import { useNavigate } from "react-router";
import { useQueryClient } from "@tanstack/react-query";
import { videosApi } from "../../services/api";
import { ConfirmDialog } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import type { VideoLesson, VideoPractice } from "../../types/api";

/**
 * Nút "Luyện đề" của học viên ở video có đề luyện (D-38). Bấm: đề tự thêm vào danh sách bài tập rồi mở trang đề.
 * Video có nhiều đề (D-66) thì học viên chọn đề trước.
 * Đã làm đề này rồi thì hỏi có làm lại không; đồng ý thì kết quả cũ bị hủy (ẩn khỏi học viên) và làm lượt mới.
 */
export function PracticeButton({ video, size = "sm", variant = "warning", className, onReady, label = "Luyện đề" }: {
  video: VideoLesson;
  size?: "sm" | "lg";
  variant?: string;
  className?: string;
  /** Có thì đề sẵn sàng sẽ gọi hàm này (vd. làm bài ngay cạnh video) thay vì mở trang đề. */
  onReady?: (examId: string) => void;
  label?: string;
}) {
  const navigate = useNavigate();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [busy, setBusy] = useState(false);
  const [ask, setAsk] = useState<VideoPractice | null>(null);
  const [choosing, setChoosing] = useState(false);

  const exams = video.practiceExams ?? [];
  const first = exams[0];
  if (!first) {
    return null;
  }

  const start = async (examId: string, restart: boolean) => {
    setBusy(true);
    try {
      const result = await videosApi.startPractice(video.id, examId, restart);
      setChoosing(false);
      if (!result.ready && result.alreadyAttempted) {
        setAsk(result);
        return;
      }
      setAsk(null);
      void queryClient.invalidateQueries({ queryKey: ["student-exams"] });
      // Trang đề có thể đang giữ trong bộ nhớ theo mã hoặc theo tên (D-91)
      void queryClient.invalidateQueries({ queryKey: ["student-exam"] });
      if (restart) toast.success("Đã xóa kết quả cũ. Bắt đầu làm lại đề luyện.");
      if (onReady) {
        onReady(result.examId);
        return;
      }
      navigate(`/student/exams/${result.examId}`);
    } catch (e) {
      toast.error(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      <Button
        size={size}
        variant={variant}
        className={className}
        disabled={busy}
        title={exams.length === 1 ? `Luyện đề: ${first.name}` : `Chọn một trong ${exams.length} đề luyện`}
        onClick={(e) => {
          // Thẻ video bấm cả thẻ để xem bài: nút này không mở video
          e.stopPropagation();
          if (exams.length === 1) {
            void start(first.id, false);
          } else {
            setChoosing(true);
          }
        }}
      >
        {busy ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-pencil-square me-1" aria-hidden="true" />}
        {label}
        {exams.length > 1 && ` (${exams.length})`}
      </Button>
      <Modal show={choosing} onHide={() => setChoosing(false)} centered>
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">Chọn đề luyện</Modal.Title>
        </Modal.Header>
        <ListGroup variant="flush">
          {exams.map((exam) => (
            <ListGroup.Item key={exam.id} action disabled={busy} onClick={() => void start(exam.id, false)}>
              <i className="bi bi-pencil-square me-2 text-warning" aria-hidden="true" />
              {exam.name}
            </ListGroup.Item>
          ))}
        </ListGroup>
      </Modal>
      <ConfirmDialog
        show={ask !== null}
        title="Làm lại đề luyện?"
        body={
          <>
            Bạn đã làm đề <strong>{ask?.examName}</strong> {ask?.attemptCount} lần. Làm lại sẽ <strong>xóa kết quả cũ</strong> và bắt đầu
            một lượt mới.
          </>
        }
        confirmText="Làm lại"
        variant="warning"
        busy={busy}
        onCancel={() => setAsk(null)}
        onConfirm={() => ask && void start(ask.examId, true)}
      />
    </>
  );
}
