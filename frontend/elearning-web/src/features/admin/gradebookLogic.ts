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
const BORDER = "#d7deea";
const MARGIN = 28;
const NAME_W = 210;
const DAY_W = 54;
const SUM_W = 92;
const ROW_H = 34;
const MEDALS = [
  { bg: "#fef3c7", border: "#f59e0b", text: "#92400e" },
  { bg: "#f1f5f9", border: "#94a3b8", text: "#334155" },
  { bg: "#ffedd5", border: "#fb923c", text: "#9a3412" },
];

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
  const tableW = NAME_W + book.sessions.length * DAY_W + sums.length * SUM_W;
  const width = Math.max(720, tableW + MARGIN * 2);
  const left = (width - tableW) / 2;
  const topH = 64;
  const headH = 40;
  const height =
    MARGIN + 74 + topH + 20 + headH + rows.length * ROW_H + 52 + MARGIN;

  const canvas = document.createElement("canvas");
  canvas.width = width * scale;
  canvas.height = height * scale;
  const ctx = canvas.getContext("2d");
  if (!ctx) throw new Error("Trình duyệt không hỗ trợ vẽ ảnh.");
  ctx.scale(scale, scale);
  ctx.fillStyle = "#ffffff";
  ctx.fillRect(0, 0, width, height);
  ctx.textBaseline = "middle";

  const text = (
    s: string,
    x: number,
    y: number,
    font: string,
    color = "#0f172a",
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
  text(
    `Lớp ${book.classroomName} · ${book.sessions.length} buổi học · ${book.students.length} học sinh · Điểm TB lớp: ${score(book.classAverage, true)}`,
    width / 2,
    y + 50,
    "500 14px",
    "#475569",
  );
  y += 74;

  // Top 3 (đồng hạng ghép tên)
  const boxW = (tableW - 24) / 3;
  [1, 2, 3].forEach((k, i) => {
    const { winners, tied } = topRank(book.students, k);
    const x = left + i * (boxW + 12);
    const medal = MEDALS[i]!;
    ctx.fillStyle = medal.bg;
    ctx.strokeStyle = medal.border;
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.roundRect(x, y, boxW, topH, 12);
    ctx.fill();
    ctx.stroke();
    ctx.beginPath();
    ctx.fillStyle = medal.border;
    ctx.arc(x + 28, y + topH / 2, 16, 0, Math.PI * 2);
    ctx.fill();
    text(String(k), x + 28, y + topH / 2 + 1, "800 16px", "#ffffff");
    text(`TOP ${k}`, x + 54, y + 20, "700 11px", medal.text, "left");
    const names =
      winners.map((w) => w.fullName).join(", ") ||
      (tied ? options.tiedText : options.noRankText);
    const nameFont = winners.length ? "700 14px" : "500 12.5px";
    ctx.font = `${nameFont} ${FONT}`;
    let shown = names;
    while (ctx.measureText(shown).width > boxW - 150 && shown.length > 4)
      shown = `${shown.slice(0, -2)}…`;
    text(
      shown,
      x + 54,
      y + 42,
      nameFont,
      winners.length ? "#0f172a" : "#64748b",
      "left",
    );
    text(
      winners.length ? score(winners[0]!.monthScore, true) : "—",
      x + boxW - 14,
      y + 28,
      "800 18px",
      NAVY,
      "right",
    );
    text("ĐIỂM THÁNG", x + boxW - 14, y + 48, "600 9px", "#64748b", "right");
  });
  y += topH + 20;

  // Bảng
  const cols: { w: number; label: string }[] = [
    { w: NAME_W, label: "HỌ VÀ TÊN" },
    ...book.sessions.map((s) => ({
      w: DAY_W,
      label: shortDate(s.sessionDate),
    })),
    ...sums.map((label) => ({ w: SUM_W, label })),
  ];
  ctx.fillStyle = NAVY;
  ctx.fillRect(left, y, tableW, headH);
  let x = left;
  cols.forEach((c, i) => {
    if (i === 0)
      text(c.label, x + 12, y + headH / 2, "700 12px", "#ffffff", "left");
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

  rows.forEach((r, i) => {
    ctx.fillStyle = i % 2 ? "#f8fafc" : "#ffffff";
    ctx.fillRect(left, y, tableW, ROW_H);
    x = left;
    text(r.fullName, x + 12, y + ROW_H / 2, "700 13.5px", "#0f172a", "left");
    x += NAME_W;
    r.cells.forEach((cell) => {
      if (isAbsent(cell)) {
        ctx.fillStyle = "#fff1f2";
        ctx.fillRect(x, y, DAY_W, ROW_H);
        text("V", x + DAY_W / 2, y + ROW_H / 2, "700 13px", RED);
      } else {
        const v = cellAverage(cell);
        text(
          score(v),
          x + DAY_W / 2,
          y + ROW_H / 2,
          "500 13px",
          v != null && v < 5 ? RED : v == null ? "#94a3b8" : "#0f172a",
        );
      }
      x += DAY_W;
    });
    const cellsRight: [string, string][] = [
      [score(r.sessionAverage, true), "#0f172a"],
      ...(options.showFinal
        ? [[score(r.finalScore), "#0f172a"] as [string, string]]
        : []),
      [
        score(r.monthScore, true),
        r.monthScore != null && r.monthScore < 5 ? RED : NAVY,
      ],
    ];
    cellsRight.forEach(([s, color]) => {
      text(s, x + SUM_W / 2, y + ROW_H / 2, "800 13.5px", color);
      x += SUM_W;
    });
    if (r.rank) {
      const medal =
        r.rank <= 3 ? MEDALS[r.rank - 1]! : { bg: "#f1f5f9", text: "#334155" };
      ctx.fillStyle = medal.bg;
      ctx.beginPath();
      ctx.arc(x + SUM_W / 2, y + ROW_H / 2, 12, 0, Math.PI * 2);
      ctx.fill();
      text(
        String(r.rank),
        x + SUM_W / 2,
        y + ROW_H / 2 + 1,
        "800 12.5px",
        medal.text,
      );
    } else text("—", x + SUM_W / 2, y + ROW_H / 2, "500 13px", "#94a3b8");
    ctx.strokeStyle = BORDER;
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.moveTo(left, y + ROW_H);
    ctx.lineTo(left + tableW, y + ROW_H);
    ctx.stroke();
    y += ROW_H;
  });
  ctx.strokeStyle = BORDER;
  ctx.strokeRect(
    left,
    y - rows.length * ROW_H - headH,
    tableW,
    rows.length * ROW_H + headH,
  );

  text(
    "Điểm từng buổi = trung bình KTĐG và BTVN · V = vắng · Điểm tháng = (Điểm TB buổi + Điểm KT tháng) / 2;",
    width / 2,
    y + 20,
    "italic 12px",
    "#64748b",
  );
  text(
    "chưa có KT tháng thì Điểm tháng = Điểm TB buổi và xếp sau các bạn đã có KT tháng.",
    width / 2,
    y + 38,
    "italic 12px",
    "#64748b",
  );
  return canvas;
}
