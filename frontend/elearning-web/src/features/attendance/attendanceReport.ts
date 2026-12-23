/**
 * Báo cáo điểm danh đầu giờ (theo mẫu EduCheck Pro): tiêu đề lớp + ngày, thanh tổng 5 trạng thái,
 * danh sách học sinh chia đều 2 bảng song song. Vẽ thành ảnh PNG bằng canvas để gửi Zalo nhóm lớp.
 */
import type { AttendanceStatus } from "../../types/api";

export interface AttendanceReportStudent {
  /** Thứ tự trong danh sách lớp (để xếp các học sinh cùng trạng thái); trên phiếu STT được đánh lại từ 1. */
  order: number;
  fullName: string;
  status: AttendanceStatus | null;
}

export interface AttendanceReportOptions {
  /** Sắp xếp Đúng giờ → Online → Đi muộn → Vắng có phép → Vắng không phép → Chưa điểm danh. */
  sortByStatus: boolean;
  /** Chỉ hiện học sinh đã điểm danh. */
  onlyRecorded: boolean;
}

export const REPORT_STATUSES: AttendanceStatus[] = ["PRESENT", "LATE", "ONLINE", "EXCUSED", "UNEXCUSED"];

/** Nhãn và màu (nền / chữ / viền) của từng trạng thái trên phiếu, theo file thiết kế (RPT_ST); chữ "Đúng giờ" đậm hơn thiết kế để đủ tương phản (D-83). Ảnh tổng kết tháng dùng chung. */
export const ATTENDANCE_REPORT_STYLE: Record<AttendanceStatus | "NONE", { label: string; bg: string; fg: string; border: string }> = {
  PRESENT: { label: "Đúng giờ", bg: "#f0fdf4", fg: "#15803d", border: "#86efac" },
  LATE: { label: "Đi muộn", bg: "#fffbeb", fg: "#b45309", border: "#fcd34d" },
  ONLINE: { label: "Online", bg: "#f5f3ff", fg: "#7c3aed", border: "#c4b5fd" },
  EXCUSED: { label: "Vắng có phép", bg: "#f0f9ff", fg: "#0369a1", border: "#7dd3fc" },
  UNEXCUSED: { label: "Vắng không phép", bg: "#fef2f2", fg: "#b91c1c", border: "#fca5a5" },
  NONE: { label: "Chưa điểm danh", bg: "#f1f5f9", fg: "#94a3b8", border: "#e2e8f0" },
};

const STATUS_ORDER: Record<AttendanceStatus, number> = { PRESENT: 1, ONLINE: 2, LATE: 3, EXCUSED: 4, UNEXCUSED: 5 };

export interface AttendanceReportData {
  rows: AttendanceReportStudent[];
  left: AttendanceReportStudent[];
  right: AttendanceReportStudent[];
  counts: Record<AttendanceStatus, number>;
  /** Có tham gia buổi học: đúng giờ + đi muộn + online. */
  attended: number;
  total: number;
  recorded: number;
}

export function buildAttendanceReport(students: AttendanceReportStudent[], options: AttendanceReportOptions): AttendanceReportData {
  const counts = Object.fromEntries(REPORT_STATUSES.map((s) => [s, students.filter((x) => x.status === s).length])) as Record<
    AttendanceStatus,
    number
  >;
  let rows = options.onlyRecorded ? students.filter((s) => s.status !== null) : [...students];
  if (options.sortByStatus) {
    rows = [...rows].sort((a, b) => (a.status ? STATUS_ORDER[a.status] : 6) - (b.status ? STATUS_ORDER[b.status] : 6) || a.order - b.order);
  }
  // STT trên phiếu đánh lại 1, 2, 3… theo thứ tự hiện ra (bảng trái từ trên xuống rồi tới bảng phải)
  rows = rows.map((r, i) => ({ ...r, order: i + 1 }));
  const mid = Math.ceil(rows.length / 2);
  return {
    rows,
    left: rows.slice(0, mid),
    right: rows.slice(mid),
    counts,
    attended: counts.PRESENT + counts.LATE + counts.ONLINE,
    total: students.length,
    recorded: students.filter((s) => s.status !== null).length,
  };
}

export interface AttendanceReportHeader {
  className: string;
  /** "Thứ Ba, 01/12/2026". */
  dateLabel: string;
  /** "07:45". */
  time: string;
  footerNote: string;
}

