import type { AttendanceHistoryItem, AttendanceStudentHistory } from "../../types/api";
import { buildAttendanceReport, renderAttendanceReport, type AttendanceReportStudent } from "./attendanceReport";
import { renderMonthlyCommentReport } from "./commentReportImage";
import { renderDailyReport, type DailyReportRow } from "./dailyReport";
import { renderMonthlyReport } from "./monthlyReportImage";

interface Text { text: string; color: string; x: number; width: number }
interface Rect { color: string; x: number; y: number; w: number; h: number }
interface Pill { bg: string; border: string; right: number }

/** Canvas giả ghi lại chữ, mảng tô và viền kèm màu (jsdom không vẽ được). Độ rộng chữ tính gần đúng theo cỡ chữ. */
function recordCanvas() {
  const texts: Text[] = [];
  const rects: Rect[] = [];
  const strokes: Rect[] = [];
  const pills: Pill[] = [];
  let right = 0;
  let bg = "";
  const width = (text: string, font: string) => text.length * Number(/(\d+)px/.exec(font)?.[1] ?? 10) * 0.59;
  const ctx = {
    font: "",
    fillStyle: "",
    strokeStyle: "",
    lineWidth: 1,
    textAlign: "left",
    textBaseline: "top",
    measureText: (text: string) => ({ width: width(text, ctx.font) }),
    fillText: (text: string, x: number) => texts.push({ text, color: ctx.fillStyle, x, width: width(text, ctx.font) }),
    fillRect: (x: number, y: number, w: number, h: number) => rects.push({ color: ctx.fillStyle, x, y, w, h }),
    strokeRect: (x: number, y: number, w: number, h: number) => strokes.push({ color: ctx.strokeStyle, x, y, w, h }),
    beginPath: () => (right = 0),
    moveTo: () => undefined,
    lineTo: () => undefined,
    arcTo: (x: number) => (right = Math.max(right, x)),
    roundRect: (x: number, _y: number, w: number) => (right = x + w),
    closePath: () => undefined,
    fill: () => (bg = ctx.fillStyle),
    stroke: () => pills.push({ bg, border: ctx.strokeStyle, right }),
    scale: () => undefined,
    createLinearGradient: () => ({ addColorStop: () => undefined }),
  };
  vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockReturnValue(ctx as unknown as null);
  return { texts, rects, strokes, pills, textOf: (text: string) => texts.find((t) => t.text === text)! };
}

afterEach(() => vi.restoreAllMocks());

const item = (over: Partial<AttendanceHistoryItem>): AttendanceHistoryItem => ({
  sessionDate: "2026-12-01",
  topic: "Hàm số",
  status: "PRESENT",
  homeworkStatus: null,
  homeworkScore: null,
  assessmentScore: null,
  note: null,
  ...over,
});

const history: AttendanceStudentHistory = {
  studentId: "s1",
  userName: "hs001",
  fullName: "Nguyễn Văn An",
  parentName: null,
  parentPhone: null,
  classroomName: "2K10T1",
  year: 2026,
  month: 12,
  averageScore: null,
  classRank: null,
  rankedCount: 0,
  items: [item({}), item({ sessionDate: "2026-12-03", status: "UNEXCUSED", homeworkStatus: "DONE" })],
};

