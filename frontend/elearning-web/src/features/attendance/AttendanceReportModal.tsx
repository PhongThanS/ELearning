import { useEffect, useMemo, useState } from "react";
import { Form, Spinner } from "react-bootstrap";
import { ReportFrame } from "../../components/report/ReportFrame";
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
export function AttendanceReportModal({ show, ...props }: AttendanceReportProps & { show: boolean }) {
  return show ? <AttendanceReport {...props} /> : null;
}

interface AttendanceReportProps {
  onHide: () => void;
  className: string;
  date: string;
  /** "Thứ Ba, 01/12/2026". */
  dateLabel: string;
  students: AttendanceReportStudent[];
}

function AttendanceReport({ onHide, className, date, dateLabel, students }: AttendanceReportProps) {
  const [sortByStatus, setSortByStatus] = useState(true);
  const [onlyRecorded, setOnlyRecorded] = useState(false);
  const [footerNote, setFooterNote] = useState(DEFAULT_FOOTER);
  // Giờ "Cập nhật lúc" là lúc mở báo cáo
  const [time] = useState(nowTime);
  const [preview, setPreview] = useState<string | null>(null);

  const data = useMemo(() => buildAttendanceReport(students, { sortByStatus, onlyRecorded }), [students, sortByStatus, onlyRecorded]);
  const header: AttendanceReportHeader = useMemo(
    () => ({ className, dateLabel, time, footerNote: footerNote.trim() }),
    [className, dateLabel, time, footerNote],
  );

  useEffect(() => {
    let cancelled = false;
    void (async () => {
      // Ảnh data: (không dùng blob:) vì CSP của server chỉ cho img-src 'self' data: (deploy/nginx/snippets/security-headers.conf)
      const url = (await renderAttendanceReport(header, data, onlyRecorded)).toDataURL("image/png");
      if (!cancelled) setPreview(url);
    })().catch(() => setPreview(null));
    return () => {
      cancelled = true;
    };
  }, [header, data, onlyRecorded]);

  return (
    <ReportFrame
      title="Báo cáo điểm danh đầu giờ"
      icon="bi-pin-angle"
      tone="green"
      onHide={onHide}
      fileName={`diem-danh-${className.trim().replace(/\s+/g, "-")}-${date}`}
      render={() => renderAttendanceReport(header, data, onlyRecorded)}
      hint="Chia đều sang 2 bảng song song"
      options={
        <>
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
          <Form.Group controlId="att-report-footer" className="w-100">
            <Form.Label className="small fw-bold mb-1">Lời nhắn cuối phiếu</Form.Label>
            <Form.Control size="sm" maxLength={150} value={footerNote} onChange={(e) => setFooterNote(e.target.value)} />
          </Form.Group>
        </>
      }
    >
      {() =>
        preview ? (
          <img src={preview} alt="Xem trước báo cáo điểm danh" className="d-block mx-auto" style={{ width: "100%", maxWidth: 1100, height: "auto" }} />
        ) : (
          <div className="text-center">
            <Spinner className="my-5" />
          </div>
        )
      }
    </ReportFrame>
  );
}