/** Dòng phụ dưới tiêu đề: ngày • giờ cập nhật • sĩ số tham gia. */
export function attendanceReportSubtitle(header: AttendanceReportHeader, data: AttendanceReportData, onlyRecorded: boolean): string {
  const shown = onlyRecorded ? ` (Hiển thị ${data.recorded} HS đã điểm danh)` : "";
  return `${header.dateLabel} • Cập nhật lúc ${header.time} • Tham gia: ${data.attended}/${data.total} HS${shown}`;
}

// ---------------------------------------------------------------- vẽ ảnh

const WIDTH = 900;
const PAD = 28;
const GAP = 14;
const ROW_H = 32;
const HEADER_H = 34;
const STATUS_COL = 140;
// Theo file thiết kế (.ar-*): xanh ngọc chủ đạo, đường kẻ xám nhạt, khung ngoài và đầu bảng nền ngọc nhạt
const TEAL = "#0f766e";
const TEAL_SOFT = "#f0fdfa";
const TEAL_LINE = "#99f6e4";
const BORDER = "#e2e8f0";
const TEXT = "#0f172a";
const MUTED = "#64748b";
const SUBTLE = "#475569";
const FAINT = "#94a3b8";
const NOTE = "#334155";

function font(weight: number, size: number) {
  return `${weight} ${size}px "Be Vietnam Pro", "Segoe UI", Arial, sans-serif`;
}

/** Cắt chữ cho vừa độ rộng, thêm "…". */
function fit(ctx: CanvasRenderingContext2D, text: string, maxWidth: number): string {
  if (ctx.measureText(text).width <= maxWidth) return text;
  let s = text;
  while (s.length > 1 && ctx.measureText(`${s}…`).width > maxWidth) s = s.slice(0, -1);
  return `${s}…`;
}

function roundRect(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, h: number, r: number) {
  ctx.beginPath();
  ctx.moveTo(x + r, y);
  ctx.arcTo(x + w, y, x + w, y + h, r);
  ctx.arcTo(x + w, y + h, x, y + h, r);
  ctx.arcTo(x, y + h, x, y, r);
  ctx.arcTo(x, y, x + w, y, r);
  ctx.closePath();
}

/** Viên tròn (pill) có chữ, căn giữa theo (cx, cy); trả về độ rộng. */
function pill(ctx: CanvasRenderingContext2D, text: string, x: number, cy: number, style: { bg: string; fg: string; border: string }, size = 12, alignCenter = false) {
  ctx.font = font(700, size);
  const w = ctx.measureText(text).width + 20;
  const h = size + 10;
  const left = alignCenter ? x - w / 2 : x;
  roundRect(ctx, left, cy - h / 2, w, h, h / 2);
  ctx.fillStyle = style.bg;
  ctx.fill();
  ctx.strokeStyle = style.border;
  ctx.lineWidth = 1;
  ctx.stroke();
  ctx.fillStyle = style.fg;
  ctx.textAlign = "center";
  ctx.textBaseline = "middle";
  ctx.fillText(text, left + w / 2, cy + 0.5);
  return w;
}

function drawTable(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, list: AttendanceReportStudent[], rowCount: number) {
  ctx.lineWidth = 1;
  ctx.fillStyle = TEAL_SOFT;
  ctx.fillRect(x, y, w, HEADER_H);
  ctx.strokeStyle = TEAL_LINE;
  ctx.strokeRect(x + 0.5, y + 0.5, w - STATUS_COL, HEADER_H);
  ctx.strokeRect(x + w - STATUS_COL + 0.5, y + 0.5, STATUS_COL, HEADER_H);
  ctx.font = font(800, 12);
  ctx.fillStyle = TEAL;
  ctx.textBaseline = "middle";
  ctx.textAlign = "left";
  ctx.fillText("HỌC SINH", x + 12, y + HEADER_H / 2);
  ctx.textAlign = "center";
  ctx.fillText("ĐIỂM DANH", x + w - STATUS_COL / 2, y + HEADER_H / 2);

  const rows = Math.max(rowCount, 1);
  for (let i = 0; i < rows; i++) {
    const top = y + HEADER_H + i * ROW_H;
    const st = list[i];
    ctx.fillStyle = BORDER;
    if (i > 0) ctx.fillRect(x, top, w, 1);
    ctx.fillRect(x + w - STATUS_COL, top + (i > 0 ? 0 : 1), 1, ROW_H);
    const cy = top + ROW_H / 2;
    if (!st) {
      if (list.length === 0 && i === 0) {
        ctx.font = font(400, 12);
        ctx.fillStyle = FAINT;
        ctx.textAlign = "center";
        ctx.fillText("Trống", x + w / 2, cy);
      }
      continue;
    }
    ctx.textAlign = "left";
    ctx.textBaseline = "middle";
    ctx.font = font(400, 13);
    ctx.fillStyle = FAINT;
    const num = `${st.order}.`;
    ctx.fillText(num, x + 10, cy);
    const numW = ctx.measureText(num).width + 6;
    ctx.font = font(600, 13);
    ctx.fillStyle = TEXT;
    ctx.fillText(fit(ctx, st.fullName, w - STATUS_COL - 20 - numW), x + 10 + numW, cy);
    const style = ATTENDANCE_REPORT_STYLE[st.status ?? "NONE"];
    pill(ctx, style.label, x + w - STATUS_COL / 2, cy, style, 11, true);
  }
  ctx.strokeStyle = TEAL_LINE;
  ctx.strokeRect(x + 0.5, y + 0.5, w, HEADER_H + rows * ROW_H);
}

