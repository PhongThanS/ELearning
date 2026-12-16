/**
 * Báo cáo học tập ngày: dữ liệu + vẽ ảnh PNG bằng canvas (không cần thư viện ngoài).
 * Ảnh dùng để gửi phụ huynh qua Zalo: cả lớp, hoặc từng học sinh (kèm phần đầu báo cáo).
 */

export interface DailyReportInfo {
  /** Ngày học yyyy-MM-dd. */
  date: string;
  className: string;
  topic: string;
  homework: string;
  deadline: string;
  attention: string;
}

export interface DailyReportRow {
  key: string;
  /** Số thứ tự trong báo cáo (giữ nguyên khi chụp riêng một dòng). */
  order: number;
  lastName: string;
  firstName: string;
  score: number | null;
  /** Điểm KTĐG buổi này. */
  assessmentScore?: number | null;
  /** Trạng thái điểm danh hiển thị (Có mặt, Đi muộn, Vắng có phép...). */
  attendance: string;
  /** Màu chữ của ô điểm danh. */
  attendanceColor?: string;
  /** Nhóm phân loại 1..5 (D-47): học sinh cùng nhóm, không có nhận xét riêng thì chung một ô nhận xét. */
  level?: number | null;
  /** Nhận xét chung của nhóm. */
  groupComment: string;
  /** Nhận xét riêng của học sinh. */
  ownComment: string;
}

/** Một đoạn trong ô nhận xét; có nhãn khi ô có cả nhận xét chung và nhận xét riêng. */
export interface CommentPart {
  label?: string;
  text: string;
}

/** Ô nhận xét của một dòng; `rowSpan` > 1 khi gộp nhiều học sinh cùng nhóm. */
export interface CommentCell {
  rowSpan: number;
  parts: CommentPart[];
}

/**
 * Nội dung ô nhận xét của một học sinh: chỉ có một loại thì ghi thẳng;
 * có cả nhận xét chung của nhóm và nhận xét riêng thì tách "Nhận xét chung:" / "Nhận xét riêng:".
 */
export function commentParts(row: Pick<DailyReportRow, "groupComment" | "ownComment">): CommentPart[] {
  const shared = row.groupComment.trim();
  const own = row.ownComment.trim();
  if (shared && own) {
    return [
      { label: "Nhận xét chung:", text: shared },
      { label: "Nhận xét riêng:", text: own },
    ];
  }
  if (own) return [{ text: own }];
  if (shared) return [{ text: shared }];
  return [];
}

/** Dòng gộp được vào ô nhận xét chung của nhóm: thuộc nhóm có nhận xét chung và không có nhận xét riêng. */
function sharesGroupComment(row: DailyReportRow): boolean {
  return Boolean(row.level) && row.groupComment.trim() !== "" && row.ownComment.trim() === "";
}

/**
 * Ô nhận xét theo từng dòng: các dòng liền nhau cùng nhóm, chỉ có nhận xét chung thì gộp thành một ô
 * (dòng đầu giữ ô với `rowSpan`, các dòng sau là null).
 */
export function mergeCommentCells(rows: DailyReportRow[]): (CommentCell | null)[] {
  const cells: (CommentCell | null)[] = [];
  for (let i = 0; i < rows.length; ) {
    const row = rows[i]!;
    let span = 1;
    if (sharesGroupComment(row)) {
      while (
        i + span < rows.length &&
        sharesGroupComment(rows[i + span]!) &&
        rows[i + span]!.level === row.level &&
        rows[i + span]!.groupComment.trim() === row.groupComment.trim()
      ) {
        span++;
      }
    }
    cells.push({ rowSpan: span, parts: commentParts(row) });
    for (let k = 1; k < span; k++) cells.push(null);
    i += span;
  }
  return cells;
}

/**
 * Thứ tự dòng trong báo cáo: theo nhóm 1 → 5 (chưa phân nhóm xuống cuối) để gộp được nhận xét chung;
 * trong nhóm, học sinh không có nhận xét riêng đứng trước. Mỗi phần xếp điểm cao → thấp nếu `byScore`.
 */
