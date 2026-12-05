import { useState } from "react";
import { Button, Spinner } from "react-bootstrap";
import type { AttendanceStudentHistory } from "../../types/api";
import { useToast } from "../../components/common/toast";
import { canvasToBlob, copyImage, downloadImage } from "./dailyReport";
import { renderMonthlyReport } from "./monthlyReportImage";

/** Nút "Chụp ảnh tổng kết": vẽ ảnh tổng kết tháng, chép vào bộ nhớ tạm để dán Zalo; trình duyệt không cho chép (http) thì tải PNG. */
export function MonthlyImageButton({ history }: { history: AttendanceStudentHistory | undefined }) {
  const toast = useToast();
  const [busy, setBusy] = useState(false);

  const capture = async () => {
    if (!history) return;
    setBusy(true);
    try {
      const blob = await canvasToBlob(await renderMonthlyReport(history));
      if (await copyImage(blob)) {
        toast.success("Đã chép ảnh tổng kết tháng vào bộ nhớ tạm: mở Zalo và nhấn Ctrl+V để gửi.");
      } else {
        const name = history.fullName.trim().replace(/\s+/g, "-");
        downloadImage(blob, `tong-ket-${name}-${history.year}-${String(history.month).padStart(2, "0")}.png`);
        toast.info("Trình duyệt không cho chép ảnh, đã tải ảnh về máy.");
      }
    } catch (e) {
      toast.error(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Button variant="success" disabled={!history || busy} onClick={() => void capture()}>
      {busy ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-camera me-1" aria-hidden="true" />}
      Chụp ảnh tổng kết
    </Button>
  );
}