/** Vẽ phiếu điểm danh thành canvas độ phân giải gấp đôi cho ảnh nét. */
export async function renderAttendanceReport(
  header: AttendanceReportHeader,
  data: AttendanceReportData,
  onlyRecorded: boolean,
  scale = 2,
): Promise<HTMLCanvasElement> {
  await document.fonts?.ready;
  const tableW = (WIDTH - 2 * PAD - GAP) / 2;
  const rowCount = Math.max(data.left.length, data.right.length, 1);
  const titleTop = PAD;
  const lineY = titleTop + 62;
  const pillsY = lineY + 26;
  const tableTop = pillsY + 24;
  const tableBottom = tableTop + HEADER_H + rowCount * ROW_H;
  const height = tableBottom + 16 + 30 + PAD - 8;

  const canvas = document.createElement("canvas");
  canvas.width = WIDTH * scale;
  canvas.height = Math.ceil(height * scale);
  const ctx = canvas.getContext("2d");
  if (!ctx) throw new Error("Trình duyệt không hỗ trợ vẽ ảnh.");
  ctx.scale(scale, scale);
  ctx.fillStyle = "#ffffff";
  ctx.fillRect(0, 0, WIDTH, height);

  // Tiêu đề + dòng phụ, nhãn "Điểm danh đầu giờ" bên phải
  ctx.textAlign = "left";
  ctx.textBaseline = "top";
  ctx.font = font(800, 22);
  ctx.fillStyle = TEXT;
  ctx.fillText(fit(ctx, `BÁO CÁO ĐIỂM DANH LỚP ${header.className}`.toUpperCase(), WIDTH - 2 * PAD - 200), PAD, titleTop);
  ctx.font = font(600, 13);
  ctx.fillStyle = SUBTLE;
  ctx.fillText(fit(ctx, attendanceReportSubtitle(header, data, onlyRecorded), WIDTH - 2 * PAD - 200), PAD, titleTop + 34);
  ctx.font = font(800, 12);
  const badge = "ĐIỂM DANH ĐẦU GIỜ";
  const badgeW = ctx.measureText(badge).width + 24;
  roundRect(ctx, WIDTH - PAD - badgeW, titleTop + 14, badgeW, 26, 7);
  ctx.fillStyle = TEAL;
  ctx.fill();
  ctx.fillStyle = "#ffffff";
  ctx.textAlign = "center";
  ctx.textBaseline = "middle";
  ctx.fillText(badge, WIDTH - PAD - badgeW / 2, titleTop + 27.5);

  ctx.fillStyle = TEAL;
  ctx.fillRect(PAD, lineY, WIDTH - 2 * PAD, 2);

  // Thanh tổng 5 trạng thái
  let px = PAD;
  for (const status of REPORT_STATUSES) {
    const style = ATTENDANCE_REPORT_STYLE[status];
    px += pill(ctx, `${style.label}: ${data.counts[status]}`, px, pillsY, style, 12) + 6;
  }

  // 2 bảng song song
  drawTable(ctx, PAD, tableTop, tableW, data.left, rowCount);
  drawTable(ctx, PAD + tableW + GAP, tableTop, tableW, data.right, rowCount);

  // Chân trang
  const footY = tableBottom + 14;
  ctx.fillStyle = BORDER;
  ctx.fillRect(PAD, footY, WIDTH - 2 * PAD, 1);
  ctx.textBaseline = "middle";
  ctx.font = font(500, 12);
  ctx.fillStyle = MUTED;
  ctx.textAlign = "left";
  ctx.fillText("Trung tâm Luyện thi Toán SClass", PAD, footY + 16);
  ctx.textAlign = "right";
  ctx.fillStyle = NOTE;
  ctx.fillText(fit(ctx, header.footerNote, WIDTH - 2 * PAD - 260), WIDTH - PAD, footY + 16);
  return canvas;
}
