import type { ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { studentApi, videosApi } from "../../services/api";
import type { AttendanceStudentHistory, StudentExamItem, StudentHistoryItem } from "../../types/api";
import { StudentAttendancePage } from "../attendance/StudentAttendancePage";
import { HistoryPage } from "../attempts/StudentPages";
import { AssignedExamsCard, AssignedExamsPage } from "./AssignedExams";
import { ExamScoreTable, PracticeLeaderboard, StudyDiary } from "./StudentPortal";
import { LiveSearch } from "./StudentUi";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ user: { fullName: "Nguyễn Văn An", userName: "S202611" }, hasPermission: () => false }) }));

function wrap(node: ReactNode) {
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <MemoryRouter>{node}</MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
}

/** Trả đúng một trang như server. */
const pageOf = <T,>(all: T[], q: Record<string, unknown>) => {
  const { page, pageSize } = q as { page: number; pageSize: number };
  return { items: all.slice((page - 1) * pageSize, page * pageSize), page, pageSize, totalCount: all.length, totalPages: Math.ceil(all.length / pageSize) };
};

const exam = (examId: string, over: Partial<StudentExamItem> = {}): StudentExamItem => ({
  examId, code: `MA-${examId}`, name: `Đề ${examId}`, kind: "GRADED", startAt: null, endAt: null, durationMinutes: 45, questionCount: 10,
  maxAttempts: 1, usedAttempts: 0, remainingAttempts: 1, inProgressAttemptId: null, officialScore: null, availability: "AVAILABLE", ...over,
});

const attempt = (n: number, over: Partial<StudentHistoryItem> = {}): StudentHistoryItem => ({
  attemptId: `a${n}`, examId: `e${n}`, examCode: `C${n}`, examName: `Bài thi ${n}`, attemptNumber: 1, status: "SUBMITTED",
  startedAt: "2026-12-05T01:00:00Z", submittedAt: "2026-12-05T02:00:00Z", scoreVisible: true,
  totalScore: 8, maxScore: 10, percentage: 80, passed: true, pendingManualGrading: false, ...over,
});

afterEach(() => vi.restoreAllMocks());

