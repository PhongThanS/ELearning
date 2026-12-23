import type { AttendanceStudentHistory } from "../../types/api";
import { ATTENDANCE_REPORT_STYLE } from "./attendanceReport";
import { formatScoreValue, homeworkOptions, monthlyStats } from "./attendanceLogic";
import { formatReportDate, wrap } from "./dailyReport";

const WIDTH = 900;
const PAD = 28;
// Bảng màu của thời khóa biểu (payroll.css); nhãn điểm danh lấy từ phiếu điểm danh (attendanceReport.ts)
const TEAL = "#0f766e";
const BORDER = "#eaecf0";
const TEXT = "#101828";
const MUTED = "#667085";
const LINE = 18;
const CELL_PAD = 8;
/** Cột bảng từng buổi: [tiêu đề, độ rộng]; Nhận xét lấy phần còn lại. Điểm danh đủ chỗ cho nhãn dài nhất "Vắng không phép". */
const COLS: [string, number][] = [
  ["Ngày", 92],
  ["Nội dung", 190],
  ["Điểm danh", 142],
  ["BTVN", 92],
  ["Điểm", 60],
  ["Nhận xét", 0],
];

function font(weight: number, size: number, italic = false) {
  return `${italic ? "italic " : ""}${weight} ${size}px "Be Vietnam Pro", "Segoe UI", Arial, sans-serif`;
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

function scoreColor(score: number | null): string {
  if (score === null) return MUTED;
  if (score >= 8) return "#15803d";
  if (score >= 6.5) return "#1d4ed8";
  if (score >= 5) return "#b45309";
  return "#b91c1c";
}

/** Các buổi đưa lên ảnh: chỉ buổi học sinh được điểm danh (giống bảng ở cửa sổ lịch sử). */
export function monthlyImageItems(h: AttendanceStudentHistory) {
  return h.items.filter((i) => i.status !== null);
}

/**
 * Ảnh tổng kết tháng của một học sinh (gửi phụ huynh qua Zalo): tiêu đề, 4 ô thống kê như cửa sổ lịch sử,
 * bảng các buổi đã điểm danh kèm điểm BTVN và nhận xét.
 */
export async function renderMonthlyReport(h: AttendanceStudentHistory, scale = 2): Promise<HTMLCanvasElement> {
  await document.fonts?.ready;
  const s = monthlyStats(h.items);
  const items = monthlyImageItems(h);
  const tableW = WIDTH - 2 * PAD;
  const widths = COLS.map(([, w]) => w);
  widths[widths.length - 1] = tableW - widths.reduce((a, b) => a + b, 0);

  // Đo trước để biết chiều cao từng dòng (nội dung và nhận xét tự xuống dòng)
  const measure = document.createElement("canvas").getContext("2d");
  if (!measure) throw new Error("Trình duyệt không hỗ trợ vẽ ảnh.");
  measure.font = font(400, 13);
  const rows = items.map((i) => {
    const topic = wrap(measure, i.topic ?? "—", widths[1]! - 2 * CELL_PAD);
    const note = wrap(measure, i.note ?? "", widths[5]! - 2 * CELL_PAD);
    return { item: i, topic, note, height: Math.max(topic.length, note.length, 1) * LINE + 2 * CELL_PAD };
  });

  const titleTop = PAD;
  const lineY = titleTop + 60;
  const tilesTop = lineY + 18;
  const tileH = 70;
  const tableTop = tilesTop + tileH + 20;
  const headerH = 32;
  const bodyH = rows.length ? rows.reduce((a, r) => a + r.height, 0) : 44;
  const tableBottom = tableTop + headerH + bodyH;
  const height = tableBottom + 14 + 32 + PAD - 8;

  const canvas = document.createElement("canvas");
  canvas.width = WIDTH * scale;
  canvas.height = Math.ceil(height * scale);
  const ctx = canvas.getContext("2d");
  if (!ctx) throw new Error("Trình duyệt không hỗ trợ vẽ ảnh.");
  ctx.scale(scale, scale);
  ctx.fillStyle = "#ffffff";
  ctx.fillRect(0, 0, WIDTH, height);

  // Tiêu đề
  ctx.textAlign = "left";
  ctx.textBaseline = "top";
  ctx.font = font(800, 22);
  ctx.fillStyle = TEXT;
  ctx.fillText(`TỔNG KẾT THÁNG ${String(h.month).padStart(2, "0")}/${h.year}`, PAD, titleTop);
  ctx.font = font(600, 14);
  ctx.fillStyle = "#475467";
  ctx.fillText(`Học sinh: ${h.fullName}  ·  Lớp: ${h.classroomName}`, PAD, titleTop + 34);
  ctx.fillStyle = TEAL;
  ctx.fillRect(PAD, lineY, tableW, 2);

  // 4 ô thống kê
  const tiles: { label: string; value: string; sub: string; color: string }[] = [
    {
      label: "ĐTB tháng",
      value: s.average === null ? "—" : formatScoreValue(s.average),
      sub: h.classRank ? `Hạng ${h.classRank}/${h.rankedCount} lớp` : "Chưa xếp hạng",
      color: scoreColor(s.average),
    },
    {
      label: "Cao nhất / thấp nhất",
      value: s.max === null ? "—" : `${formatScoreValue(s.max)} / ${formatScoreValue(s.min)}`,
      sub: `${s.scored} buổi có điểm`,
      color: "#1d4ed8",
    },
    { label: "Hoàn thành BTVN", value: s.homeworkRate === null ? "—" : `${s.homeworkRate}%`, sub: "Xuất sắc + Đạt", color: "#15803d" },
    {
      label: "Chuyên cần",
      value: s.attendanceRate === null ? "—" : `${s.attendanceRate}%`,
      sub: `${s.attended}/${s.marked} buổi có mặt`,
      color: "#0e7490",
    },
  ];
  const tileGap = 12;
  const tileW = (tableW - 3 * tileGap) / 4;
  tiles.forEach((t, idx) => {
    const x = PAD + idx * (tileW + tileGap);
    roundRect(ctx, x, tilesTop, tileW, tileH, 8);
    ctx.fillStyle = "#fcfcfd";
    ctx.fill();
    ctx.strokeStyle = BORDER;
    ctx.lineWidth = 1;
    ctx.stroke();
    ctx.fillStyle = t.color;
    ctx.fillRect(x, tilesTop + 6, 4, tileH - 12);
    ctx.textAlign = "left";
    ctx.textBaseline = "top";
    ctx.font = font(500, 12);
    ctx.fillStyle = MUTED;
    ctx.fillText(t.label, x + 14, tilesTop + 9);
    ctx.font = font(800, 20);
    ctx.fillStyle = t.color;
    ctx.fillText(t.value, x + 14, tilesTop + 26);
    ctx.font = font(500, 11);
    ctx.fillStyle = MUTED;
    ctx.fillText(t.sub, x + 14, tilesTop + 52);
  });

  // Bảng từng buổi
  ctx.fillStyle = "#f0fdfa";
  ctx.fillRect(PAD, tableTop, tableW, headerH);
  ctx.font = font(700, 13);
  ctx.fillStyle = TEAL;
  ctx.textBaseline = "middle";
  let cx = PAD;
  COLS.forEach(([title], idx) => {
    ctx.textAlign = idx === 4 ? "center" : "left";
    ctx.fillText(title, idx === 4 ? cx + widths[idx]! / 2 : cx + CELL_PAD, tableTop + headerH / 2);
    cx += widths[idx]!;
  });

  let y = tableTop + headerH;
  if (!rows.length) {
    ctx.font = font(400, 13, true);
    ctx.fillStyle = MUTED;
    ctx.textAlign = "center";
    ctx.fillText("Chưa có buổi điểm danh nào trong tháng này.", PAD + tableW / 2, y + 22);
  }
  rows.forEach((r, rowIdx) => {
    if (rowIdx % 2 === 1) {
      ctx.fillStyle = "#fcfcfd";
      ctx.fillRect(PAD, y, tableW, r.height);
    }
    const top = y + CELL_PAD;
    const firstMid = top + LINE / 2;
    let x = PAD;
    ctx.textBaseline = "middle";
    ctx.textAlign = "left";
    // Ngày
    ctx.font = font(600, 13);
    ctx.fillStyle = TEXT;
    ctx.fillText(formatReportDate(r.item.sessionDate), x + CELL_PAD, firstMid);
    x += widths[0]!;
    // Nội dung
    ctx.font = font(400, 13);
    r.topic.forEach((line, i) => ctx.fillText(line, x + CELL_PAD, firstMid + i * LINE));
    x += widths[1]!;
    // Điểm danh (nhãn màu)
    const style = ATTENDANCE_REPORT_STYLE[r.item.status ?? "NONE"];
    ctx.font = font(700, 12);
    const pillW = ctx.measureText(style.label).width + 16;
    roundRect(ctx, x + CELL_PAD, firstMid - 11, pillW, 22, 11);
    ctx.fillStyle = style.bg;
    ctx.fill();
    ctx.strokeStyle = style.border;
    ctx.stroke();
    ctx.fillStyle = style.fg;
    ctx.fillText(style.label, x + CELL_PAD + 8, firstMid);
    x += widths[2]!;
    // BTVN
    ctx.font = font(500, 13);
    ctx.fillStyle = TEXT;
    ctx.fillText(homeworkOptions.find((o) => o.value === r.item.homeworkStatus)?.label ?? "—", x + CELL_PAD, firstMid);
    x += widths[3]!;
    // Điểm
    ctx.font = font(800, 14);
    ctx.fillStyle = scoreColor(r.item.homeworkScore);
    ctx.textAlign = "center";
    ctx.fillText(r.item.homeworkScore === null ? "—" : formatScoreValue(r.item.homeworkScore), x + widths[4]! / 2, firstMid);
    x += widths[4]!;
    // Nhận xét
    ctx.textAlign = "left";
    ctx.font = font(400, 13);
    ctx.fillStyle = TEXT;
    r.note.forEach((line, i) => ctx.fillText(line, x + CELL_PAD, firstMid + i * LINE));
    y += r.height;
    ctx.fillStyle = BORDER;
    ctx.fillRect(PAD, y - 1, tableW, 1);
  });
  ctx.strokeStyle = BORDER;
  ctx.lineWidth = 1;
  ctx.strokeRect(PAD + 0.5, tableTop + 0.5, tableW - 1, tableBottom - tableTop - 1);

  // Chân trang
  const footY = tableBottom + 14;
  ctx.fillStyle = BORDER;
  ctx.fillRect(PAD, footY, tableW, 1);
  ctx.textBaseline = "middle";
  ctx.font = font(500, 12);
  ctx.fillStyle = MUTED;
  ctx.textAlign = "left";
  ctx.fillText("Trung tâm Luyện thi Toán SClass", PAD, footY + 16);
  ctx.textAlign = "right";
  ctx.fillStyle = "#475467";
  ctx.fillText("Trân trọng cảm ơn Quý Phụ huynh!", WIDTH - PAD, footY + 16);
  return canvas;
}
