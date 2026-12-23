import type { ClassGradebook, ClassGradebookStudent } from "../../types/api";
import { renderMonthReport, wrapText } from "./gradebookLogic";

const student = (over: Partial<ClassGradebookStudent>): ClassGradebookStudent => ({
  userId: "u",
  userName: "hs",
  fullName: "Nguyễn Văn An",
  order: 1,
  cells: [{ status: "PRESENT", assessmentScore: 9, homeworkScore: 9 }],
  sessionAverage: 9,
  finalScore: 9,
  monthScore: 9,
  rank: null,
  absences: 0,
  ...over,
});

const book = (students: ClassGradebookStudent[]) =>
  ({
    classroomName: "2K10T1",
    month: 12,
    year: 2026,
    classAverage: 9,
    sessions: [{ sessionDate: "2026-12-01", topic: null }],
    students,
  }) as unknown as ClassGradebook;

const options = { showFinal: true, tiedText: "Không có (đồng hạng ở trên)", noRankText: "Chưa có" };

/** jsdom không vẽ canvas: ctx giả ghi lại chữ, màu nền, màu viền và dải màu đã dùng. Mỗi ký tự rộng 8px. */
function fakeContext() {
  const log = { texts: [] as { text: string; color: unknown; x: number; y: number }[], fills: [] as unknown[], strokes: [] as unknown[], stops: [] as string[] };
  const ctx = {
    font: "",
    fillStyle: "" as unknown,
    strokeStyle: "" as unknown,
    lineWidth: 1,
    measureText: (s: string) => ({ width: s.length * 8 }),
    fillText: (text: string, x: number, y: number) => log.texts.push({ text, color: ctx.fillStyle, x, y }),
    fillRect: () => log.fills.push(ctx.fillStyle),
    fill: () => log.fills.push(ctx.fillStyle),
    stroke: () => log.strokes.push(ctx.strokeStyle),
    createLinearGradient: () => ({ addColorStop: (_at: number, color: string) => log.stops.push(color) }),
    scale: () => {},
    beginPath: () => {},
    roundRect: () => {},
    strokeRect: () => log.strokes.push(ctx.strokeStyle),
    rect: () => {},
    arc: () => {},
    moveTo: () => {},
    lineTo: () => {},
  };
  vi.spyOn(HTMLCanvasElement.prototype, "getContext").mockReturnValue(ctx as never);
  return log;
}

describe("ảnh báo cáo tháng", () => {
  afterEach(() => vi.restoreAllMocks());

  it("ngắt dòng theo từ, giữ đủ chữ kể cả từ dài hơn cả dòng", () => {
    const measure = (s: string) => s.length;
    expect(wrapText("Trịnh Khánh Mai, Nguyễn Thị Yến", 16, measure)).toEqual(["Trịnh Khánh Mai,", "Nguyễn Thị Yến"]);
    expect(wrapText("An Nguyễn", 4, measure)).toEqual(["An", "Nguy", "ễn"]);
  });

  it("C4: hai bạn đồng hạng 1 hiện đủ cả hai tên và ảnh cao thêm", async () => {
    const log = fakeContext();
    const one = [student({ userId: "1", fullName: "An", rank: 1 }), student({ userId: "2", fullName: "Yến", rank: 2 })];
    const single = await renderMonthReport(book(one), one, options, 1);
    log.texts.length = 0;
    const two = [
      student({ userId: "1", fullName: "Trịnh Khánh Mai", rank: 1 }),
      student({ userId: "2", fullName: "Nguyễn Thị Yến", rank: 1 }),
    ];
    const tied = await renderMonthReport(book(two), [], options, 1);

    const start = log.texts.findIndex((t) => t.text === "TOP 1");
    const end = log.texts.findIndex((t, i) => i > start && t.text === "9,00");
    const names = log.texts.slice(start + 1, end).map((t) => t.text);
    expect(names.length).toBeGreaterThan(1);
    expect(names.join(" ")).toBe("Trịnh Khánh Mai, Nguyễn Thị Yến");
    expect(log.texts.some((t) => t.text.includes("…"))).toBe(false);
    expect(tied.height + 2 * 34).toBeGreaterThan(single.height);
  });

  it("BUG-03: tên dài xuống dòng trong cột họ tên, không đè lên điểm buổi đầu", async () => {
    const log = fakeContext();
    const fullName = "Nguyễn Hoàng Phương Khánh Linh";
    const four = (rows: ClassGradebookStudent[]) => {
      const cells = rows.map((r) => ({ ...r, cells: Array.from({ length: 4 }, () => r.cells[0]!) }));
      const data = book(cells);
      data.sessions = [1, 2, 3, 4].map((d) => ({ sessionDate: `2026-12-0${d}`, topic: null })) as never;
      return [data, cells] as const;
    };
    const [longBook, longRows] = four([student({ userId: "1", fullName }), student({ userId: "2", fullName: "Vũ An" })]);
    const tall = await renderMonthReport(longBook, longRows, options, 1);

    // Phần thân bảng: từ sau tiêu đề cột cuối tới chú thích
    const body = log.texts.slice(log.texts.findIndex((t) => t.text === "HẠNG") + 1);
    const firstScore = body.findIndex((t) => t.text === "9");
    const nameLines = body.slice(0, firstScore);
    expect(nameLines.map((t) => t.text).join(" ")).toBe(fullName);
    // Ô buổi đầu rộng 54px, điểm nằm giữa ô: mép trái của cột là x - 27
    for (const line of nameLines) expect(line.x + line.text.length * 8).toBeLessThan(body[firstScore]!.x - 27);
    // Tên và điểm cùng canh giữa dòng; dòng sau nằm dưới hẳn dòng cuối của tên
    const ys = nameLines.map((t) => t.y);
    expect((ys[0]! + ys.at(-1)!) / 2).toBe(body[firstScore]!.y);
    expect(body.find((t) => t.text === "Vũ An")!.y).toBeGreaterThan(ys.at(-1)! + 17);

    const [shortBook, shortRows] = four([student({ userId: "1", fullName: "An" }), student({ userId: "2", fullName: "Vũ An" })]);
    const normal = await renderMonthReport(shortBook, shortRows, options, 1);
    expect(tall.height).toBeGreaterThan(normal.height);
  });

  it("dùng đúng màu của báo cáo trên màn hình (V18, V19, V20, H12, H13)", async () => {
    const log = fakeContext();
    const rows = [1, 2, 3, 4].map((rank) => student({ userId: String(rank), fullName: `Bạn ${rank}`, rank }));
    rows[3]!.cells = [{ status: "UNEXCUSED", assessmentScore: null, homeworkScore: null }];
    await renderMonthReport(book(rows), rows, options);

    for (const color of ["#fffaeb", "#fdecb4", "#f9fafb", "#e6eaef", "#fff5ec", "#f6d6b8"]) expect(log.stops).toContain(color);
    for (const color of ["#fde68a", "#e2e8f0", "#fed7aa", "#eef2fb"]) expect(log.fills).toContain(color);
    expect(log.fills).not.toContain("#fff1f2");
    expect(log.strokes).toEqual(expect.arrayContaining(["#c9d3ea", "#143b87"]));
    const colorOf = (text: string) => log.texts.find((t) => t.text.startsWith(text))?.color;
    expect(colorOf("V")).toBe("#e11d48");
    expect(colorOf("Lớp 2K10T1")).toBe("#64748b");
    expect(colorOf("Điểm TB lớp")).toBe("#0c2363");
    expect(colorOf("Bạn 1")).toBe("#0f1f47");
    expect(colorOf("Điểm từng buổi")).toBe("#334155");
  });
});
