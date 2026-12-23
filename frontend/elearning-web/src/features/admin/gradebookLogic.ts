import type {
  ClassGradebook,
  ClassGradebookCell,
  ClassGradebookStudent,
} from "../../types/api";

/** Bộ lọc học viên của bảng điểm lớp. */
export type GradebookFilter = "all" | "low" | "absent" | "noFinal";

export const GRADEBOOK_FILTERS: [GradebookFilter, string][] = [
  ["all", "Tất cả học viên"],
  ["low", "Điểm tháng dưới 5"],
  ["absent", "Nghỉ từ 2 buổi"],
  ["noFinal", "Chưa có điểm KT tháng"],
];

const WEEKDAYS = ["CN", "T2", "T3", "T4", "T5", "T6", "T7"];

/** Nhãn cột buổi: "T3 03/11". */
export function sessionLabel(date: string): string {
  const [y, m, d] = date.split("-").map(Number);
  const weekday = new Date(y!, m! - 1, d!).getDay();
  return `${WEEKDAYS[weekday]} ${String(d).padStart(2, "0")}/${String(m).padStart(2, "0")}`;
}

/** Nhãn ngắn trong ảnh báo cáo: "3/11". */
export function shortDate(date: string): string {
  const [, m, d] = date.split("-").map(Number);
  return `${d}/${m}`;
}

export const isAbsent = (cell: ClassGradebookCell | null) =>
  cell?.status === "EXCUSED" || cell?.status === "UNEXCUSED";

/** Điểm một buổi trong ảnh báo cáo = trung bình KTĐG và BTVN có điểm; null nếu không có điểm. */
export function cellAverage(cell: ClassGradebookCell | null): number | null {
  if (!cell || isAbsent(cell)) return null;
  const values = [cell.assessmentScore, cell.homeworkScore].filter(
    (v): v is number => v != null,
  );
  return values.length
    ? values.reduce((a, b) => a + b, 0) / values.length
    : null;
}

/** Điểm hiển thị: tối đa 2 chữ số thập phân, dấu phẩy. "—" khi chưa có. */
export function score(value: number | null, fixed = false): string {
  if (value == null) return "—";
  const rounded = Math.round(value * 100) / 100;
  return (fixed ? rounded.toFixed(2) : String(rounded)).replace(".", ",");
}

export function filterStudents(
  students: ClassGradebookStudent[],
  keyword: string,
  filter: GradebookFilter,
): ClassGradebookStudent[] {
  const q = keyword.trim().toLocaleLowerCase("vi");
  return students.filter((s) => {
    if (q && !`${s.fullName} ${s.userName}`.toLocaleLowerCase("vi").includes(q))
      return false;
    if (filter === "low") return s.monthScore != null && s.monthScore < 5;
    if (filter === "absent") return s.absences >= 2;
    if (filter === "noFinal") return s.finalScore == null;
    return true;
  });
}

/** Xếp theo hạng (chưa có hạng xuống cuối, giữ STT) hoặc theo STT. */
export function sortStudents(
  students: ClassGradebookStudent[],
  byRank: boolean,
): ClassGradebookStudent[] {
  return [...students].sort(
    (a, b) =>
      (byRank ? (a.rank ?? 999) - (b.rank ?? 999) : 0) || a.order - b.order,
  );
}