describe("Các đề được giao", () => {
  const list = [
    exam("nop", { usedAttempts: 1, latestAttemptId: "r1", officialScore: 0, officialMaxScore: 10 }),
    exam("an-diem", { usedAttempts: 1, latestAttemptId: "r2" }),
    exam("ban-moi", { latestAttemptId: "r3" }),
    exam("tre", { availability: "ENDED", endAt: "2026-12-01T00:00:00Z" }),
    exam("dong", { availability: "CLOSED" }),
    exam("sap-mo", { availability: "NOT_STARTED", startAt: "2027-01-01T00:00:00Z" }),
    exam("moi", { endAt: "2030-01-01T10:00:00Z", categoryName: "Hàm số", assignedByName: "Cô Lan", assignedAt: "2026-12-01T03:00:00Z" }),
    exam("dang", { inProgressAttemptId: "ip", availability: "IN_PROGRESS", durationMinutes: 0 }),
  ];
  const row = (name: string) => screen.getByText(name).closest("tr")!;
  const names = () => screen.getAllByRole("row").slice(1).map((r) => r.querySelector("b")!.textContent);

  beforeEach(() => {
    vi.spyOn(studentApi, "classes").mockResolvedValue([{ id: "c1", name: "2K11T1" }] as never);
  });

  it("đủ cột, đề giao sau lên đầu, đúng nút theo trạng thái", async () => {
    vi.spyOn(studentApi, "exams").mockImplementation(async (q) => pageOf(list, q as never));
    wrap(<AssignedExamsPage />);
    await screen.findByText("Đề moi");

    expect(screen.getAllByRole("columnheader").map((h) => h.textContent)).toEqual([
      "STT", "Đề thi", "Giáo viên giao", "Ngày giao", "Hạn nộp", "Thời gian", "Trạng thái", "Điểm", "Thao tác",
    ]);
    expect(names()).toEqual(["Đề moi", "Đề nop", "Đề an-diem", "Đề ban-moi", "Đề tre", "Đề dong", "Đề sap-mo", "Đề dang"]);
    expect(await screen.findByText(/giao cho lớp 2K11T1 • Làm đúng hạn/)).toBeInTheDocument();

    const moi = within(row("Đề moi"));
    expect(moi.getByText("Đề tính điểm • Hàm số • 10 câu")).toBeInTheDocument();
    expect(moi.getByText("Cô Lan")).toBeInTheDocument();
    expect(moi.getByText("Chưa làm")).toBeInTheDocument();
    expect(moi.getByText(/01\/01\/2030/)).toHaveClass("sp-due-warn");
    expect(moi.getByRole("link", { name: "Làm bài" })).toHaveAttribute("href", "/student/exams/moi");

    const dang = within(row("Đề dang"));
    expect(dang.getByText("Đề tính điểm • MA-dang • 10 câu")).toBeInTheDocument();
    expect(dang.queryByText(/0 phút/)).toBeNull();
    expect(dang.getByRole("link", { name: "Tiếp tục làm bài" })).toHaveAttribute("href", "/student/attempts/ip");

    expect(within(row("Đề tre")).getByRole("button", { name: "Đã hết hạn" })).toBeDisabled();
    expect(within(row("Đề dong")).getByText("Đã đóng")).toHaveClass("sp-due-over");

    expect(within(row("Đề nop")).getByText("0 / 10")).toBeInTheDocument();
    expect(within(row("Đề nop")).getByRole("link", { name: "Xem kết quả" })).toHaveAttribute("href", "/student/results/r1");
    expect(within(row("Đề nop")).queryByRole("link", { name: "Làm phiên bản mới" })).toBeNull();
    expect(row("Đề an-diem").querySelector('[data-label="Điểm"]')).toHaveTextContent("—");
    expect(within(row("Đề ban-moi")).getByRole("link", { name: "Làm phiên bản mới" })).toHaveAttribute("href", "/student/exams/ban-moi");
  });

  it("lọc theo trạng thái và tìm khi gõ, xóa chữ thì về đủ danh sách", async () => {
    vi.spyOn(studentApi, "exams").mockImplementation(async (q) => pageOf(list, q as never));
    wrap(<AssignedExamsPage />);
    await screen.findByText("Đề moi");

    await userEvent.click(screen.getByRole("button", { name: "Cần làm" }));
    expect(names()).toEqual(["Đề moi", "Đề dang"]);
    const search = screen.getByRole("searchbox");
    await userEvent.type(search, "hàm");
    expect(names()).toEqual(["Đề moi"]);
    await userEvent.clear(search);
    expect(names()).toEqual(["Đề moi", "Đề dang"]);

    await userEvent.click(screen.getByRole("button", { name: "Đã nộp" }));
    expect(names()).toEqual(["Đề nop", "Đề an-diem", "Đề ban-moi"]);
    await userEvent.click(screen.getByRole("button", { name: "Quá hạn" }));
    expect(names()).toEqual(["Đề tre", "Đề dong"]);
    await userEvent.type(search, "không có");
    expect(screen.getByText("Không có đề nào phù hợp.")).toBeInTheDocument();
  });

  it("hơn 100 đề: xin danh sách được giao, tải đủ các trang; số Cần làm ở trang và ở ô Phòng luyện bằng nhau", async () => {
    const many = Array.from({ length: 130 }, (_, i) => exam(`${i}`, i < 5 ? { usedAttempts: 1 } : {}));
    const exams = vi.spyOn(studentApi, "exams").mockImplementation(async (q) => pageOf(many, q as never));
    wrap(<><AssignedExamsCard /><AssignedExamsPage /></>);

    expect(await screen.findByText("125 đề")).toBeInTheDocument();
    expect(screen.getByText("130 đề")).toBeInTheDocument();
    expect(screen.getByText("125", { selector: ".sp-stat b" })).toBeInTheDocument();
    expect(exams.mock.calls.map(([q]) => q)).toEqual([
      { page: 1, pageSize: 100, assigned: true },
      { page: 2, pageSize: 100, assigned: true },
    ]);
    expect(screen.queryByText(/Chỉ hiện/)).toBeNull();
  });

  it("quá 1.000 đề thì dừng và ghi rõ", async () => {
    const many = Array.from({ length: 1001 }, (_, i) => exam(`${i}`, { usedAttempts: 1 }));
    const exams = vi.spyOn(studentApi, "exams").mockImplementation(async (q) => pageOf(many, q as never));
    wrap(<AssignedExamsPage />);
    expect(await screen.findByText("Chỉ hiện 1.000 đề đầu.", undefined, { timeout: 10_000 })).toBeInTheDocument();
    expect(exams).toHaveBeenCalledTimes(10);
  }, 20_000);
});

