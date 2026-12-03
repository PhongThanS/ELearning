import { useEffect, useMemo, useState } from "react";
import { Button, Form, Modal, Spinner } from "react-bootstrap";
import { useToast } from "../../components/common/toast";
import { canvasToBlob, copyImage, downloadImage } from "./dailyReport";
import {
  buildAttendanceReport,
  renderAttendanceReport,
  type AttendanceReportHeader,
  type AttendanceReportStudent,
} from "./attendanceReport";

const DEFAULT_FOOTER = "Quý phụ huynh vui lòng kiểm tra tình hình đi học đầu giờ của con.";

const nowTime = () => {
  const d = new Date();
  return `${String(d.getHours()).padStart(2, "0")}:${String(d.getMinutes()).padStart(2, "0")}`;
};

/**
 * Báo cáo điểm danh đầu giờ (mẫu EduCheck Pro): phiếu sĩ số chia 2 bảng song song, chụp thành ảnh
 * chép vào bộ nhớ tạm để dán vào Zalo nhóm lớp (hoặc tải PNG). Xem trước chính là ảnh sẽ gửi.
 */
export function AttendanceReportModal({
  show,
  onHide,
  className,
  date,
  dateLabel,
  students,
}: {
  show: boolean;
  onHide: () => void;
  className: string;
  date: string;
  /** "Thứ Ba, 01/12/2026". */
  dateLabel: string;
  students: AttendanceReportStudent[];
}) {
  const toast = useToast();
  const [sortByStatus, setSortByStatus] = useState(true);
  const [onlyRecorded, setOnlyRecorded] = useState(false);
  const [footerNote, setFooterNote] = useState(DEFAULT_FOOTER);
  const [time, setTime] = useState(nowTime);
  const [preview, setPreview] = useState<string | null>(null);
  const [busy, setBusy] = useState<"copy" | "download" | null>(null);

  // Mỗi lần mở: giờ "Cập nhật lúc" là lúc mở báo cáo
  useEffect(() => {
    if (show) setTime(nowTime());
  }, [show]);

  const data = useMemo(() => buildAttendanceReport(students, { sortByStatus, onlyRecorded }), [students, sortByStatus, onlyRecorded]);
  const header: AttendanceReportHeader = useMemo(
    () => ({ className, dateLabel, time, footerNote: footerNote.trim() }),
    [className, dateLabel, time, footerNote],
  );

  useEffect(() => {
    if (!show) return;
    let cancelled = false;
    void (async () => {
      // Ảnh data: (không dùng blob:) vì CSP của server chỉ cho img-src 'self' data: (deploy/nginx/snippets/security-headers.conf)
      const url = (await renderAttendanceReport(header, data, onlyRecorded)).toDataURL("image/png");
      if (!cancelled) setPreview(url);
    })().catch(() => setPreview(null));
    return () => {
      cancelled = true;
    };
  }, [show, header, data, onlyRecorded]);

  const capture = async (mode: "copy" | "download") => {
    setBusy(mode);
    try {
      const blob = await canvasToBlob(await renderAttendanceReport(header, data, onlyRecorded));
      const fileName = `diem-danh-${className.replace(/\s+/g, "-")}-${date}.png`;
      if (mode === "copy" && (await copyImage(blob))) {
        toast.success("Đã chép ảnh sĩ số vào bộ nhớ tạm: mở Zalo nhóm lớp và nhấn Ctrl+V để gửi.");
      } else {
        downloadImage(blob, fileName);
        toast.info(mode === "copy" ? "Trình duyệt không cho chép ảnh, đã tải ảnh về máy." : "Đã tải ảnh báo cáo điểm danh.");
      }
    } catch (e) {
      toast.error(e);
    } finally {
      setBusy(null);
    }
  };

  return (
    <Modal show={show} onHide={onHide} size="xl" centered scrollable>
      <Modal.Header closeButton className="bg-success-subtle">
        <Modal.Title as="h2" className="h5">
          <i className="bi bi-pin-angle me-2 text-success" aria-hidden="true" />
          Báo cáo điểm danh đầu giờ
        </Modal.Title>
      </Modal.Header>
      <Modal.Body className="bg-body-tertiary">
        <div className="d-flex flex-wrap gap-3 align-items-center mb-2">
          <Form.Check
            id="att-report-sort"
            label="Sắp xếp theo trạng thái (Đúng giờ → Online → Đi muộn → Vắng)"
            checked={sortByStatus}
            onChange={(e) => setSortByStatus(e.target.checked)}
          />
          <Form.Check
            id="att-report-recorded"
            label="Chỉ hiện học sinh đã điểm danh"
            checked={onlyRecorded}
            onChange={(e) => setOnlyRecorded(e.target.checked)}
          />
          <span className="small text-secondary fst-italic ms-auto">Chia đều sang 2 bảng song song</span>
        </div>
        <Form.Group controlId="att-report-footer" className="mb-3">
          <Form.Label className="small fw-semibold mb-1">Lời nhắn cuối phiếu</Form.Label>
          <Form.Control size="sm" maxLength={150} value={footerNote} onChange={(e) => setFooterNote(e.target.value)} />
        </Form.Group>
        <div className="bg-white border rounded-3 shadow-sm p-2 text-center">
          {preview ? (
            <img src={preview} alt="Xem trước báo cáo điểm danh" className="d-block mx-auto" style={{ width: "100%", maxWidth: 1100, height: "auto" }} />
          ) : (
            <Spinner className="my-5" />
          )}
        </div>
      </Modal.Body>
      <Modal.Footer>
        <span className="small text-secondary me-auto">
          Bấm <strong>Chụp ảnh gửi Zalo</strong> để chép ảnh sĩ số đầu giờ vào bộ nhớ tạm (Ctrl+V để dán).
        </span>
        <Button variant="outline-secondary" disabled={busy !== null} onClick={() => void capture("download")}>
          {busy === "download" ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-download me-1" aria-hidden="true" />}
          Tải ảnh PNG
        </Button>
        <Button variant="success" disabled={busy !== null} onClick={() => void capture("copy")}>
          {busy === "copy" ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-camera me-1" aria-hidden="true" />}
          Chụp ảnh gửi Zalo
        </Button>
      </Modal.Footer>
    </Modal>
  );
}