/** 12 tháng gần nhất dạng yyyy-MM, mới nhất trước. */
export function recentMonths(now = new Date()): string[] {
  return Array.from({ length: 12 }, (_, i) => {
    const d = new Date(now.getFullYear(), now.getMonth() - i, 1);
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}`;
  });
}

export const monthLabel = (month: string) => {
  const [y, m] = month.split("-").map(Number);
  return `${m}/${y}`;
};

/**
 * Thẻ TOP k của báo cáo tháng. `tied`: hạng k trống vì đồng hạng ở trên (1, 1, 3 thì hạng 2 trống);
 * còn lại là lớp chưa đủ k người được xếp hạng.
 */
export function topRank(students: ClassGradebookStudent[], rank: number) {
  const winners = students.filter((s) => s.rank === rank);
  const above = students.filter((s) => s.rank != null && s.rank < rank).length;
  return { winners, tied: winners.length === 0 && above >= rank };
}

// ======================= Ảnh báo cáo tháng =======================

export interface MonthReportOptions {
  showFinal: boolean;
  /** Chữ trên thẻ hạng không có ai: do đồng hạng ở trên / chưa đủ người có hạng. */
  tiedText: string;
  noRankText: string;
}

const FONT = '"Be Vietnam Pro", "Segoe UI", system-ui, sans-serif';
const NAVY = "#0c2363";
const RED = "#e11d48";
const TEXT = "#0f172a";
const MUTED = "#64748b";
const GRID = "#c9d3ea";
const HEAD_GRID = "#143b87";
const ROW_ALT = "#eef2fb";
const MARGIN = 28;
const NAME_W = 210;
const DAY_W = 54;
const SUM_W = 92;
const ROW_H = 34;
/** Tên trong bảng: lề trái, lề phải và chiều cao một dòng khi tên dài phải xuống dòng. */
const NAME_PAD = 12;
const NAME_PAD_END = 8;
const ROW_NAME_FONT = "700 13.5px";
const ROW_NAME_LINE = 18;
/** Chiều cao một dòng tên trong thẻ TOP; thẻ cao thêm khi tên xuống dòng (đồng hạng). */
const NAME_LINE = 19;
/** Màu ba thẻ TOP và nhãn hạng, cùng giá trị với .mr-top-i / .mr-rank trong gradebook.css. */
const TOPS = [
  { card: ["#fffaeb", "#fdecb4"], border: "#f2d27a", medal: ["#f7c948", "#d69e0b"], label: "#a16207", rankBg: "#fde68a", rankText: "#92400e" },
  { card: ["#f9fafb", "#e6eaef"], border: "#cdd3db", medal: ["#c3cad3", "#8c96a3"], label: MUTED, rankBg: "#e2e8f0", rankText: "#334155" },
  { card: ["#fff5ec", "#f6d6b8"], border: "#e3b48a", medal: ["#e3a06a", "#b06a2c"], label: "#9a4f17", rankBg: "#fed7aa", rankText: "#9a3412" },
] as const;
const OTHER_RANK = { rankBg: ROW_ALT, rankText: NAVY };

/** Ngắt chữ thành các dòng không rộng quá `maxWidth`; từ dài hơn cả dòng thì ngắt giữa từ. Không bỏ chữ nào. */
export function wrapText(
  value: string,
  maxWidth: number,
  measure: (s: string) => number,
): string[] {
  const lines: string[] = [];
  let line = "";
  for (const word of value.split(" ")) {
    const joined = line ? `${line} ${word}` : word;
    if (measure(joined) <= maxWidth) {
      line = joined;
      continue;
    }
    if (line) lines.push(line);
    line = "";
    for (const char of word) {
      if (line && measure(line + char) > maxWidth) {
        lines.push(line);
        line = "";
      }
      line += char;
    }
  }
  if (line) lines.push(line);
  return lines;
}

/** Dải màu theo góc như `linear-gradient(<deg>deg, from, to)` của CSS. */
function angledGradient(
  ctx: CanvasRenderingContext2D,
  box: { x: number; y: number; w: number; h: number },
  deg: number,
  [from, to]: readonly [string, string],
): CanvasGradient {
  const angle = (deg * Math.PI) / 180;
  const dx = Math.sin(angle);
  const dy = -Math.cos(angle);
  const half = (Math.abs(box.w * dx) + Math.abs(box.h * dy)) / 2;
  const cx = box.x + box.w / 2;
  const cy = box.y + box.h / 2;
  const gradient = ctx.createLinearGradient(
    cx - dx * half,
    cy - dy * half,
    cx + dx * half,
    cy + dy * half,
  );
  gradient.addColorStop(0, from);
  gradient.addColorStop(1, to);
  return gradient;
}

/**
 * Vẽ "Báo cáo học tập tháng" của lớp thành canvas (gửi phụ huynh qua Zalo): tiêu đề, top 3, bảng điểm từng buổi
 * (= TB KTĐG và BTVN, V = vắng), điểm TB buổi, KT tháng (tùy chọn), điểm tháng, xếp hạng.
 */
export async function renderMonthReport(
  book: ClassGradebook,
  rows: ClassGradebookStudent[],
  options: MonthReportOptions,
  scale = 2,
): Promise<HTMLCanvasElement> {
  await document.fonts?.ready;
  const sums = [
    "ĐIỂM TB BUỔI",
    ...(options.showFinal ? ["ĐIỂM KT THÁNG"] : []),
    "ĐIỂM THÁNG",
    "XẾP HẠNG",
  ];
  const scoresW = book.sessions.length * DAY_W + sums.length * SUM_W;
  const width = Math.max(720, NAME_W + scoresW + MARGIN * 2);
  const left = MARGIN;
  // Lớp ít buổi: cột tên giãn ra để bảng và ba thẻ TOP rộng bằng khổ ảnh
  const tableW = width - MARGIN * 2;
  const nameW = tableW - scoresW;
  const headH = 40;

  const canvas = document.createElement("canvas");
  const ctx = canvas.getContext("2d");
  if (!ctx) throw new Error("Trình duyệt không hỗ trợ vẽ ảnh.");
  const widthOf = (s: string, font: string) => {
    ctx.font = `${font} ${FONT}`;
    return ctx.measureText(s).width;
  };

  // Ba thẻ TOP: tên (đồng hạng ghép lại) xuống dòng cho đủ, cả ba thẻ cao bằng thẻ nhiều dòng nhất
  const boxW = (tableW - 24) / 3;
  const cards = TOPS.map((colors, i) => {
    const { winners, tied } = topRank(book.students, i + 1);
    const names =
      winners.map((w) => w.fullName).join(", ") ||
      (tied ? options.tiedText : options.noRankText);
    const nameFont = winners.length ? "700 14px" : "500 12.5px";
    const points = winners.length ? score(winners[0]!.monthScore, true) : "—";
    const pointsW = Math.max(
      widthOf(points, "800 18px"),
      widthOf("ĐIỂM THÁNG", "600 9px"),
    );
    const lines = wrapText(names, boxW - 54 - 14 - 10 - pointsW, (s) =>
      widthOf(s, nameFont),
    );
    return { colors, lines, nameFont, points, hasWinner: winners.length > 0 };
  });
  const cardH = (lines: number) => 64 + (lines - 1) * NAME_LINE;
  const topH = Math.max(...cards.map((c) => cardH(c.lines.length)));

  // Tên dài xuống dòng trong cột họ tên, dòng đó cao thêm
  const bodyRows = rows.map((student) => {
    const lines = wrapText(student.fullName, nameW - NAME_PAD - NAME_PAD_END, (s) =>
      widthOf(s, ROW_NAME_FONT),
    );
    const rowH = ROW_H + Math.max(0, lines.length - 1) * ROW_NAME_LINE;
    return { student, lines, rowH };
  });
  const bodyH = bodyRows.reduce((sum, r) => sum + r.rowH, 0);

  const height = MARGIN + 74 + topH + 20 + headH + bodyH + 52 + MARGIN;

  // Đặt kích thước xóa trạng thái của ctx, nên chỉ vẽ từ đây trở đi
  canvas.width = width * scale;
  canvas.height = height * scale;
  ctx.scale(scale, scale);
  ctx.fillStyle = "#ffffff";
  ctx.fillRect(0, 0, width, height);
  ctx.textBaseline = "middle";

  const text = (
    s: string,
    x: number,
    y: number,
    font: string,
    color = TEXT,
    align: CanvasTextAlign = "center",
  ) => {
    ctx.font = `${font} ${FONT}`;
    ctx.fillStyle = color;
    ctx.textAlign = align;
    ctx.fillText(s, x, y);
  };

  // Tiêu đề
  let y = MARGIN;
  text(
    `BÁO CÁO HỌC TẬP THÁNG ${book.month}/${book.year}`,
    width / 2,
    y + 16,
    "800 24px",
    NAVY,
  );
  const info = `Lớp ${book.classroomName} · ${book.sessions.length} buổi học · ${book.students.length} học sinh · `;
  const average = `Điểm TB lớp: ${score(book.classAverage, true)}`;
  const infoW = widthOf(info, "500 14px");
  const infoX = (width - infoW - widthOf(average, "700 14px")) / 2;
  text(info, infoX, y + 50, "500 14px", MUTED, "left");
  text(average, infoX + infoW, y + 50, "700 14px", NAVY, "left");
  y += 74;

  // Top 3
  cards.forEach(({ colors, lines, nameFont, points, hasWinner }, i) => {
    const x = left + i * (boxW + 12);
    const middle = y + topH / 2;
    ctx.fillStyle = angledGradient(ctx, { x, y, w: boxW, h: topH }, 120, colors.card);
    ctx.strokeStyle = colors.border;
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.roundRect(x, y, boxW, topH, 10);
    ctx.fill();
    ctx.stroke();
    ctx.fillStyle = angledGradient(ctx, { x: x + 12, y: middle - 16, w: 32, h: 32 }, 145, colors.medal);
    ctx.beginPath();
    ctx.arc(x + 28, middle, 16, 0, Math.PI * 2);
    ctx.fill();
    ctx.strokeStyle = "rgba(255, 255, 255, 0.55)";
    ctx.lineWidth = 2.5;
    ctx.beginPath();
    ctx.arc(x + 28, middle, 14.75, 0, Math.PI * 2);
    ctx.stroke();
    text(String(i + 1), x + 28, middle + 1, "800 16px", "#ffffff");
    const labelY = middle - cardH(lines.length) / 2 + 20;
    text(`TOP ${i + 1}`, x + 54, labelY, "700 11px", colors.label, "left");
    lines.forEach((line, n) =>
      text(line, x + 54, labelY + 22 + n * NAME_LINE, nameFont, hasWinner ? "#0f1f47" : MUTED, "left"),
    );
    text(points, x + boxW - 14, middle - 4, "800 18px", NAVY, "right");
    text("ĐIỂM THÁNG", x + boxW - 14, middle + 16, "600 9px", MUTED, "right");
  });
  y += topH + 20;

  // Bảng
  const cols: { w: number; label: string }[] = [
    { w: nameW, label: "HỌ VÀ TÊN" },
    ...book.sessions.map((s) => ({
      w: DAY_W,
      label: shortDate(s.sessionDate),
    })),
    ...sums.map((label) => ({ w: SUM_W, label })),
  ];
  const tableTop = y;
  ctx.fillStyle = NAVY;
  ctx.fillRect(left, y, tableW, headH);
  let x = left;
  cols.forEach((c, i) => {
    if (i === 0)
      text(c.label, x + NAME_PAD, y + headH / 2, "700 12px", "#ffffff", "left");
    else if (c.w === SUM_W) {
      const [a, b] = c.label.includes(" ")
        ? [
            c.label.slice(0, c.label.lastIndexOf(" ")),
            c.label.slice(c.label.lastIndexOf(" ") + 1),
          ]
        : [c.label, ""];
      text(a, x + c.w / 2, y + (b ? 13 : headH / 2), "700 10.5px", "#ffffff");
      if (b) text(b, x + c.w / 2, y + 27, "700 10.5px", "#ffffff");
    } else text(c.label, x + c.w / 2, y + headH / 2, "700 12px", "#ffffff");
    x += c.w;
  });
  y += headH;

  const rowEdges: number[] = [];
  bodyRows.forEach(({ student: r, lines, rowH }, i) => {
    const middle = y + rowH / 2;
    ctx.fillStyle = i % 2 ? ROW_ALT : "#ffffff";
    ctx.fillRect(left, y, tableW, rowH);
    x = left;
    const firstLine = middle - ((lines.length - 1) * ROW_NAME_LINE) / 2;
    lines.forEach((line, n) =>
      text(line, x + NAME_PAD, firstLine + n * ROW_NAME_LINE, ROW_NAME_FONT, TEXT, "left"),
    );
    x += nameW;
    r.cells.forEach((cell) => {
      if (isAbsent(cell)) {
        text("V", x + DAY_W / 2, middle, "700 13px", RED);
      } else {
        const v = cellAverage(cell);
        text(
          score(v),
          x + DAY_W / 2,
          middle,
          "500 13px",
          v != null && v < 5 ? RED : v == null ? "#94a3b8" : TEXT,
        );
      }
      x += DAY_W;
    });
    const cellsRight: [string, string][] = [
      [score(r.sessionAverage, true), TEXT],
      ...(options.showFinal
        ? [[score(r.finalScore), TEXT] as [string, string]]
        : []),
      [
        score(r.monthScore, true),
        r.monthScore != null && r.monthScore < 5 ? RED : NAVY,
      ],
    ];
    cellsRight.forEach(([s, color]) => {
      text(s, x + SUM_W / 2, middle, "800 13.5px", color);
      x += SUM_W;
    });
    if (r.rank) {
      const { rankBg, rankText } = TOPS[r.rank - 1] ?? OTHER_RANK;
      ctx.fillStyle = rankBg;
      ctx.beginPath();
      ctx.arc(x + SUM_W / 2, middle, 12, 0, Math.PI * 2);
      ctx.fill();
      text(
        String(r.rank),
        x + SUM_W / 2,
        middle + 1,
        "800 12.5px",
        rankText,
      );
    } else text("—", x + SUM_W / 2, middle, "500 13px", "#94a3b8");
    y += rowH;
    rowEdges.push(y);
  });

  // Đường kẻ đủ ô, vẽ sau cùng để nền dòng không che
  const drawGrid = (color: string, top: number, bottom: number, rowLines: number[]) => {
    ctx.strokeStyle = color;
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.rect(left, top, tableW, bottom - top);
    let edge = left;
    cols.slice(0, -1).forEach((c) => {
      edge += c.w;
      ctx.moveTo(edge, top);
      ctx.lineTo(edge, bottom);
    });
    rowLines.forEach((lineY) => {
      ctx.moveTo(left, lineY);
      ctx.lineTo(left + tableW, lineY);
    });
    ctx.stroke();
  };
  const bodyTop = tableTop + headH;
  drawGrid(GRID, bodyTop, y, rowEdges.slice(0, -1));
  drawGrid(HEAD_GRID, tableTop, bodyTop, []);

  text(
    "Điểm từng buổi = trung bình KTĐG và BTVN · V = vắng · Điểm tháng = (Điểm TB buổi + Điểm KT tháng) / 2;",
    width / 2,
    y + 20,
    "italic 12px",
    "#334155",
  );
  text(
    "chưa có KT tháng thì Điểm tháng = Điểm TB buổi và xếp sau các bạn đã có KT tháng.",
    width / 2,
    y + 38,
    "italic 12px",
    "#334155",
  );
  return canvas;
}