export function orderReportRows(rows: DailyReportRow[], byScore: boolean): DailyReportRow[] {
  const sorted = (list: DailyReportRow[]) => (byScore ? sortReportRows(list) : list);
  const levels = [...new Set(rows.map((r) => r.level ?? null))].sort((a, b) => (a ?? 99) - (b ?? 99));
  return levels.flatMap((level) => {
    const inGroup = rows.filter((r) => (r.level ?? null) === level);
    if (level === null) return sorted(inGroup);
    return [...sorted(inGroup.filter((r) => !r.ownComment.trim())), ...sorted(inGroup.filter((r) => r.ownComment.trim()))];
  });
}

/** Màu ô điểm danh theo trạng thái (vắng đỏ, muộn cam, online xanh dương, có mặt xanh lá). */
export const REPORT_ATTENDANCE_COLORS: Record<string, string> = {
  PRESENT: "#2e7d32",
  LATE: "#d97706",
  ONLINE: "#1d4ed8",
  EXCUSED: "#0e7490",
  UNEXCUSED: "#c62828",
};

/** "Nguyễn Thị Minh Hà" → ["Nguyễn Thị Minh", "Hà"]: tên là chữ cuối, còn lại là họ và tên đệm. */
export function splitVietnameseName(fullName: string): [string, string] {
  const parts = fullName.trim().split(/\s+/).filter(Boolean);
  if (parts.length <= 1) return ["", parts[0] ?? ""];
  return [parts.slice(0, -1).join(" "), parts[parts.length - 1]!];
}

/** Điểm hiển thị 2 chữ số thập phân, dấu phẩy: 9.5 → "9,50"; chưa có điểm → "—". */
export function formatReportScore(score: number | null): string {
  return score === null ? "—" : score.toFixed(2).replace(".", ",");
}

/** dd/MM/yyyy từ yyyy-MM-dd. */
export function formatReportDate(date: string): string {
  const [y, m, d] = date.split("-");
  return y && m && d ? `${d}/${m}/${y}` : date;
}

/** Xếp điểm cao → thấp (chưa có điểm xuống cuối), cùng điểm thì theo tên rồi họ. */
export function sortReportRows<T extends { score: number | null; firstName: string; lastName: string }>(rows: T[]): T[] {
  const cmp = (a: string, b: string) => a.localeCompare(b, "vi");
  return [...rows].sort((a, b) => {
    if (a.score !== b.score) {
      if (a.score === null) return 1;
      if (b.score === null) return -1;
      return b.score - a.score;
    }
    return cmp(a.firstName, b.firstName) || cmp(a.lastName, b.lastName);
  });
}

// ---------------------------------------------------------------- vẽ ảnh

const COLORS = {
  title: "#e53935",
  label: "#c62828",
  labelDark: "#1f2937",
  labelGreen: "#2e7d32",
  value: "#111827",
  header: "#2e7d32",
  headerText: "#ffffff",
  rowAlt: "#fbf1e8",
  border: "#cfcfcf",
  muted: "#6b7280",
};

const WIDTH = 1100;
const MARGIN = 24;
type ColumnKey = "order" | "fullName" | "attendance" | "score" | "assessment" | "comment";
type Column = { key: ColumnKey; title: string; width: number; align: "center" | "left" };

/** Cột điểm nào hiện trên báo cáo (ô tích ở cửa sổ báo cáo). */
export interface ReportColumnOptions {
  showHomework: boolean;
  showAssessment: boolean;
}

export const ALL_SCORE_COLUMNS: ReportColumnOptions = { showHomework: true, showAssessment: true };

const FIXED_COLS: Column[] = [
  { key: "order", title: "STT", width: 64, align: "center" },
  { key: "fullName", title: "HỌ VÀ TÊN", width: 230, align: "left" },
  { key: "attendance", title: "ĐIỂM DANH", width: 140, align: "center" },
  { key: "score", title: "ĐIỂM BTVN", width: 115, align: "center" },
  { key: "assessment", title: "ĐIỂM KTĐG", width: 115, align: "center" },
];

