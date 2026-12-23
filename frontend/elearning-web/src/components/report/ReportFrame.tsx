import { useState, type ReactNode } from "react";
import { Button, Modal, Spinner } from "react-bootstrap";
import { Trans, useTranslation } from "react-i18next";
import type { RowRange, RowRangeSelection } from "./rowRange";
import { useImageCapture } from "./useImageCapture";
import "./report.css";

/**
 * Khung báo cáo dùng chung (D-76), mặc định tông xanh đậm: đầu trang, tùy chọn, thanh chọn đoạn, bước xem trước, chụp / tải ảnh.
 * Màn dùng khung tự vẽ bảng trong `children` và cung cấp hàm vẽ ảnh `render`; `range` null = chụp toàn bộ.
 * Không truyền `selection` thì khung chỉ có Tải ảnh PNG và Chụp ảnh gửi Zalo.
 * `tone="green"`: thanh đầu xanh lá nhạt, nút chụp xanh lá (báo cáo điểm danh).
 */
export function ReportFrame({
  title,
  icon = "bi-file-earmark-bar-graph",
  tone = "navy",
  onHide,
  options,
  hint,
  selection,
  rowCount = 0,
  unit,
  render,
  fileName,
  captureDisabled = false,
  children,
}: {
  title: ReactNode;
  icon?: string;
  tone?: "navy" | "green";
  onHide: () => void;
  /** Hàng ô tích (class `rpt-opts` do khung đặt sẵn). */
  options?: ReactNode;
  hint?: ReactNode;
  selection?: RowRangeSelection;
  /** Tổng số dòng, dùng cho câu "n/tổng" ở bước xem trước. */
  rowCount?: number;
  /** Đơn vị của dòng; mặc định "học sinh". */
  unit?: string;
  render: (range: RowRange | null) => Promise<HTMLCanvasElement>;
  /** Tên file không có phần mở rộng; khi chụp một đoạn khung tự thêm "-dong-a-b". */
  fileName: string;
  captureDisabled?: boolean;
  /** `preview` khác null: chỉ vẽ các dòng trong đoạn và bỏ cột CHỌN. */
  children: (view: { preview: RowRange | null }) => ReactNode;
}) {
  const { t } = useTranslation();
  const { busy, capture } = useImageCapture();
  const [previewing, setPreviewing] = useState(false);
  const range = selection?.range ?? null;
  // Đổi thứ tự / bộ lọc làm mất đoạn đã chọn thì tự quay lại bảng đầy đủ
  const preview = previewing ? range : null;
  const text = range ? { from: range.from + 1, to: range.to + 1 } : null;

  const run = (mode: "copy" | "download") =>
    void capture(() => render(preview), preview ? `${fileName}-dong-${preview.from + 1}-${preview.to + 1}` : fileName, mode);
  const copyButton = (label: string) => (
    <Button variant="navy" className="rpt-btn gr-go fw-semibold" disabled={busy !== null || captureDisabled} onClick={() => run("copy")}>
      {busy === "copy" ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-camera me-1" aria-hidden="true" />}
      {label}
    </Button>
  );

  return (
    <Modal show onHide={onHide} dialogClassName="rpt-dialog" contentClassName={tone === "green" ? "rpt-box rpt-green" : "rpt-box"} centered scrollable>
      <Modal.Header closeButton closeVariant={tone === "green" ? undefined : "white"} className="rpt-top">
        <Modal.Title as="h2">
          <i className={`bi ${icon} me-2`} aria-hidden="true" />
          {title}
        </Modal.Title>
      </Modal.Header>
      <Modal.Body className="rpt-body">
        {options && <div className="rpt-opts">{options}</div>}
        {hint && <div className="rpt-hint">{hint}</div>}
        {preview && text ? (
          <div className="gr-prevbar" role="status">
            <span>
              <i className="bi bi-eye me-2" aria-hidden="true" />
              {t("report.previewTitle", { ...text, count: preview.to - preview.from + 1, total: rowCount, unit: unit ?? t("report.unitStudent") })}
            </span>
            <Button size="sm" variant="light" className="ms-auto" onClick={() => setPreviewing(false)}>
              <i className="bi bi-arrow-left me-1" aria-hidden="true" />
              {t("report.back")}
            </Button>
          </div>
        ) : (
          selection && <SelectionBar selection={selection} />
        )}
        <div className="rpt-paper">{children({ preview })}</div>
      </Modal.Body>
      <Modal.Footer className="rpt-foot">
        <span className="me-auto">{t("report.copyHint")}</span>
        <Button variant="outline-secondary" className="rpt-btn" disabled={busy !== null || captureDisabled} onClick={() => run("download")}>
          {busy === "download" ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-download me-1" aria-hidden="true" />}
          {t("report.download")}
        </Button>
        {selection && !preview && (
          <Button variant="navy-outline" className="rpt-btn gr-part fw-semibold" disabled={!range || busy !== null || captureDisabled} onClick={() => setPreviewing(true)}>
            <i className="bi bi-crop me-1" aria-hidden="true" />
            {text ? t("report.captureRangeWith", text) : t("report.captureRange")}
          </Button>
        )}
        {copyButton(selection && !preview ? t("report.captureAll") : t("report.captureZalo"))}
      </Modal.Footer>
    </Modal>
  );
}

function SelectionBar({ selection }: { selection: RowRangeSelection }) {
  const { t } = useTranslation();
  const { a, b } = selection.marks;
  return (
    <div className="gr-selbar">
      <span>
        <i className="bi bi-hand-index me-1" aria-hidden="true" />
        <Trans
          i18nKey="report.selectHint"
          components={{ b: <b />, a: <span className="gr-mk a sm" />, z: <span className="gr-mk b sm" /> }}
        />
      </span>
      {a !== null && (
        <span className="ms-auto fw-semibold" role="status">
          {b === null ? t("report.selectedStart", { from: a + 1 }) : t("report.selectedRange", { from: a + 1, to: b + 1 })}
          <Button size="sm" variant="link" onClick={selection.clear}>
            {t("report.clearSelection")}
          </Button>
        </span>
      )}
    </div>
  );
}

/** Nút tròn ở cột CHỌN của một dòng: dấu cộng, 1 (bắt đầu) hoặc 2 (kết thúc). */
export function RowMarkButton({ selection, row }: { selection: RowRangeSelection; row: number }) {
  const { t } = useTranslation();
  const { a, b } = selection.marks;
  const state = row === a ? "a" : row === b ? "b" : "";
  return (
    <button
      type="button"
      className={`gr-mk ${state}`}
      title={t("report.selectButtonTitle")}
      aria-label={t("report.selectRow", { row: row + 1 })}
      aria-pressed={selection.contains(row)}
      onClick={() => selection.mark(row)}
    >
      {state === "a" ? "1" : state === "b" ? "2" : <i className="bi bi-plus" aria-hidden="true" />}
    </button>
  );
}