describe("Bảng điểm theo đề của tháng", () => {
  it("gộp đủ các trang của tháng; đổi tháng thì tải tháng mới", async () => {
    const all = Array.from({ length: 120 }, (_, i) => attempt(i));
    const history = vi.spyOn(studentApi, "history").mockImplementation(async (q) => {
      const query = q as { month: string };
      return pageOf(query.month === "2026-12" ? all : [attempt(500, { submittedAt: "2026-11-05T02:00:00Z" })], q as never);
    });
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const view = (month: string) => (
      <QueryClientProvider client={client}>
        <MemoryRouter><ExamScoreTable month={month} /></MemoryRouter>
      </QueryClientProvider>
    );
    const { rerender } = render(view("2026-12"));
    expect(await screen.findByText("Bài thi 119")).toBeInTheDocument();
    expect(screen.getAllByRole("row")).toHaveLength(121);
    expect(history.mock.calls.map(([q]) => q)).toEqual([
      { page: 1, pageSize: 100, month: "2026-12" },
      { page: 2, pageSize: 100, month: "2026-12" },
    ]);

    rerender(view("2026-11"));
    expect(await screen.findByText("Bài thi 500")).toBeInTheDocument();
    expect(screen.queryByText("Bài thi 119")).toBeNull();
  });

  it("một trang lỗi: báo lỗi và không hiện bảng thiếu; bấm tải lại thì đủ", async () => {
    let broken = true;
    const all = Array.from({ length: 120 }, (_, i) => attempt(i));
    vi.spyOn(studentApi, "history").mockImplementation(async (q) => {
      if (broken && (q as { page: number }).page === 2) throw new Error("mất mạng");
      return pageOf(all, q as never);
    });
    wrap(<ExamScoreTable month="2026-12" />);
    const retry = await screen.findByRole("button", { name: "Tải lại" });
    expect(screen.queryByRole("table")).toBeNull();
    broken = false;
    await userEvent.click(retry);
    expect(await screen.findByText("Bài thi 119")).toBeInTheDocument();
  });
});

describe("Bảng xếp hạng tháng", () => {
  it("nhãn hạng và ảnh đại diện hình người theo thiết kế", async () => {
    const entry = (rank: number, fullName: string) => ({ rank, studentId: fullName, fullName, examCount: 7, averageScore: 8.25 });
    vi.spyOn(studentApi, "leaderboard").mockResolvedValue({
      year: 2026, month: 12, studentCount: 9, me: null, top: [entry(1, "Lê Minh"), entry(1, "Trần Bình"), entry(3, "Vũ Cường"), entry(4, "Hồ Dung")],
    } as never);
    wrap(<PracticeLeaderboard />);
    expect(await screen.findAllByText("🥇 Hạng 1")).toHaveLength(2);
    expect(screen.getByText("🥉 Hạng 3")).toBeInTheDocument();
    expect(screen.getByText("#4")).toBeInTheDocument();
    const card = within(screen.getByText("Lê Minh").closest<HTMLElement>(".sp-rk")!);
    expect(card.getByText("🧑")).toHaveAttribute("aria-hidden", "true");
    expect(card.queryByText("M")).toBeNull();
    expect(card.getByText("Số đề đã làm: 7 đề")).toBeInTheDocument();
    expect(card.getByText("Điểm trung bình: 8,25")).toBeInTheDocument();
  });
});

