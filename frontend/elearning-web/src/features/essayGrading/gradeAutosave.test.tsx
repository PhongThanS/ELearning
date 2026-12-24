import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, fireEvent, render, screen } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { useState } from "react";
import { ToastProvider } from "../../components/common/Feedback";
import i18n from "../../i18n";
import { adminApi } from "../../services/api";
import { ApiError } from "../../services/apiClient";
import { userSession } from "../../services/userSession";
import type { ManualGradeResult, ManualGradingItem, Paged } from "../../types/api";
import { ManualGradingTab } from "../exams/ManualGradingTab";
import { PendingEssaysBadge } from "./PendingEssaysBadge";

vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: () => true }) }));

const text = (key: string, params?: object) => i18n.t(`manualGrading.${key}`, { ...params });
const at = (second: number) => `2026-12-24T05:00:${String(second).padStart(2, "0")}.123456Z`;
const paged = <T,>(items: T[], over: Partial<Paged<T>> = {}): Paged<T> => ({ items, page: 1, pageSize: 10, totalCount: items.length, totalPages: items.length ? 1 : 0, ...over });

type Row = ManualGradingItem;
const row = (id: string, over: Partial<Row> = {}): Row =>
  ({
    attemptId: "a1", attemptQuestionId: id, userId: "u1", userName: "an01", fullName: "Nguyễn An", attemptNumber: 1, questionOrder: Number(id.slice(1)), examQuestionId: `e${id}`,
    submittedAt: "2026-12-21T14:00:00Z", content: `Câu ${id}`, contentFormat: "MARKDOWN", maxScore: 1.5, answerText: null, images: [], manualScore: null, manualComment: null,
    manualGradedAt: null, theoryBasis: null, explanation: null, media: {}, ...over,
  }) as Row;

/** Máy chủ giả theo quy tắc tự lưu thật: trùng thì không ghi, giờ chấm khác thì 409. */
function fakeServer(rows: Row[]) {
  let clock = 10;
  let writes = 0;
  const pending = () => rows.filter((r) => r.manualScore === null).length;
  const write = (id: string, score: number, comment: string | null) => {
    writes++;
    Object.assign(rows.find((r) => r.attemptQuestionId === id)!, { manualScore: score, manualComment: comment, manualGradedAt: at(clock++) });
  };
  const list = vi.spyOn(adminApi, "manualGrading").mockImplementation(async (_, q) =>
    paged(rows.filter((r) => q.status === "ALL" || (r.manualScore === null) === (q.status === "PENDING")).map((r) => ({ ...r }))),
  );
  const count = vi.spyOn(adminApi, "essayGradingPendingCount").mockImplementation(async () => (pending() ? 1 : 0));
  const respond = async (attemptId: string, id: string, score: number, comment: string | null, expected: string | null): Promise<ManualGradeResult> => {
    const current = rows.find((r) => r.attemptQuestionId === id)!;
    if (current.manualScore !== score || current.manualComment !== comment) {
      if (current.manualGradedAt !== expected) throw new ApiError(409, "GRADE_CHANGED", "Vừa có điểm mới.", [], null);
      write(id, score, comment);
    }
    return { attemptId, totalScore: 8, maxScore: 10, percentage: 80, passed: true, pendingManualCount: pending(), manualGradedAt: current.manualGradedAt };
  };
  const grade = vi.spyOn(adminApi, "manualGrade").mockImplementation(respond);
  return { list, count, grade, respond, byOther: write, writes: () => writes };
}

function show() {
  let setOpen: (open: boolean) => void = () => undefined;
  const Host = () => {
    const [open, set] = useState(true);
    setOpen = set;
    return open ? <ManualGradingTab examId="e1" /> : <p>Trang khác</p>;
  };
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false, staleTime: 30_000 } } })}>
      <ToastProvider>
        <MemoryRouter>
          <PendingEssaysBadge />
          <Host />
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return { leave: () => act(() => setOpen(false)), back: () => act(() => setOpen(true)) };
}