/** Các cột của ảnh báo cáo; cột nhận xét (luôn ở cuối) lấy phần còn lại, ẩn cột điểm thì nhận xét rộng ra. */
export function reportColumns(options: ReportColumnOptions): Column[] {
  const cols = FIXED_COLS.filter(
    (c) => (c.key !== "score" || options.showHomework) && (c.key !== "assessment" || options.showAssessment),
  );
  const used = cols.reduce((sum, c) => sum + c.width, 0);
  return [...cols, { key: "comment", title: "NHẬN XÉT", width: WIDTH - 2 * MARGIN - used, align: "left" }];
}
const LINE = 22;
const CELL_PAD_X = 10;
const CELL_PAD_Y = 9;

function font(weight: number, size: number, italic = false) {
  return `${italic ? "italic " : ""}${weight} ${size}px "Be Vietnam Pro", "Segoe UI", Arial, sans-serif`;
}

/** Ngắt dòng theo độ rộng (giữ xuống dòng có sẵn; từ quá dài thì cắt theo ký tự). */
export function wrap(ctx: CanvasRenderingContext2D, text: string, maxWidth: number): string[] {
  const lines: string[] = [];
  for (const paragraph of text.split(/\r?\n/)) {
    let line = "";
    for (const word of paragraph.split(/\s+/).filter(Boolean)) {
      const candidate = line ? `${line} ${word}` : word;
      if (ctx.measureText(candidate).width <= maxWidth) {
        line = candidate;
        continue;
      }
      if (line) lines.push(line);
      line = word;
      while (ctx.measureText(line).width > maxWidth && line.length > 1) {
        let cut = line.length - 1;
        while (cut > 1 && ctx.measureText(line.slice(0, cut)).width > maxWidth) cut--;
        lines.push(line.slice(0, cut));
        line = line.slice(cut);
      }
    }
    lines.push(line);
  }
  return lines.length ? lines : [""];
}

interface Layout {
  height: number;
  draw: (ctx: CanvasRenderingContext2D) => void;
}

