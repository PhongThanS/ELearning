import { useEffect, useState } from "react";
import { Alert, Button, Form, Modal } from "react-bootstrap";

/**
 * Kiểu nhập (D-56), chọn trước khi nhập:
 * - "topic" (Import chuyên đề): cả file thuộc một chuyên đề, bắt buộc chọn;
 * - "exam" (Import đề thi — giữa kỳ, cuối kỳ…): mỗi câu chọn chuyên đề riêng, câu không chọn vào mục "Chưa phân loại".
 */
export type ImportMode = "topic" | "exam";

export interface ImportChoice {
  /** Ô "Tạo đề thi": true thì tạo luôn đề thi nháp từ các câu vừa nhập; false chỉ nhập vào ngân hàng. */
  createExam: boolean;
}

/**
 * Mã câu hỏi sinh khi nhập (khớp backend CodeGenerator): mã chuyên đề-mức độ 2 số-số thứ tự 6 số, ví dụ "12.HS-01-000001".
 * Ký tự ngoài A-Z a-z 0-9 . _ - trong mã chuyên đề đổi thành "_".
 */
export function questionCodeExample(categoryCode: string, level: number, sequence: number): string {
  const prefix = categoryCode.trim().replace(/[^A-Za-z0-9._-]/g, "_").slice(0, 90);
  return `${prefix}-${String(level).padStart(2, "0")}-${String(sequence).padStart(6, "0")}`;
}

/**
 * Bấm "Import" sau khi xem trước: xác nhận chuyên đề (đã chọn ở trang nhập) và cách nhập — tích "Tạo đề thi" thì tạo luôn
 * đề thi nháp từ các câu này, không tích thì chỉ nhập vào ngân hàng câu hỏi.
 */
export function MarkdownImportDialog({
  show,
  mode,
  questionCount,
  examTitle,
  topic,
  categorized,
  onHide,
  onConfirm,
}: {
  show: boolean;
  mode: ImportMode;
  questionCount: number;
  examTitle: string | null;
  /** Chuyên đề của cả file (Import chuyên đề). */
  topic: { code: string; name: string } | null;
  /** Import đề thi: số câu đã chọn chuyên đề (còn lại vào Chưa phân loại). */
  categorized: number;
  onHide: () => void;
  onConfirm: (choice: ImportChoice) => void;
}) {
  // Đề thi (giữa kỳ, cuối kỳ…) mặc định tạo luôn đề; nhập chuyên đề mặc định chỉ đưa câu hỏi vào ngân hàng
  const [createExam, setCreateExam] = useState(mode === "exam");
  useEffect(() => {
    if (show) setCreateExam(mode === "exam");
  }, [show, mode]);
  const uncategorized = questionCount - categorized;

  return (
    <Modal show={show} onHide={onHide} centered>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          {mode === "topic" ? "Import chuyên đề" : "Import đề thi"}: {questionCount} câu hỏi
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        {mode === "topic" && topic && (
          <Alert variant="light" className="border small mb-0">
            Cả {questionCount} câu vào chuyên đề <strong>{topic.name}</strong> ({topic.code}). Mã câu hỏi sinh theo dạng{" "}
            <strong>mã chuyên đề-mức độ-số thứ tự</strong>, ví dụ <code>{questionCodeExample(topic.code, 1, 1)}</code>; câu chưa đặt
            mức độ ghi <code>00</code>.
          </Alert>
        )}
        {mode === "exam" && (
          <Alert variant="light" className="border small mb-0">
            <strong>{categorized}</strong> câu vào chuyên đề đã chọn ở từng câu
            {uncategorized > 0 && (
              <>
                ; <strong>{uncategorized}</strong> câu chưa chọn chuyên đề vào mục <strong>Chưa phân loại</strong> của ngân hàng
                câu hỏi (mã tự sinh dạng <code>Q000123</code>), phân loại sau
              </>
            )}
            .
          </Alert>
        )}

        <Form.Check
          id="md-import-create-exam"
          className="mt-3"
          checked={createExam}
          onChange={(e) => setCreateExam(e.target.checked)}
          label={<span className="fw-semibold">Tạo đề thi</span>}
        />
        <div className="small text-secondary ms-4">
          {createExam
            ? `Tạo luôn đề thi nháp${examTitle ? ` "${examTitle}"` : ""} gồm ${questionCount} câu này; các câu hỏi cũng vào ngân hàng câu hỏi.`
            : "Không tích: chỉ nhập các câu hỏi vào ngân hàng câu hỏi."}
        </div>
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>
          Hủy
        </Button>
        <Button onClick={() => onConfirm({ createExam })}>
          <i className="bi bi-cloud-upload me-1" aria-hidden="true" />
          {createExam ? "Nhập và tạo đề thi" : "Nhập vào ngân hàng câu hỏi"}
        </Button>
      </Modal.Footer>
    </Modal>
  );
}