describe("ảnh báo cáo điểm danh", () => {
  const students: AttendanceReportStudent[] = (["PRESENT", "LATE", "ONLINE", "EXCUSED", "UNEXCUSED", null] as const).map((status, i) => ({
    order: i + 1,
    fullName: `Học sinh ${i + 1}`,
    status,
  }));

  it("nhãn trạng thái, chữ và đường kẻ dùng màu của file thiết kế (chữ 'Đúng giờ' đậm hơn, D-83), không tô dòng xen kẽ", async () => {
    const canvas = recordCanvas();
    const data = buildAttendanceReport(students, { sortByStatus: true, onlyRecorded: false });
    await renderAttendanceReport({ className: "2K10T1", dateLabel: "Thứ Năm, 17/12/2026", time: "17:24", footerNote: "Lời nhắn" }, data, false);

    const totals = ["Đúng giờ: 1", "Đi muộn: 1", "Online: 1", "Vắng có phép: 1", "Vắng không phép: 1"];
    expect(totals.map((label, i) => [canvas.textOf(label).color, canvas.pills[i]!.bg, canvas.pills[i]!.border])).toEqual([
      ["#15803d", "#f0fdf4", "#86efac"],
      ["#b45309", "#fffbeb", "#fcd34d"],
      ["#7c3aed", "#f5f3ff", "#c4b5fd"],
      ["#0369a1", "#f0f9ff", "#7dd3fc"],
      ["#b91c1c", "#fef2f2", "#fca5a5"],
    ]);
    expect(canvas.textOf("Chưa điểm danh").color).toBe("#94a3b8");
    expect(canvas.textOf("BÁO CÁO ĐIỂM DANH LỚP 2K10T1").color).toBe("#0f172a");
    expect(canvas.textOf("1.").color).toBe("#94a3b8");
    expect(canvas.textOf("Lời nhắn").color).toBe("#334155");
    // Mảng tô: nền trắng, gạch và đầu bảng xanh ngọc, còn lại chỉ là đường kẻ xám
    expect(new Set(canvas.rects.map((r) => r.color))).toEqual(new Set(["#ffffff", "#0f766e", "#f0fdfa", "#e2e8f0"]));
    expect(canvas.rects.filter((r) => r.color === "#e2e8f0").every((r) => r.w === 1 || r.h === 1)).toBe(true);
    // Khung ngoài mỗi bảng: đầu bảng 34 + 3 dòng × 32
    expect(canvas.strokes.filter((s) => s.color === "#99f6e4" && s.h === 34 + 3 * 32)).toHaveLength(2);
  });
});

describe("ảnh báo cáo nhận xét tháng", () => {
  const verticals = (rects: Rect[]) => rects.filter((r) => r.w === 1);

  it("tông navy: vạch dọc đầu bảng chìm vào nền, vạch thân bảng xám nhạt, số thứ tự màu nhạt", async () => {
    const canvas = recordCanvas();
    await renderMonthlyCommentReport(history, { finalScore: null }, "navy", new Date("2026-12-17T10:00:00Z"));

    expect(verticals(canvas.rects).filter((r) => r.color === "#143b87")).toHaveLength(5);
    expect(verticals(canvas.rects).filter((r) => r.color === "#e2e8f0")).toHaveLength(5);
    expect(canvas.strokes.map((s) => s.color)).toEqual(["#c9d3ea", "#143b87"]);
    const num = canvas.textOf("1.");
    const topic = canvas.textOf("Hàm số");
    expect([num.color, topic.color]).toEqual(["#94a3b8", "#0f172a"]);
    expect(topic.x).toBeCloseTo(num.x + num.width + 6);
  });

  it("tông teal giữ vạch xanh ngọc ở đầu bảng; tháng chưa có buổi thì không kẻ vạch thân bảng", async () => {
    const canvas = recordCanvas();
    await renderMonthlyCommentReport({ ...history, items: [] }, { finalScore: null }, "teal", new Date("2026-12-17T10:00:00Z"));
    expect(verticals(canvas.rects).map((r) => r.color)).toEqual(Array(5).fill("#99f6e4"));
  });
});

describe("ảnh báo cáo học tập ngày", () => {
  it("chữ đen dùng #0f172a", async () => {
    const canvas = recordCanvas();
    const row: DailyReportRow = {
      key: "a",
      order: 1,
      lastName: "Nguyễn",
      firstName: "An",
      score: 9,
      attendance: "Có mặt",
      level: null,
      groupComment: "",
      ownComment: "Tốt",
    };
    await renderDailyReport({ date: "2026-12-17", className: "2K10T1", topic: "Hàm số", homework: "Bài 1", deadline: "", attention: "" }, [row]);
    expect(["Bài 1", "Nguyễn An", "9,00", "Tốt"].map((text) => canvas.textOf(text).color)).toEqual(Array(4).fill("#0f172a"));
  });
});

describe("ảnh tổng kết tháng", () => {
  it("nhãn dài nhất 'Vắng không phép' không chạm cột BTVN", async () => {
    const canvas = recordCanvas();
    await renderMonthlyReport(history);
    const label = canvas.textOf("Vắng không phép");
    const homework = canvas.texts[canvas.texts.indexOf(label) + 1]!;
    // Nhãn có lề trong 8px mỗi bên
    expect(homework.x - (label.x + label.width + 8)).toBeGreaterThanOrEqual(8);
  });
});