function layoutReport(ctx: CanvasRenderingContext2D, info: DailyReportInfo, rows: DailyReportRow[], COLS: Column[]): Layout {
  const colOf = (key: ColumnKey) => COLS.find((c) => c.key === key)!;
  const ops: ((c: CanvasRenderingContext2D) => void)[] = [];
  let y = MARGIN;

  // Tiêu đề
  const title = `BÁO CÁO HỌC TẬP NGÀY ${formatReportDate(info.date)}`;
  ops.push((c) => {
    c.font = font(700, 26);
    c.fillStyle = COLORS.title;
    c.textAlign = "center";
    c.textBaseline = "top";
    c.fillText(title, WIDTH / 2, MARGIN);
  });
  y += 36;
  if (info.className) {
    const yy = y;
    ops.push((c) => {
      c.font = font(500, 15);
      c.fillStyle = COLORS.muted;
      c.textAlign = "center";
      c.fillText(`Lớp ${info.className}`, WIDTH / 2, yy);
    });
    y += 26;
  }
  y += 8;

  // Các dòng thông tin: nhãn căn phải, giá trị in nghiêng đậm, tự xuống dòng
  const labelRight = MARGIN + 190;
  const valueX = labelRight + 24;
  const valueWidth = WIDTH - MARGIN - valueX;
  const infoRows: [string, string, string, string][] = [
    ["NỘI DUNG:", info.topic, COLORS.label, COLORS.title],
    ["BTVN:", info.homework, COLORS.labelDark, COLORS.value],
    ["HẠN NỘP:", info.deadline, COLORS.labelDark, COLORS.value],
    ["CHÚ Ý:", info.attention, COLORS.labelGreen, COLORS.value],
  ];
  for (const [label, value, labelColor, valueColor] of infoRows) {
    ctx.font = font(700, 16, true);
    const lines = wrap(ctx, value || "", valueWidth);
    const yy = y;
    ops.push((c) => {
      c.textAlign = "right";
      c.textBaseline = "top";
      c.font = font(700, 16, true);
      c.fillStyle = labelColor;
      c.fillText(label, labelRight, yy);
      c.textAlign = "left";
      c.fillStyle = valueColor;
      lines.forEach((l, i) => c.fillText(l, valueX, yy + i * LINE));
    });
    y += Math.max(1, lines.length) * LINE + 8;
  }
  y += 8;

  // Tiêu đề bảng
  const headerH = 44;
  const tableTop = y;
  ops.push((c) => {
    c.fillStyle = COLORS.header;
    c.fillRect(MARGIN, tableTop, WIDTH - 2 * MARGIN, headerH);
    c.font = font(700, 15);
    c.fillStyle = COLORS.headerText;
    c.textBaseline = "middle";
    let x = MARGIN;
    for (const col of COLS) {
      c.textAlign = "center";
      c.fillText(col.title, x + col.width / 2, tableTop + headerH / 2);
      x += col.width;
    }
  });
  y += headerH;

  // Các dòng học sinh. Ô nhận xét có thể gộp nhiều dòng (cùng nhóm, chỉ có nhận xét chung)
  const commentCol = COLS.length - 1;
  const commentWidth = COLS[commentCol]!.width - 2 * CELL_PAD_X;
  const cells = mergeCommentCells(rows);
  const heights = rows.map((row) => {
    ctx.font = font(700, 15);
    const attendanceLines = wrap(ctx, row.attendance, colOf("attendance").width - 2 * CELL_PAD_X);
    const nameLines = wrap(ctx, reportFullName(row), colOf("fullName").width - 2 * CELL_PAD_X);
    return Math.max(40, Math.max(nameLines.length, attendanceLines.length, 1) * LINE + 2 * CELL_PAD_Y);
  });
  const commentLines = cells.map((cell, i) => {
    if (!cell) return [];
    const lines: { text: string; weight: number }[] = [];
    for (const part of cell.parts) {
      if (part.label) {
        ctx.font = font(700, 15);
        lines.push(...wrap(ctx, `• ${part.label}`, commentWidth).map((text) => ({ text, weight: 700 })));
      }
      ctx.font = font(400, 15);
      lines.push(...wrap(ctx, part.text, commentWidth).map((text) => ({ text, weight: 400 })));
    }
    // Ô nhận xét cao hơn các dòng nó phủ: nới dòng cuối của khối
    const needed = Math.max(1, lines.length) * LINE + 2 * CELL_PAD_Y;
    const covered = heights.slice(i, i + cell.rowSpan).reduce((a, b) => a + b, 0);
    if (needed > covered) heights[i + cell.rowSpan - 1]! += needed - covered;
    return lines;
  });
  const tops = heights.map((_, i) => y + heights.slice(0, i).reduce((a, b) => a + b, 0));

  rows.forEach((row, index) => {
    const top = tops[index]!;
    const h = heights[index]!;
    ops.push((c) => {
      c.fillStyle = index % 2 === 1 ? COLORS.rowAlt : "#ffffff";
      c.fillRect(MARGIN, top, WIDTH - 2 * MARGIN - COLS[commentCol]!.width, h);
      c.strokeStyle = COLORS.border;
      c.lineWidth = 1;
      c.font = font(700, 15);
      const nameLines = wrap(c, reportFullName(row), colOf("fullName").width - 2 * CELL_PAD_X);
      const attendanceLines = wrap(c, row.attendance, colOf("attendance").width - 2 * CELL_PAD_X);
      const cellOf = (key: ColumnKey): { text: string[]; color?: string } =>
        key === "order"
          ? { text: [String(row.order)] }
          : key === "fullName"
            ? { text: nameLines }
            : key === "attendance"
              ? { text: attendanceLines, color: row.attendanceColor }
              : key === "score"
                ? { text: [formatReportScore(row.score)] }
                : { text: [formatReportScore(row.assessmentScore ?? null)] };
      let x = MARGIN;
      COLS.slice(0, commentCol).forEach((col) => {
        const cell = cellOf(col.key);
        c.strokeRect(x + 0.5, top + 0.5, col.width, h);
        c.font = font(700, 15);
        c.fillStyle = cell.color ?? COLORS.value;
        c.textBaseline = "middle";
        const startY = top + (h - cell.text.length * LINE) / 2 + LINE / 2;
        cell.text.forEach((t, li) => {
          if (col.align === "center") {
            c.textAlign = "center";
            c.fillText(t, x + col.width / 2, startY + li * LINE);
          } else {
            c.textAlign = "left";
            c.fillText(t, x + CELL_PAD_X, startY + li * LINE);
          }
        });
        x += col.width;
      });
    });

    const cell = cells[index];
    if (!cell) return;
    const blockH = heights.slice(index, index + cell.rowSpan).reduce((a, b) => a + b, 0);
    const lines = commentLines[index]!;
    ops.push((c) => {
      const col = COLS[commentCol]!;
      const x = WIDTH - MARGIN - col.width;
      // Ô gộp nhiều dòng để nền trắng; ô một dòng theo màu xen kẽ của dòng
      c.fillStyle = cell.rowSpan > 1 || index % 2 === 0 ? "#ffffff" : COLORS.rowAlt;
      c.fillRect(x, top, col.width, blockH);
      c.strokeStyle = COLORS.border;
      c.lineWidth = 1;
      c.strokeRect(x + 0.5, top + 0.5, col.width, blockH);
      c.fillStyle = COLORS.value;
      c.textAlign = "left";
      c.textBaseline = "middle";
      const startY = top + (blockH - lines.length * LINE) / 2 + LINE / 2;
      lines.forEach((l, li) => {
        c.font = font(l.weight, 15);
        c.fillText(l.text, x + CELL_PAD_X, startY + li * LINE);
      });
    });
  });
  y += heights.reduce((a, b) => a + b, 0);

  y += MARGIN;
  return {
    height: y,
    draw: (c) => {
      c.fillStyle = "#ffffff";
      c.fillRect(0, 0, WIDTH, y);
      ops.forEach((op) => op(c));
    },
  };
}

