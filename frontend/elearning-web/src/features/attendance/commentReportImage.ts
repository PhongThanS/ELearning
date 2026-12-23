import type { AttendanceStudentHistory } from "../../types/api";
import i18n from "../../i18n";
import { wrap } from "./dailyReport";
import {
  REPORT_ATTENDANCE,
  buildMonthlyCommentReport,
  formatReportScore,
  formatUpdatedAt,
  isLowScore,
  reportDay,
  reportPills,
  type ColorSet,
  type MonthlyReportScores,
  type MonthlyReportTone,
} from "./commentReportData";

const WIDTH = 1240;
const PAD = 42;
const LINE = 23;
const CELL_X = 14;
const CELL_Y = 12;
const HEAD_ROW = 46;
const PILL_H = 36;
/** Tỉ lệ cột giống bảng trên màn hình; Nhận xét lấy phần còn lại. */
const COLUMN_SHARES = [0.12, 0.24, 0.13, 0.09, 0.09];
const COLUMN_KEYS = ["colDate", "colTopic", "colAttendance", "colAssessment", "colHomework", "colComment"];

/** `line`: khung ngoài; `thLine`: vạch và khung của hàng đầu bảng. Vạch trong thân bảng dùng CELL_LINE. */
const TONES = {
  navy: { th: "#0c2363", thText: "#ffffff", thLine: "#143b87", line: "#c9d3ea", even: "#f3f6fc" },
  teal: { th: "#f0fdfa", thText: "#0f766e", thLine: "#99f6e4", line: "#99f6e4", even: "#fafafa" },
} as const;
const CELL_LINE = "#e2e8f0";
/** Khoảng cách giữa số thứ tự và tên bài. */
const NUM_GAP = 6;

const font = (weight: number, size: number) => `${weight} ${size}px "Be Vietnam Pro", "Segoe UI", Arial, sans-serif`;

function pill(ctx: CanvasRenderingContext2D, x: number, y: number, w: number, h: number, c: ColorSet, text: string) {
  ctx.beginPath();
  ctx.roundRect(x, y, w, h, h / 2);
  ctx.fillStyle = c.bg;
  ctx.fill();
  ctx.strokeStyle = c.border;
  ctx.lineWidth = 1.5;
  ctx.stroke();
  ctx.fillStyle = c.fg;
  ctx.textAlign = "center";
  ctx.fillText(text, x + w / 2, y + h / 2 + 1);
}