const wait = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));
const scores = () => screen.getAllByLabelText<HTMLInputElement>(/^Điểm \(tối đa/);
const comments = () => screen.getAllByLabelText<HTMLTextAreaElement>(/^Nhận xét/);
const type = (field: HTMLElement, value: string) => fireEvent.change(field, { target: { value } });
const click = (key: string) => fireEvent.click(screen.getByRole("button", { name: key }));
const offline = () => new ApiError(0, "NETWORK_ERROR", "Mất mạng.", [], null);
/** Đóng tab lúc này thì trình duyệt có hỏi lại không. */
const asksBeforeClosing = () => !window.dispatchEvent(new Event("beforeunload", { cancelable: true }));

beforeEach(() => {
  vi.useFakeTimers({ shouldAdvanceTime: false });
});
afterEach(() => {
  userSession.setUser(null);
  vi.useRealTimers();
  vi.restoreAllMocks();
});

describe("thẻ chấm tự lưu (D-96)", () => {
  it("số request của một câu: gõ liên tục chỉ một lần lưu điểm, một lần lưu nhận xét; không tải lại danh sách, chỉ hỏi số đỏ khi lượt hết câu chờ", async () => {
    const { list, count, grade, writes } = fakeServer([row("q1"), row("q2")]);
    show();
    await wait(10);
    expect([list.mock.calls.length, count.mock.calls.length]).toEqual([1, 1]);

    for (const value of ["1", "1,", "1,2", "1,25"]) {
      type(scores()[0]!, value);
      await wait(300);
    }
    expect(grade).not.toHaveBeenCalled();
    expect(screen.getByText(text("waitingSave"))).toBeInTheDocument();
    await wait(800);
    expect(grade.mock.calls).toEqual([["a1", "q1", 1.25, null, null]]);
    expect(scores()[0]).toHaveValue("1,25");
    fireEvent.blur(scores()[0]!); // rời ô khi đã lưu: không gửi lại

    for (let i = 1; i <= 15; i++) {
      type(comments()[0]!, "Thiếu kết luận. ".slice(0, i));
      await wait(1000);
    }
    expect(grade).toHaveBeenCalledTimes(1);
    fireEvent.blur(comments()[0]!);
    await wait(10);
    expect(grade).toHaveBeenCalledTimes(2);
    expect(grade).toHaveBeenLastCalledWith("a1", "q1", 1.25, "Thiếu kết luận.", at(10));
    expect(writes()).toBe(2);
    expect(screen.getByText(/Đã lưu lúc .*Lượt thi còn 1 câu tự luận chờ chấm/)).toBeInTheDocument();
    // Câu chưa phải câu cuối của lượt: ngoài hai lần lưu không có request nào khác
    expect([list.mock.calls.length, count.mock.calls.length]).toEqual([1, 1]);

    type(scores()[1]!, "0");
    fireEvent.blur(scores()[1]!);
    await wait(10);
    expect([grade.mock.calls.length, list.mock.calls.length, count.mock.calls.length]).toEqual([3, 1, 2]);
    expect(screen.queryByTitle(/bài chờ chấm$/)).toBeNull();
  });

  it("chỉ gõ nhận xét hoặc điểm sai thì không gửi, không thành 0 điểm; gõ lại như cũ thì không lưu", async () => {
    const { grade } = fakeServer([row("q1"), row("q2")]);
    show();
    await wait(10);
    type(comments()[0]!, "Trình bày tốt");
    fireEvent.blur(comments()[0]!);
    await wait(10_000);
    expect(screen.getByText(text("needScore"))).toBeInTheDocument();
    expect(asksBeforeClosing()).toBe(true);
    for (const bad of ["1,6", "-1", "0,333", "abc", "1,"]) {
      type(scores()[0]!, bad);
      fireEvent.blur(scores()[0]!);
      await wait(5000);
      expect(scores()[0]).toHaveClass("is-invalid");
    }
    expect(grade).not.toHaveBeenCalled();

    type(scores()[0]!, "1");
    fireEvent.blur(scores()[0]!);
    await wait(10);
    expect(grade.mock.calls).toEqual([["a1", "q1", 1, "Trình bày tốt", null]]);
    expect(asksBeforeClosing()).toBe(false);

    // Xóa trắng điểm của câu đã chấm: không gửi; gõ lại đúng điểm cũ: không có gì để lưu
    type(scores()[0]!, "");
    fireEvent.blur(scores()[0]!);
    await wait(5000);
    expect(screen.getByText(text("scoreRequired"))).toBeInTheDocument();
    type(scores()[0]!, "1,0");
    fireEvent.blur(scores()[0]!);
    await wait(5000);
    expect(grade).toHaveBeenCalledTimes(1);
  });

  it("đang lưu mà gõ tiếp: không gửi chồng, lưu tiếp bằng giờ chấm vừa nhận", async () => {
    const { grade, respond } = fakeServer([row("q1")]);
    let release: () => void = () => undefined;
    grade.mockImplementationOnce(async (...args) => {
      await new Promise<void>((resolve) => (release = resolve));
      return respond(...args);
    });
    show();
    await wait(10);
    type(scores()[0]!, "1");
    fireEvent.blur(scores()[0]!);
    await wait(10);
    expect(screen.getByText(text("saving"))).toBeInTheDocument();
    type(scores()[0]!, "1.5");
    fireEvent.blur(scores()[0]!);
    await wait(5000);
    expect(grade).toHaveBeenCalledTimes(1);
    release();
    await wait(10);
    expect(grade.mock.calls.slice(1)).toEqual([["a1", "q1", 1.5, null, at(10)]]);
    expect(scores()[0]).toHaveValue("1.5");
  });

  it("đang lọc Chờ chấm: thẻ vừa chấm đứng yên để gõ tiếp, tải lại mới rời danh sách", async () => {
    const { list } = fakeServer([row("q1"), row("q2")]);
    show();
    await wait(10);
    type(scores()[0]!, "1");
    await wait(1000);
    expect(screen.getByText(/^Đã chấm 1 \//)).toBeInTheDocument();
    expect(scores()).toHaveLength(2);
    expect(scores()[0]).toHaveValue("1");
    expect(list).toHaveBeenCalledTimes(1);
    click(text("reloadPending"));
    await wait(10);
    expect(scores()).toHaveLength(1);
    expect(screen.getByText("Câu q2")).toBeInTheDocument();
  });

  it("sang trang sau khi đã chấm vài bài: không bỏ sót bài dồn lên từ trang sau", async () => {
    const rows = Array.from({ length: 21 }, (_, i) => row(`q${i + 1}`));
    const { list } = fakeServer(rows);
    list.mockImplementation(async (_, q) => {
      const left = rows.filter((r) => r.manualScore === null).map((r) => ({ ...r }));
      const page = Number(q.page);
      return paged(left.slice((page - 1) * 10, page * 10), { page, totalCount: left.length, totalPages: Math.ceil(left.length / 10) });
    });
    show();
    await wait(10);
    type(scores()[0]!, "1");
    await wait(1000);
    fireEvent.click(screen.getByRole("button", { name: "Trang sau" }));
    await wait(10);
    expect(screen.getByText("Câu q11")).toBeInTheDocument();
    expect(screen.queryByText("Câu q1")).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: "Trang sau" }));
    await wait(10);
    expect(screen.getByText("Câu q12")).toBeInTheDocument();
  });

  it("lỗi mạng: giữ nội dung, không tự gửi lại dù rời ô hay để lâu; bấm Thử lại mới gửi", async () => {
    const { grade } = fakeServer([row("q1")]);
    grade.mockRejectedValueOnce(offline());
    show();
    await wait(10);
    type(scores()[0]!, "1");
    fireEvent.blur(scores()[0]!);
    await wait(10);
    expect(screen.getByText(/^Lưu lỗi/)).toBeInTheDocument();
    fireEvent.focus(scores()[0]!);
    fireEvent.blur(scores()[0]!);
    await wait(120_000);
    expect(grade).toHaveBeenCalledTimes(1);
    expect(scores()[0]).toHaveValue("1");
    expect(asksBeforeClosing()).toBe(true);
    click("Thử lại");
    await wait(10);
    expect(grade).toHaveBeenCalledTimes(2);
    expect(screen.getByText(/Đã lưu lúc/)).toBeInTheDocument();
  });

  it("server đã ghi nhưng mất phản hồi: gửi lại không báo xung đột, không ghi thêm", async () => {
    const { grade, respond, writes } = fakeServer([row("q1")]);
    grade.mockImplementationOnce(async (...args) => {
      await respond(...args);
      throw offline();
    });
    show();
    await wait(10);
    type(scores()[0]!, "1");
    fireEvent.blur(scores()[0]!);
    await wait(10);
    click("Thử lại");
    await wait(10);
    expect(screen.getByText(/Đã lưu lúc/)).toBeInTheDocument();
    expect(writes()).toBe(1);
  });

  it("người khác vừa chấm: giữ nội dung đang gõ, hiện điểm hiện có, chỉ ghi đè khi người dùng chọn", async () => {
    const { grade, byOther } = fakeServer([row("q1")]);
    show();
    await wait(10);
    byOther("q1", 0.5, "Của cô Hoa");
    type(comments()[0]!, "Của tôi");
    type(scores()[0]!, "1");
    fireEvent.blur(scores()[0]!);
    await wait(10);
    expect(screen.getByText(text("conflict"))).toBeInTheDocument();
    expect(screen.getByText(text("conflictToast", { order: 1, name: "Nguyễn An" }))).toBeInTheDocument();
    expect(screen.getByText(/Điểm hiện có: 0,5/)).toHaveTextContent("Của cô Hoa");
    expect(scores()[0]).toHaveValue("1");
    expect(comments()[0]).toHaveValue("Của tôi");
    // Gõ tiếp cũng không tự ghi đè
    type(scores()[0]!, "1,25");
    fireEvent.blur(scores()[0]!);
    await wait(10_000);
    expect(grade).toHaveBeenCalledTimes(1);
    click(text("overwrite"));
    await wait(10);
    expect(grade).toHaveBeenLastCalledWith("a1", "q1", 1.25, "Của tôi", at(10));
    expect(screen.getByText(/Đã lưu lúc/)).toBeInTheDocument();
  });

  it("xung đột rồi chọn điểm hiện có: hiện điểm của người kia, không gửi gì thêm", async () => {
    const { grade, byOther } = fakeServer([row("q1")]);
    show();
    await wait(10);
    byOther("q1", 0.5, "Của cô Hoa");
    type(scores()[0]!, "1");
    fireEvent.blur(scores()[0]!);
    await wait(10);
    click(text("useCurrent"));
    await wait(5000);
    expect(scores()[0]).toHaveValue("0.5");
    expect(comments()[0]).toHaveValue("Của cô Hoa");
    expect(grade).toHaveBeenCalledTimes(1);
    expect(asksBeforeClosing()).toBe(false);
  });

  it("chuyển trang: gửi nốt điểm vừa gõ; nội dung chưa gửi được vẫn còn khi quay lại", async () => {
    const { grade } = fakeServer([row("q1"), row("q2")]);
    const page = show();
    await wait(10);
    type(scores()[0]!, "1");
    type(comments()[1]!, "Chưa kịp cho điểm");
    page.leave();
    await wait(10);
    expect(grade.mock.calls).toEqual([["a1", "q1", 1, null, null]]);
    expect(screen.getByText(text("keptUnsaved", { order: 2, name: "Nguyễn An" }))).toBeInTheDocument();
    expect(asksBeforeClosing()).toBe(true);
    page.back();
    await wait(10);
    expect(comments()).toHaveLength(1);
    expect(comments()[0]).toHaveValue("Chưa kịp cho điểm");
    type(scores()[0]!, "0,5");
    await wait(1000);
    expect(grade).toHaveBeenLastCalledWith("a1", "q2", 0.5, "Chưa kịp cho điểm", null);
  });

  it("rời trang mà lần lưu cuối bị lỗi: báo tên học sinh, quay lại vẫn thấy điểm vừa gõ", async () => {
    const { grade } = fakeServer([row("q1")]);
    grade.mockRejectedValue(offline());
    const page = show();
    await wait(10);
    type(scores()[0]!, "1");
    page.leave();
    await wait(10);
    expect(screen.getByText(/Chưa lưu được điểm câu 1 của Nguyễn An/)).toBeInTheDocument();
    expect(grade).toHaveBeenCalledTimes(1);
    page.back();
    await wait(10);
    expect(scores()[0]).toHaveValue("1");
    expect(screen.getByRole("button", { name: "Thử lại" })).toBeInTheDocument();
  });

  it("đổi người đăng nhập: không gửi và không hiện nội dung của người trước", async () => {
    const { grade } = fakeServer([row("q1")]);
    show();
    await wait(10);
    type(scores()[0]!, "1");
    userSession.setUser("nguoi-khac");
    await wait(5000);
    expect(grade).not.toHaveBeenCalled();
    expect(asksBeforeClosing()).toBe(false);
  });
});