/** Vẽ báo cáo (cả lớp hoặc một số dòng) thành canvas độ phân giải gấp đôi cho ảnh nét. */
export async function renderDailyReport(
  info: DailyReportInfo,
  rows: DailyReportRow[],
  columns: ReportColumnOptions = ALL_SCORE_COLUMNS,
  scale = 2,
): Promise<HTMLCanvasElement> {
  await document.fonts?.ready;
  const measure = document.createElement("canvas").getContext("2d");
  if (!measure) throw new Error("Trình duyệt không hỗ trợ vẽ ảnh.");
  const layout = layoutReport(measure, info, rows, reportColumns(columns));
  const canvas = document.createElement("canvas");
  canvas.width = WIDTH * scale;
  canvas.height = Math.ceil(layout.height * scale);
  const ctx = canvas.getContext("2d")!;
  ctx.scale(scale, scale);
  layout.draw(ctx);
  return canvas;
}

export function canvasToBlob(canvas: HTMLCanvasElement): Promise<Blob> {
  return new Promise((resolve, reject) =>
    canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error("Không tạo được ảnh."))), "image/png"),
  );
}

/** Chép ảnh vào clipboard (dán thẳng vào Zalo); trả false nếu trình duyệt không cho. */
export async function copyImage(blob: Blob): Promise<boolean> {
  try {
    if (!navigator.clipboard || typeof ClipboardItem === "undefined") return false;
    await navigator.clipboard.write([new ClipboardItem({ "image/png": blob })]);
    return true;
  } catch {
    return false;
  }
}

export function downloadImage(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const a = document.createElement("a");
  a.href = url;
  a.download = fileName;
  document.body.appendChild(a);
  a.click();
  a.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}

/** Họ tên đầy đủ hiển thị trong một cột "HỌ VÀ TÊN". */
export function reportFullName(row: { lastName: string; firstName: string }): string {
  return `${row.lastName} ${row.firstName}`.trim();
}
