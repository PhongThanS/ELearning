import { useMemo, useState } from "react";
import { Alert, Button, Form, Modal } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import type { ExamKind, MarkdownImportQuestion } from "../../types/api";
import { buildDrawGroups, defaultDrawInput, evaluateDraw, type DrawInput, type DrawMode, type ImportDrawRule } from "./importDraw";
import { ImportDrawForm } from "./ImportDrawForm";

/**
 * Kiểu nhập (D-56), chọn trước khi nhập:
 * - "topic" (Import chuyên đề): cả file thuộc một chuyên đề, bắt buộc chọn;
 * - "exam" (Import đề thi — giữa kỳ, cuối kỳ…): mỗi câu chọn chuyên đề riêng, câu không chọn vào mục "Chưa phân loại".
 */
export type ImportMode = "topic" | "exam";

/** Đích nhập (D-81): chỉ vào kho, đề gồm tất cả câu, hoặc đề bốc ngẫu nhiên từ file này. */
export type ImportTarget = "BANK" | "EXAM_ALL" | "EXAM_DRAW";

const TARGETS: ImportTarget[] = ["BANK", "EXAM_ALL", "EXAM_DRAW"];

export type ImportChoice = { target: "BANK" | "EXAM_ALL" } | { target: "EXAM_DRAW"; kind: ExamKind; rules: ImportDrawRule[] };

/**
 * Mã câu hỏi sinh khi nhập (khớp backend CodeGenerator): mã chuyên đề-mức độ 2 số-số thứ tự 6 số, ví dụ "12.HS-01-000001".
 * Ký tự ngoài A-Z a-z 0-9 . _ - trong mã chuyên đề đổi thành "_".
 */
export function questionCodeExample(categoryCode: string, level: number, sequence: number): string {
  const prefix = categoryCode.trim().replace(/[^A-Za-z0-9._-]/g, "_").slice(0, 90);
  return `${prefix}-${String(level).padStart(2, "0")}-${String(sequence).padStart(6, "0")}`;
}

interface DialogProps {
  mode: ImportMode;
  questions: MarkdownImportQuestion[];
  examTitle: string | null;
  /** Chuyên đề của cả file (Import chuyên đề). */
  topic: { code: string; name: string } | null;
  /** Import đề thi: số câu đã chọn chuyên đề (còn lại vào Chưa phân loại). */
  categorized: number;
  /** Có quyền tạo và sửa đề; không có thì chỉ nhập được vào kho. */
  canCreateExam: boolean;
  onHide: () => void;
  onConfirm: (choice: ImportChoice) => void;
}

/**
 * Bấm "Import" sau khi xem trước: xác nhận chuyên đề (đã chọn ở trang nhập) và đích nhập. Mọi lỗi của quy tắc bốc được
 * báo ngay ở đây, trước khi gửi gì lên server.
 */
export function MarkdownImportDialog({ show, ...props }: DialogProps & { show: boolean }) {
  // Nội dung chỉ mount khi mở nên mỗi lần mở là một lựa chọn mới
  return (
    <Modal show={show} onHide={props.onHide} centered size="lg">
      <DialogContent {...props} />
    </Modal>
  );
}

function DialogContent({ mode, questions, examTitle, topic, categorized, canCreateExam, onHide, onConfirm }: DialogProps) {
  const { t } = useTranslation();
  // Đề thi (giữa kỳ, cuối kỳ…) mặc định tạo luôn đề; nhập chuyên đề mặc định chỉ đưa câu hỏi vào kho
  const [target, setTarget] = useState<ImportTarget>(mode === "exam" && canCreateExam ? "EXAM_ALL" : "BANK");
  const [kind, setKind] = useState<ExamKind>("GRADED");
  const [drawMode, setDrawMode] = useState<DrawMode>("ALL");
  /** Ô đã sửa, theo khóa nhóm (khóa của ba cách bốc không trùng nhau); chưa sửa thì dùng giá trị điền sẵn. */
  const [inputs, setInputs] = useState<Record<string, DrawInput>>({});
  const questionCount = questions.length;
  const uncategorized = questionCount - categorized;
  const missingScores = questions.filter((q) => q.score === null).length;

  const { groups, skippedEssays, unleveled } = useMemo(() => buildDrawGroups(questions, drawMode, kind), [questions, drawMode, kind]);
  const draw = evaluateDraw(groups, (group) => inputs[group.key] ?? defaultDrawInput(group, drawMode));

  const confirm = () => {
    if (target !== "EXAM_DRAW") {
      onConfirm({ target });
    } else if (draw.rules) {
      onConfirm({ target, kind, rules: draw.rules });
    }
  };

  const hints: Record<ImportTarget, string> = {
    BANK: t("importTarget.bankHint"),
    EXAM_ALL:
      t(examTitle ? "importTarget.allHintTitled" : "importTarget.allHint", { title: examTitle, value: questionCount }) +
      (missingScores > 0 ? ` ${t("importTarget.missingScores", { value: missingScores })}` : ""),
    EXAM_DRAW: t("importTarget.drawHint"),
  };

  return (
    <>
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

        <div className="mt-3 d-grid gap-2" role="radiogroup" aria-label={t("importTarget.label")}>
          {(canCreateExam ? TARGETS : TARGETS.slice(0, 1)).map((value) => (
            <div key={value}>
              <Form.Check
                type="radio"
                id={`md-import-${value}`}
                name="md-import-target"
                checked={target === value}
                onChange={() => setTarget(value)}
                label={<span className="fw-semibold">{t(`importTarget.targets.${value}`)}</span>}
              />
              <div className="small text-secondary ms-4">{hints[value]}</div>
            </div>
          ))}
        </div>
        {target === "EXAM_DRAW" && (
          <ImportDrawForm
            kind={kind}
            onKind={setKind}
            mode={drawMode}
            onMode={setDrawMode}
            rows={draw.rows}
            onInput={(changes) => setInputs((prev) => ({ ...prev, ...changes }))}
            questionCount={draw.questionCount}
            totalScore={draw.totalScore}
            skippedEssays={skippedEssays}
            unleveled={unleveled}
          />
        )}
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>
          Hủy
        </Button>
        <Button onClick={confirm} disabled={target === "EXAM_DRAW" && !draw.rules}>
          <i className="bi bi-cloud-upload me-1" aria-hidden="true" />
          {t(target === "BANK" ? "importTarget.confirmBank" : "importTarget.confirmExam")}
        </Button>
      </Modal.Footer>
    </>
  );
}