const session = (sessionDate: string, over = {}) => ({
  sessionDate, topic: `Bài ${sessionDate}`, status: "PRESENT", homeworkStatus: null, homeworkScore: 9, assessmentScore: 8, note: null, ...over,
});
const diary = {
  studentId: "s1", userName: "S202611", fullName: "Nguyễn Văn An", classroomName: "2K11T1", year: 2026, month: 12,
  parentName: null, parentPhone: null, averageScore: null, classRank: null, rankedCount: 0,
  items: [session("2026-12-02"), session("2026-12-09", { status: "EXCUSED", homeworkScore: 2 }), session("2026-12-16", { note: "Em làm tốt" })],
} as unknown as AttendanceStudentHistory;
const summary = { monthScore: 8.4, finalScore: 7.5, assessmentAverage: 8.17, homeworkAverage: 9.33, rank: 1, studentCount: 3, top: [] };

describe("Trang Thông tin", () => {
  beforeEach(() => {
    vi.spyOn(studentApi, "monthSummary").mockResolvedValue(summary as never);
    vi.spyOn(videosApi, "listForStudent").mockResolvedValue({ items: [], page: 1, pageSize: 100, totalCount: 0, totalPages: 0 });
  });

  it("Xem nhận xét: báo cáo tông teal, điểm lấy từ thẻ Điểm tháng, buổi mới nhất trên cùng, đóng được bằng Esc", async () => {
    wrap(<StudyDiary history={diary} classId="c1" month="2026-12" />);
    await act(async () => undefined);
    await userEvent.click(screen.getByRole("button", { name: "Xem nhận xét" }));

    const dialog = await screen.findByRole("dialog");
    expect(dialog.querySelector(".rp-report")).toHaveClass("rp-teal");
    expect(within(dialog).getByText("TB ĐGĐG: 8,17")).toBeInTheDocument();
    expect(within(dialog).getByText("TB BTVN: 9,33")).toBeInTheDocument();
    expect(within(dialog).getByText("KT tháng: 7,5")).toBeInTheDocument();
    expect([...dialog.querySelectorAll("td.day b")].map((b) => b.textContent)).toEqual(["16/12/2026", "09/12/2026", "02/12/2026"]);
    expect(within(dialog).queryByRole("button", { name: /Zalo/ })).toBeNull();
    expect(dialog.querySelector("svg")).toBeNull();

    await userEvent.keyboard("{Escape}");
    await vi.waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  it("đầu trang có tháng, lớp, học sinh kèm tên đăng nhập; đổi lớp thì tải lại theo lớp", async () => {
    vi.spyOn(studentApi, "classes").mockResolvedValue([{ id: "c1", name: "2K11T1" }, { id: "c2", name: "2K11T2" }] as never);
    vi.spyOn(studentApi, "categoryScores").mockResolvedValue([]);
    vi.spyOn(studentApi, "history").mockImplementation(async (q) => pageOf([] as StudentHistoryItem[], q as never));
    const attendance = vi.spyOn(studentApi, "attendance").mockResolvedValue(diary);
    wrap(<StudentAttendancePage />);

    expect(screen.getByRole("heading", { level: 1, name: "Thông tin học tập" })).toBeInTheDocument();
    expect(screen.getByText("S202611")).toBeInTheDocument();
    await userEvent.selectOptions(await screen.findByRole("combobox", { name: "Lớp" }), "c2");
    expect(await screen.findByRole("heading", { level: 2, name: "Hoạt động & Điểm danh trong tháng" })).toBeInTheDocument();
    expect(attendance.mock.calls.at(-1)![0]).toBe("c2");

    const month = screen.getByRole<HTMLSelectElement>("combobox", { name: "Tháng" });
    const previous = month.options[1]!.value;
    await userEvent.selectOptions(month, previous);
    await vi.waitFor(() => expect(attendance).toHaveBeenLastCalledWith("c2", previous));
    expect(studentApi.monthSummary).toHaveBeenLastCalledWith("c2", previous);
  });
});

describe("Lịch sử thi", () => {
  it("Xem kết quả là liên kết cạnh nút Luyện câu sai; mỗi khung cuộn riêng và vẫn tải được lượt cũ", async () => {
    const graded = Array.from({ length: 25 }, (_, i) => attempt(i, i === 0 ? { status: "IN_PROGRESS", scoreVisible: false, percentage: null } : i === 1 ? { percentage: 100 } : {}));
    vi.spyOn(studentApi, "history").mockImplementation(async (q) => pageOf((q as { kind: string }).kind === "GRADED" ? graded : [], q as never));
    wrap(<HistoryPage />);

    const box = await screen.findByRole("region", { name: "Đề chấm điểm" });
    expect(box).toHaveClass("sp-scroll", "table-card", "table-stack");
    const row = (name: string) => within(within(box).getByText(name).closest("tr")!);
    expect(row("Bài thi 0").getByText("Đang làm")).toHaveClass("b-orange");
    expect(row("Bài thi 0").getByRole("link", { name: "Tiếp tục làm bài" })).toBeInTheDocument();
    expect(row("Bài thi 1").queryByRole("button", { name: "Luyện câu sai" })).toBeNull();
    expect(row("Bài thi 2").getByRole("link", { name: "Xem kết quả" })).toHaveAttribute("href", "/student/results/a2");
    expect(row("Bài thi 2").getByRole("button", { name: "Luyện câu sai" })).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Xem thêm (20/25)" }));
    expect(await within(box).findByText("Bài thi 24")).toBeInTheDocument();
  });
});

describe("LiveSearch", () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it("chỉ báo từ khóa sau khi ngừng gõ; giá trị đổi từ bên ngoài thì ô cập nhật theo", () => {
    const onSearch = vi.fn();
    const { rerender } = render(<LiveSearch value="" onSearch={onSearch} placeholder="Tìm" />);
    const input = screen.getByRole("searchbox", { name: "Tìm" });
    for (const text of ["a", "ab", "abc "]) {
      fireEvent.change(input, { target: { value: text } });
      act(() => void vi.advanceTimersByTime(100));
    }
    expect(onSearch).not.toHaveBeenCalled();
    act(() => void vi.advanceTimersByTime(300));
    expect(onSearch.mock.calls).toEqual([["abc"]]);

    // Trang nhận từ khóa: không xóa phần đang gõ dở
    fireEvent.change(input, { target: { value: "abcd" } });
    rerender(<LiveSearch value="abc" onSearch={onSearch} placeholder="Tìm" />);
    expect(input).toHaveValue("abcd");
    act(() => void vi.advanceTimersByTime(300));
    rerender(<LiveSearch value="abcd" onSearch={onSearch} placeholder="Tìm" />);

    rerender(<LiveSearch value="" onSearch={onSearch} placeholder="Tìm" />);
    expect(input).toHaveValue("");
    act(() => void vi.advanceTimersByTime(300));
    expect(onSearch).toHaveBeenCalledTimes(2);
  });
});

describe("Điện thoại (BUG-A02)", () => {
  const sources = import.meta.glob<string>(["./*.tsx", "../attempts/*.tsx", "../attendance/StudentAttendancePage.tsx", "!../**/*.test.tsx", "!./*.test.tsx"], {
    query: "?raw", import: "default", eager: true,
  });

  it("mọi bảng .table-stack của cổng học viên có kèm .table-card, thiếu thì bảng không gập thành thẻ và trang tràn ngang", () => {
    const wrappers = Object.entries(sources).flatMap(([file, code]) =>
      [...code.matchAll(/className="([^"]*\btable-stack\b[^"]*)"/g)].map((m) => ({ file, classes: m[1]!.split(" ") })),
    );
    expect(wrappers.length).toBeGreaterThanOrEqual(5);
    expect(wrappers.filter((w) => !w.classes.includes("table-card"))).toEqual([]);
  });
});