/** Ảnh báo cáo nhận xét tháng gửi phụ huynh: cùng số liệu, thứ tự và màu với bảng trên màn hình. */
export async function renderMonthlyCommentReport(
  history: AttendanceStudentHistory,
  scores: MonthlyReportScores,
  tone: MonthlyReportTone,
  updatedAt: Date,
  scale = 2,
): Promise<HTMLCanvasElement> {
  const t = i18n.t.bind(i18n);
  // Chữ chưa hiện trên trang thì trình duyệt chưa tải: nạp trước các độ đậm dùng trong ảnh
  await Promise.all([400, 500, 600, 700].map((w) => document.fonts?.load(font(w, 16), "aỆ")));
  const canvas = document.createElement("canvas");
  const ctx = canvas.getContext("2d");
  if (!ctx) throw new Error("Trình duyệt không hỗ trợ vẽ ảnh.");

  const data = buildMonthlyCommentReport(history, scores);
  const style = TONES[tone];
  const tableW = WIDTH - 2 * PAD;
  const widths = COLUMN_SHARES.map((share) => Math.round(tableW * share));
  widths.push(tableW - widths.reduce((a, b) => a + b, 0));

  // Đo trước: tiêu đề phụ, hàng nhãn và từng dòng tự xuống dòng
  ctx.font = font(700, 15);
  const tagW = ctx.measureText(t("monthlyReport.tag")).width + 40;
  ctx.font = font(500, 16);
  const subtitle = wrap(
    ctx,
    t("monthlyReport.subtitle", {
      name: history.fullName,
      className: history.classroomName,
      userName: history.userName,
      time: formatUpdatedAt(updatedAt),
    }),
    tableW - tagW - 24,
  );
  const headH = 26 + 36 + 8 + subtitle.length * LINE + 20;

  ctx.font = font(700, 15);
  let pillX = PAD;
  let pillY = headH + 20;
  const pills = reportPills(data, tone).map((p) => {
    const text = `${t(`monthlyReport.${p.key}`)}: ${p.value}`;
    const w = ctx.measureText(text).width + 34;
    if (pillX + w > WIDTH - PAD) {
      pillX = PAD;
      pillY += PILL_H + 10;
    }
    const box = { x: pillX, y: pillY, w, text, colors: p.colors };
    pillX += w + 10;
    return box;
  });
  const tableTop = pillY + PILL_H + 20;

  const rows = data.rows.map((item, index) => {
    ctx.font = font(600, 15);
    const num = `${index + 1}.`;
    const numW = ctx.measureText(num).width + NUM_GAP;
    const topic = wrap(ctx, item.topic ?? "—", widths[1]! - 2 * CELL_X, numW);
    ctx.font = font(400, 15);
    const note = wrap(ctx, item.note ?? "", widths[5]! - 2 * CELL_X);
    return { item, num, numW, topic, note, height: Math.max(topic.length, note.length, 2) * LINE + 2 * CELL_Y };
  });
  const bodyH = rows.length ? rows.reduce((sum, r) => sum + r.height, 0) : 60;
  const tableBottom = tableTop + HEAD_ROW + bodyH;
  const height = tableBottom + 22 + 44;

  canvas.width = WIDTH * scale;
  canvas.height = Math.ceil(height * scale);
  ctx.scale(scale, scale);
  ctx.fillStyle = "#ffffff";
  ctx.fillRect(0, 0, WIDTH, height);
  ctx.textBaseline = "middle";

  // Đầu báo cáo
  if (tone === "navy") {
    const gradient = ctx.createLinearGradient(0, 0, WIDTH, 0);
    gradient.addColorStop(0, "#07153b");
    gradient.addColorStop(0.45, "#0c2363");
    gradient.addColorStop(1, "#143b87");
    ctx.fillStyle = gradient;
    ctx.fillRect(0, 0, WIDTH, headH);
    ctx.fillStyle = "#00d2ff";
    ctx.fillRect(0, headH - 3, WIDTH, 3);
  } else {
    ctx.fillStyle = "#0f766e";
    ctx.fillRect(PAD, headH - 3, tableW, 3);
  }
  ctx.textAlign = "left";
  ctx.font = font(700, 28);
  ctx.fillStyle = tone === "navy" ? "#ffffff" : "#0f172a";
  ctx.fillText(t("monthlyReport.title", { month: history.month, year: history.year }), PAD, 26 + 18, tableW - tagW - 24);
  ctx.font = font(500, 16);
  ctx.fillStyle = tone === "navy" ? "#c7d2fe" : "#475569";
  subtitle.forEach((line, i) => ctx.fillText(line, PAD, 26 + 36 + 8 + LINE / 2 + i * LINE));
  ctx.beginPath();
  ctx.roundRect(WIDTH - PAD - tagW, headH / 2 - 20, tagW, 40, 10);
  ctx.fillStyle = tone === "navy" ? "rgba(255,255,255,0.12)" : "#0f766e";
  ctx.fill();
  if (tone === "navy") {
    ctx.strokeStyle = "rgba(0,210,255,0.6)";
    ctx.lineWidth = 1;
    ctx.stroke();
  }
  ctx.font = font(700, 15);
  ctx.fillStyle = "#ffffff";
  ctx.textAlign = "center";
  ctx.fillText(t("monthlyReport.tag"), WIDTH - PAD - tagW / 2, headH / 2 + 1);

  pills.forEach((p) => pill(ctx, p.x, p.y, p.w, PILL_H, p.colors, p.text));

  // Bảng
  const lefts = widths.map((_, i) => PAD + widths.slice(0, i).reduce((a, b) => a + b, 0));
  const drawCell = (column: number, text: string, y: number, left: boolean, offset = 0) => {
    ctx.textAlign = left ? "left" : "center";
    ctx.fillText(text, left ? lefts[column]! + CELL_X + offset : lefts[column]! + widths[column]! / 2, y, widths[column]! - 8 - offset);
  };
  ctx.fillStyle = style.th;
  ctx.fillRect(PAD, tableTop, tableW, HEAD_ROW);
  ctx.fillStyle = style.thText;
  COLUMN_KEYS.forEach((key, i) => drawCell(i, t(`monthlyReport.${key}`), tableTop + HEAD_ROW / 2, i === 1 || i === 5));

  let y = tableTop + HEAD_ROW;
  if (!rows.length) {
    ctx.font = font(500, 15);
    ctx.fillStyle = "#64748b";
    ctx.textAlign = "center";
    ctx.fillText(t("monthlyReport.empty"), WIDTH / 2, y + bodyH / 2);
  }
  rows.forEach((r, index) => {
    if (index % 2 === 1) {
      ctx.fillStyle = style.even;
      ctx.fillRect(PAD, y, tableW, r.height);
    }
    const middle = y + r.height / 2;
    const { day, weekday } = reportDay(r.item.sessionDate);
    ctx.fillStyle = "#0f172a";
    ctx.font = font(700, 15);
    drawCell(0, day, middle - 11, false);
    ctx.fillStyle = "#64748b";
    ctx.font = font(400, 13);
    drawCell(0, weekday, middle + 11, false);

    const lineY = (lines: string[], i: number) => middle + (i - (lines.length - 1) / 2) * LINE;
    const block = (lines: string[], column: number, firstOffset = 0) =>
      lines.forEach((line, i) => drawCell(column, line, lineY(lines, i), true, i === 0 ? firstOffset : 0));
    ctx.font = font(600, 15);
    ctx.fillStyle = "#94a3b8";
    drawCell(1, r.num, lineY(r.topic, 0), true);
    ctx.fillStyle = "#0f172a";
    block(r.topic, 1, r.numW);
    ctx.fillStyle = "#1e293b";
    ctx.font = font(400, 15);
    block(r.note, 5);

    const attendance = REPORT_ATTENDANCE[r.item.status];
    ctx.font = font(700, 13);
    const w = Math.min(ctx.measureText(attendance.label).width + 24, widths[2]! - 6);
    pill(ctx, lefts[2]! + (widths[2]! - w) / 2, middle - 14, w, 28, attendance, attendance.label);

    ctx.font = font(700, 16);
    [r.item.assessmentScore, r.item.homeworkScore].forEach((score, i) => {
      ctx.fillStyle = isLowScore(score) ? "#e11d48" : "#0f172a";
      drawCell(3 + i, formatReportScore(score), middle, false);
    });
    y += r.height;
    ctx.fillStyle = CELL_LINE;
    ctx.fillRect(PAD, y - 1, tableW, 1);
  });

  // Vạch dọc: đầu bảng và thân bảng khác màu; khung ngoài vẽ sau cùng
  const bodyTop = tableTop + HEAD_ROW;
  lefts.slice(1).forEach((x) => {
    ctx.fillStyle = style.thLine;
    ctx.fillRect(x, tableTop, 1, HEAD_ROW);
    if (!rows.length) return;
    ctx.fillStyle = CELL_LINE;
    ctx.fillRect(x, bodyTop, 1, tableBottom - bodyTop);
  });
  ctx.lineWidth = 1;
  ctx.strokeStyle = style.line;
  ctx.strokeRect(PAD + 0.5, tableTop + 0.5, tableW - 1, tableBottom - tableTop - 1);
  ctx.strokeStyle = style.thLine;
  ctx.strokeRect(PAD + 0.5, tableTop + 0.5, tableW - 1, HEAD_ROW - 1);

  // Chân báo cáo
  ctx.fillStyle = "#e2e8f0";
  ctx.fillRect(PAD, tableBottom + 22, tableW, 1);
  ctx.textAlign = "left";
  ctx.font = font(500, 14);
  ctx.fillStyle = "#64748b";
  ctx.fillText(t("monthlyReport.center"), PAD, tableBottom + 22 + 20);
  return canvas;
}
