import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter, Route, Routes } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { fail, fakeServer, ok, type FakeReply } from "../../test/fakeServer";
import type { SaveAnswerItem } from "../../types/api";
import { prepareAnswerImage } from "../../utils/answerImage";
import { EmbeddedExamPlayer, ExamPlayerPage } from "./ExamPlayerPage";

// jsdom không giải mã ảnh: chỉ giả bước thu nhỏ
vi.mock("../../utils/answerImage", async (original) => ({
  ...(await original<typeof import("../../utils/answerImage")>()),
  prepareAnswerImage: vi.fn(async (file: File) => ({ file, thumbnail: "data:image/jpeg;base64,eA==" })),
}));

const START = new Date("2026-12-25T03:00:00Z").getTime();
const BACKUP = "exam_attempt_a1";
const bad502: FakeReply = { status: 502, data: "<html>" };

type Save = { at: number; ids: string[]; items: SaveAnswerItem[] };
/** Server giả của màn làm bài. Các trường đổi được giữa chừng. */
const api = {
  answers: (_items: SaveAnswerItem[]): FakeReply | "ok" => "ok",
  submit: (): FakeReply => ok({}),
  times: (): FakeReply => ok({ updated: 0 }),
  image: (): FakeReply => ok([]),
};
let saves: Save[];
let submits: number[];
let running: number;
let maxRunning: number;
/** Thời gian trả lời của API lưu (ms). */
let latency: number;
let clockSkew: number;
let expiredAt: string;
let server: ReturnType<typeof fakeServer>;

/** Test đã xong hoặc đã quá thời gian chờ: `wait` ném lỗi để thân test còn sót không chạy lẫn vào test sau. */
let ended = false;
let lastWait: Promise<unknown> = Promise.resolve();

// Mỗi test vẽ cả màn làm bài: máy bận (CI, chạy cùng test backend) có thể vượt 5 giây mặc định
vi.setConfig({ testTimeout: 20_000 });

/** Giây kể từ lúc mở trang. */
const sec = () => (Date.now() - START) / 1000;
const wait = async (ms: number) => {
  const stopIfEnded = () => {
    if (ended) throw new Error("Test đã quá thời gian chờ");
  };
  stopIfEnded();
  await (lastWait = Promise.resolve(act(() => vi.advanceTimersByTimeAsync(ms))));
  stopIfEnded();
};
const until = (second: number) => wait(START + second * 1000 - Date.now());

beforeEach(() => {
  ended = false;
  window.sessionStorage.clear();
  vi.useFakeTimers({ now: START });
  vi.spyOn(Math, "random").mockReturnValue(0);
  vi.mocked(prepareAnswerImage).mockImplementation(async (file) => ({ file, thumbnail: "data:image/jpeg;base64,eA==" }));
  api.answers = () => "ok";
  api.submit = () => ok({});
  api.times = () => ok({ updated: 0 });
  api.image = () => ok([]);
  saves = [];
  submits = [];
  running = 0;
  maxRunning = 0;
  latency = 0;
  clockSkew = 0;
  server = fakeServer(async (config) => {
    const url = config.url ?? "";
    if (url.endsWith("/answers")) {
      const { answers } = JSON.parse(config.data as string) as { answers: SaveAnswerItem[] };
      saves.push({ at: sec(), ids: answers.map((a) => a.questionId), items: answers });
      const reply = api.answers(answers);
      maxRunning = Math.max(maxRunning, ++running);
      if (reply === "hang") {
        setTimeout(() => running--, config.timeout);
        return reply;
      }
      if (latency > 0) {
        await new Promise((resolve) => setTimeout(resolve, latency));
      }
      running--;
      return reply === "ok"
        ? ok({ serverTime: new Date(Date.now() + clockSkew).toISOString(), expiredAt, answers: answers.map((a) => ({ questionId: a.questionId, clientSeq: a.clientSeq })) })
        : reply;
    }
    if (url.endsWith("/submit")) {
      submits.push(sec());
      return api.submit();
    }
    if (url.endsWith("/question-times")) return api.times();
    if (url.endsWith("/images")) return api.image();
    if (url.endsWith("/events")) return ok({ accepted: 0 });
    return ok(attempt);
  });
});
afterEach(async () => {
  // Quá thời gian chờ thì `act` có thể còn dở; phải để nó xong trước, nếu không React không vẽ ở các test sau
  ended = true;
  await lastWait.catch(() => undefined);
  cleanup();
  server.restore();
  vi.useRealTimers();
  await new Promise((resolve) => setTimeout(resolve, 0));
  vi.restoreAllMocks();
  // AC-10: áp cho mọi tình huống trong file này. Kiểm sau khi dọn để một test hỏng không kéo theo test sau
  expect(maxRunning).toBeLessThanOrEqual(1);
});

let attempt: unknown;
interface Options {
  count?: number;
  /** Số giây tới hạn nộp; mặc định 1 giờ. */
  limit?: number;
  type?: "SINGLE_CHOICE" | "NUMBER" | "ESSAY";
  /** Số câu đã trả lời trong bản dự phòng nhưng server chưa có. */
  waiting?: number;
  text?: string;
  embedded?: () => void;
}
async function open({ count = 3, limit = 3600, type = "SINGLE_CHOICE", waiting = 0, text, embedded }: Options = {}) {
  expiredAt = new Date(START + clockSkew + limit * 1000).toISOString();
  attempt = {
    attemptId: "a1", examId: "e1", examName: "Đề thử", attemptNumber: 1, status: "IN_PROGRESS", resumed: false,
    startedAt: new Date(START + clockSkew).toISOString(), serverTime: new Date(START + clockSkew).toISOString(), expiredAt,
    questions: Array.from({ length: count }, (_, i) => ({
      id: `q${i + 1}`, order: i + 1, content: `Nội dung ${i + 1}`, contentFormat: "PLAIN", score: 1, images: [],
      type: type === "NUMBER" ? "FILL_IN" : type, answerDataType: type === "NUMBER" ? "NUMBER" : null,
      options: type === "SINGLE_CHOICE" ? [{ code: "A", content: "một" }, { code: "B", content: "hai" }] : [],
      answer: { selectedOptions: [], answerText: null, isMarkedForReview: false, clientSeq: 0 },
    })),
  };
  if (waiting > 0) {
    const answers = Object.fromEntries(
      Array.from({ length: waiting }, (_, i) => [
        `q${i + 1}`,
        { selectedOptions: text ? [] : ["A"], answerText: text ?? null, isMarkedForReview: false, clientSeq: START - 1000 + i },
      ]),
    );
    window.sessionStorage.setItem(BACKUP, JSON.stringify({ answers }));
  }
  const view = render(
    <QueryClientProvider client={new QueryClient()}>
      <ToastProvider>
        <MemoryRouter initialEntries={["/student/attempts/a1"]}>
          <Routes>
            <Route
              path="/student/attempts/:attemptId"
              element={embedded ? <EmbeddedExamPlayer attemptId="a1" onFinished={embedded} /> : <ExamPlayerPage />}
            />
            <Route path="/student/results/a1" element={<p>trang kết quả</p>} />
          </Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  await wait(0);
  return view;
}

const pick = (name: RegExp) => fireEvent.click(screen.getByRole("radio", { name }));
const goTo = (order: number) => fireEvent.click(screen.getByRole("listitem", { name: new RegExp(`^Câu ${order},`) }));
/** Nhãn cảnh báo ở đầu trang; lưu bình thường thì không có nhãn. */
const NO_WARNING = "(không có cảnh báo)";
const label = () => document.querySelector(".player-save")?.textContent ?? NO_WARNING;
const dialog = () => within(screen.getByRole("dialog"));
const press = (name: string) => fireEvent.click(dialog().getByRole("button", { name }));
const confirmSubmit = async () => {
  fireEvent.click(screen.getByRole("button", { name: "Nộp bài" }));
  await wait(0);
  press("Nộp bài");
};
const onResultPage = () => screen.queryByText("trang kết quả") !== null;
const T7 = (count: number) => `Có ${count} câu trả lời chưa kịp lưu nên không được tính.`;

describe("tự lưu khi gặp lỗi (CS-106)", () => {
  it.each<{ name: string; reply: FakeReply }>([
    { name: "502", reply: bad502 },
    { name: "429", reply: fail(429, "RATE_LIMITED") },
    { name: "409", reply: fail(409, "CONCURRENCY_CONFLICT") },
    { name: "mất mạng", reply: "network" },
  ])("AC-01, AC-02: $name kéo dài 10 phút thì vẫn thử lại, giãn dần tới 15 giây", async ({ reply }) => {
    api.answers = () => reply;
    await open();
    pick(/một/);
    await until(600);
    expect(saves.slice(0, 7).map((s) => Math.round(s.at * 10) / 10)).toEqual([0.5, 1.5, 3.5, 7.5, 15.5, 30.5, 45.5]);
    expect(Math.abs(saves.length - 43)).toBeLessThanOrEqual(1);
    expect(saves.at(-1)!.at).toBeGreaterThan(580);
    expect(label()).toBe("Chưa lưu — đang thử lại");
    expect(document.querySelector(".player-save")).not.toHaveClass("player-save-long");
  });

  it("AC-03: phần lệch chỉ kéo dài khoảng nghỉ, không quá 20%", async () => {
    vi.mocked(Math.random).mockReturnValue(0.999999);
    api.answers = () => bad502;
    await open();
    pick(/một/);
    await until(120);
    const gaps = saves.slice(1).map((s, i) => s.at - saves[i]!.at);
    [1, 2, 4, 8, 15, 15].forEach((base, i) => {
      expect(gaps[i]).toBeGreaterThanOrEqual(base);
      expect(gaps[i]).toBeLessThanOrEqual(base * 1.2 + 0.01);
    });
  });

  it("AC-04: server hoạt động lại thì tự lưu, lần sửa sau lại chờ 0,5 giây", async () => {
    api.answers = () => (sec() < 60 ? bad502 : "ok");
    await open();
    pick(/một/);
    await until(78);
    expect(label()).toBe(NO_WARNING);
    const count = saves.length;
    pick(/hai/);
    await wait(499);
    expect(saves).toHaveLength(count);
    await wait(1);
    expect(saves).toHaveLength(count + 1);
  });

  it("AC-05: sửa liên tục khi đang giãn cách không làm gửi sớm hay muộn hơn, và gửi nội dung mới nhất", async () => {
    api.answers = () => bad502;
    await open();
    pick(/một/);
    await until(31);
    for (let s = 32; s <= 45; s++) {
      pick(s % 2 ? /một/ : /hai/);
      await until(s);
    }
    expect(saves).toHaveLength(6);
    pick(/hai/);
    await until(46);
    expect(saves).toHaveLength(7);
    expect(saves[6]!.at).toBeCloseTo(45.5, 1);
    expect(saves[6]!.items[0]!.selectedOptions).toEqual(["B"]);
  });

  it("AC-06: có mạng trở lại thì gửi ngay, đúng một request", async () => {
    api.answers = () => "network";
    await open();
    pick(/một/);
    await until(35);
    const count = saves.length;
    api.answers = () => "ok";
    await act(async () => void window.dispatchEvent(new Event("online")));
    await wait(0);
    expect(saves).toHaveLength(count + 1);
    await wait(60_000);
    expect(saves).toHaveLength(count + 1);
    expect(label()).toBe(NO_WARNING);
  });

  it("AC-07, AC-08: server chỉ ra câu sai thì để riêng câu đó, lưu các câu còn lại; sửa xong thì gửi lại", async () => {
    api.answers = (items) => {
      const index = items.findIndex((i) => i.questionId === "q2" && i.selectedOptions?.[0] === "A");
      return index < 0
        ? "ok"
        : { status: 422, data: { success: false, data: null, message: "x", traceId: "t", errors: [{ field: `answers[${index}].selectedOptions`, code: "INVALID_OPTION", message: "x" }] } };
    };
    await open({ waiting: 3 });
    await until(1);
    expect(saves.map((s) => s.ids)).toEqual([["q1", "q2", "q3"], ["q1", "q3"]]);
    expect(label()).toBe("Chưa lưu được câu 2");
    await until(601);
    expect(saves).toHaveLength(2);

    goTo(2);
    pick(/hai/);
    await wait(600);
    expect(saves.at(-1)!.ids).toEqual(["q2"]);
    expect(label()).toBe(NO_WARNING);
  });

  it("nhãn câu bị từ chối dùng kiểu cho xuống dòng, nhãn thường thì không (BUG-01)", async () => {
    api.answers = (items) =>
      items.length < 13
        ? "ok"
        : { status: 422, data: { success: false, data: null, message: "x", traceId: "t", errors: items.map((_, i) => ({ field: `answers[${i}].selectedOptions`, code: "INVALID_OPTION", message: "x" })) } };
    await open({ count: 13, waiting: 13 });
    expect(label()).toBe(NO_WARNING);
    await until(1);
    expect(label()).toBe("Chưa lưu được câu 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 và 3 câu khác");
    expect(document.querySelector(".player-save")).toHaveClass("player-save-long");
  });

  it("AC-09: server từ chối cả lô thì dừng, mỗi lần sửa chỉ gửi thêm một request", async () => {
    api.answers = () => fail(403, "FORBIDDEN");
    await open();
    pick(/một/);
    await until(600);
    expect(saves).toHaveLength(1);
    expect(label()).toBe("Chưa lưu được, máy chủ từ chối");
    goTo(2);
    pick(/một/);
    await wait(600_000);
    expect(saves).toHaveLength(2);
  });

  it("request lưu treo thì hết 15 giây tự gửi lại (CS-107)", async () => {
    api.answers = () => (saves.length === 1 ? "hang" : "ok");
    await open();
    pick(/một/);
    await until(17);
    expect(saves.map((s) => s.at)).toEqual([0.5, 16.5]);
    expect(label()).toBe(NO_WARNING);
  });

  it("AC-10: server chậm, vừa sửa liên tục vừa mất rồi có mạng rồi bấm nộp: không có hai request lưu cùng chạy", async () => {
    latency = 2000;
    api.answers = () => (saves.length % 3 === 2 ? bad502 : "ok");
    await open();
    const [first, second] = screen.getAllByRole("radio");
    for (let i = 0; i < 16; i++) {
      fireEvent.click(i % 2 ? first! : second!);
      if (i % 3 === 0) {
        await act(async () => void window.dispatchEvent(new Event("online")));
      }
      await wait(700);
    }
    await confirmSubmit();
    await wait(15_000);
    expect(maxRunning).toBe(1);
    expect(saves.at(-1)!.items[0]!.selectedOptions).toEqual(["A"]);
    expect(submits).toHaveLength(1);
  });

  it("rời màn làm bài thì không gửi nữa", async () => {
    api.answers = () => bad502;
    const view = await open();
    pick(/một/);
    await until(5);
    const count = saves.length;
    view.unmount();
    await wait(60_000);
    expect(saves).toHaveLength(count);
  });
});

describe("bấm nộp khi còn câu chưa lưu (CS-104, D-98)", () => {
  /** AC-12: API lưu lỗi, bấm nộp → đang hỏi học viên. */
  const blocked = async (options: Options = {}) => {
    api.answers = () => bad502;
    await open(options);
    if (!options.waiting) {
      goTo(2);
      pick(/một/);
    }
    await confirmSubmit();
    await wait(5000);
  };
  const expectBlocked = (count: number, orders: string) => {
    expect(submits).toEqual([]);
    expect(dialog().getByText(`Chưa nộp: còn ${count} câu chưa lưu`)).toBeInTheDocument();
    expect(screen.getByRole("dialog")).toHaveTextContent(`câu trả lời mới nhất của câu ${orders}. Nếu vẫn nộp`);
    for (const name of ["Thử lại", "Vẫn nộp", "Làm tiếp"]) {
      expect(dialog().getByRole("button", { name })).toBeEnabled();
    }
  };

  it("AC-11: lưu được thì lưu một lần rồi nộp một lần, không cảnh báo", async () => {
    await open();
    pick(/một/);
    await confirmSubmit();
    await wait(100);
    expect(saves).toHaveLength(1);
    expect(submits).toHaveLength(1);
    expect(onResultPage()).toBe(true);
    expect(window.sessionStorage.getItem(BACKUP)).toBeNull();
    expect(screen.queryByText(/chưa kịp lưu/)).toBeNull();
  });

  it("AC-12: chưa lưu được thì không nộp, nêu số câu và giữ bản dự phòng", async () => {
    await blocked();
    expectBlocked(1, "2");
    expect(window.sessionStorage.getItem(BACKUP)).toContain('"A"');
  });

  it("quá 10 câu chưa lưu thì rút gọn danh sách", async () => {
    await blocked({ count: 12, waiting: 12 });
    expectBlocked(12, "1, 2, 3, 4, 5, 6, 7, 8, 9, 10 và 2 câu khác");
  });

  it("AC-13: request lưu treo thì hỏi sau tối đa 15 giây; Vẫn nộp gọi API nộp ngay", async () => {
    api.answers = () => "hang";
    api.times = () => "hang";
    await open();
    pick(/một/);
    await until(2);
    await confirmSubmit();
    await wait(1000);
    expect(dialog().getByText("Đang lưu câu trả lời…")).toBeInTheDocument();
    await wait(14_000);
    expectBlocked(1, "1");
    press("Vẫn nộp");
    await wait(0);
    expect(submits).toHaveLength(1);
  });

  it("AC-14: Thử lại khi server đã hoạt động thì lưu rồi nộp", async () => {
    await blocked();
    api.answers = () => "ok";
    press("Thử lại");
    await wait(100);
    expect(saves.at(-1)!.ids).toEqual(["q2"]);
    expect(submits).toHaveLength(1);
    expect(onResultPage()).toBe(true);
    expect(window.sessionStorage.getItem(BACKUP)).toBeNull();
  });

  it("AC-15: Vẫn nộp: nộp được thì xóa bản dự phòng, nộp lỗi thì báo lỗi và giữ lại", async () => {
    await blocked();
    api.submit = () => bad502;
    press("Vẫn nộp");
    await wait(100);
    expect(dialog().getByRole("alert")).toBeInTheDocument();
    expect(window.sessionStorage.getItem(BACKUP)).not.toBeNull();

    const before = submits.length;
    api.submit = () => ok({});
    press("Vẫn nộp");
    await wait(100);
    expect(submits).toHaveLength(before + 1);
    expect(onResultPage()).toBe(true);
    expect(window.sessionStorage.getItem(BACKUP)).toBeNull();
  });

  it("AC-16: Làm tiếp: không nộp, sửa được bài, tự lưu vẫn thử lại", async () => {
    await blocked();
    press("Làm tiếp");
    await wait(1000);
    expect(screen.queryByRole("dialog")).toBeNull();
    pick(/hai/);
    expect(screen.getByRole("radio", { name: /hai/ })).toBeChecked();
    api.answers = () => "ok";
    await wait(18_000);
    expect(saves.at(-1)!.items[0]!.selectedOptions).toEqual(["B"]);
    expect(label()).toBe(NO_WARNING);
    expect(submits).toEqual([]);
  });

  it("AC-17: tự lưu xong khi đang hỏi thì về hộp xác nhận bình thường, không tự nộp", async () => {
    await blocked();
    api.answers = () => "ok";
    await wait(18_000);
    expect(dialog().getByText("Nộp bài?")).toBeInTheDocument();
    expect(dialog().queryByRole("button", { name: "Vẫn nộp" })).toBeNull();
    expect(submits).toEqual([]);
  });

  it("AC-18: 160 câu chờ thì lưu đủ bốn lô rồi mới nộp", async () => {
    await open({ count: 160, waiting: 160 });
    await confirmSubmit();
    await wait(100);
    expect(saves.map((s) => s.ids.length)).toEqual([50, 50, 50, 10]);
    expect(submits).toHaveLength(1);
  });

  it("AC-19: chỉ còn số gõ dở thì ghi rõ trong hộp xác nhận và vẫn nộp được", async () => {
    await open({ type: "NUMBER", waiting: 1, text: "0," });
    fireEvent.click(screen.getByRole("button", { name: "Nộp bài" }));
    await wait(0);
    expect(screen.getByRole("dialog")).toHaveTextContent("Câu 1: số chưa gõ xong nên chưa được lưu.");
    expect(screen.getByRole("dialog")).not.toHaveTextContent("câu chưa lưu lên máy chủ");
    press("Nộp bài");
    await wait(100);
    expect(saves).toEqual([]);
    expect(submits).toHaveLength(1);
  });

  it("AC-20: Nộp không kèm ảnh nhưng chưa nộp được thì ảnh lỗi vẫn còn", async () => {
    api.answers = () => bad502;
    api.image = () => bad502;
    const { container } = await open({ type: "ESSAY" });
    fireEvent.change(container.querySelector("input[type=file][multiple]")!, { target: { files: [new File(["x"], "a.jpg", { type: "image/jpeg" })] } });
    await wait(0);
    fireEvent.click(screen.getByRole("checkbox", { name: /Đánh dấu xem lại/ }));
    fireEvent.click(screen.getByRole("button", { name: "Nộp bài" }));
    await wait(0);
    press("Nộp không kèm ảnh này");
    await wait(5000);
    expect(submits).toEqual([]);
    press("Làm tiếp");
    await wait(1000);
    expect(screen.getByText("Chưa tải lên")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Thử lại" })).toBeInTheDocument();
  });

  it("AC-28: ghi thời gian từng câu bị treo thì chỉ chờ thêm tối đa 2 giây", async () => {
    api.times = () => "hang";
    await open();
    pick(/một/);
    await until(5);
    await confirmSubmit();
    await wait(2000);
    expect(submits).toHaveLength(1);
    expect(submits[0]).toBeLessThanOrEqual(7.1);
  });

  it("AC-29: tải lại trang khi API lưu đang lỗi: câu chưa lưu còn nguyên và được gửi lại", async () => {
    api.answers = () => bad502;
    const view = await open();
    pick(/hai/);
    await until(3);
    view.unmount();
    api.answers = () => "ok";
    await open();
    expect(screen.getByRole("radio", { name: /hai/ })).toBeChecked();
    await wait(600);
    expect(saves.at(-1)!.items[0]!.selectedOptions).toEqual(["B"]);
    expect(label()).toBe(NO_WARNING);
  });
});

describe("hết giờ khi còn câu chưa lưu (CS-104)", () => {
  const T = 60;

  it("AC-21: API lưu hoạt động lại trong thời gian ân hạn thì lưu xong mới nộp", async () => {
    api.answers = () => (sec() < T + 10 ? bad502 : "ok");
    await open({ limit: T, waiting: 1 });
    await until(T + 24);
    expect(saves.at(-1)!.at).toBeLessThan(submits[0]!);
    expect(submits).toHaveLength(1);
    expect(onResultPage()).toBe(true);
    expect(screen.queryByText(/chưa kịp lưu/)).toBeNull();
  });

  it.each<{ name: string; reply: FakeReply; skew: number }>([
    { name: "AC-22: API lưu lỗi mãi", reply: bad502, skew: 0 },
    { name: "AC-23: request lưu treo", reply: "hang", skew: 0 },
    { name: "AC-25: đồng hồ máy chậm 10 phút", reply: bad502, skew: 600_000 },
    { name: "AC-25: đồng hồ máy nhanh 10 phút", reply: bad502, skew: -600_000 },
  ])("$name: nộp ở khoảng 25 giây sau hạn và báo số câu", async ({ reply, skew }) => {
    clockSkew = skew;
    api.answers = () => reply;
    await open({ limit: T, waiting: 2 });
    await until(T + 24);
    expect(screen.getByText("Đã hết giờ, đang nộp bài…")).toBeInTheDocument();
    expect(submits).toEqual([]);
    await until(T + 26);
    expect(submits).toHaveLength(1);
    expect(screen.getByText(T7(2))).toBeInTheDocument();
    expect(onResultPage()).toBe(true);
    expect(window.sessionStorage.getItem(BACKUP)).toBeNull();
  });

  it("chỉ còn câu bị từ chối thì nộp luôn, không chờ tới 25 giây", async () => {
    api.answers = () => fail(403, "FORBIDDEN");
    await open({ limit: T, waiting: 1 });
    await until(T + 2);
    expect(submits).toHaveLength(1);
    expect(screen.getByText(T7(1))).toBeInTheDocument();
  });

  it("AC-24: ảnh tải mãi không xong không làm chậm việc lưu câu trả lời", async () => {
    api.image = () => "hang";
    const { container } = await open({ type: "ESSAY", limit: T });
    fireEvent.change(container.querySelector("input[type=file][multiple]")!, { target: { files: [new File(["x"], "a.jpg", { type: "image/jpeg" })] } });
    await until(T - 0.2);
    fireEvent.click(screen.getByRole("checkbox", { name: /Đánh dấu xem lại/ }));
    await until(T + 1);
    expect(saves).toHaveLength(1);
    await until(T + 19);
    expect(submits).toEqual([]);
    await until(T + 21.5);
    expect(submits).toHaveLength(1);
    expect(screen.getByText("Có 1 ảnh chưa tải lên kịp nên không được nộp cùng bài.")).toBeInTheDocument();
  });

  it.each([
    { name: "đang hỏi học viên", clickAt: 40 },
    { name: "đang lưu để nộp tay", clickAt: 58 },
  ])("AC-26: hết giờ khi $name thì chỉ còn một luồng nộp", async ({ clickAt }) => {
    api.answers = () => bad502;
    await open({ limit: T, waiting: 1 });
    await until(clickAt);
    await confirmSubmit();
    await until(T + 2);
    expect(screen.queryByRole("button", { name: "Vẫn nộp" })).toBeNull();
    expect(screen.getByText("Đã hết giờ, đang nộp bài…")).toBeInTheDocument();
    await until(T + 40);
    expect(submits).toHaveLength(1);
    expect(submits[0]).toBeGreaterThanOrEqual(T + 24);
  });

  it("AC-26: hết giờ khi lệnh nộp tay đang chạy thì không gọi API nộp lần nữa", async () => {
    let answer: (reply: FakeReply) => void = () => undefined;
    api.submit = () => new Promise<FakeReply>((resolve) => (answer = resolve)) as unknown as FakeReply;
    await open({ limit: T });
    await until(T - 1);
    await confirmSubmit();
    await until(T + 5);
    answer(ok({}));
    await wait(100);
    expect(submits).toHaveLength(1);
    expect(onResultPage()).toBe(true);
  });

  it.each([false, true])("AC-27: server báo hết giờ trong lúc nộp thì kết thúc đúng một lần (cạnh video: %s)", async (embedded) => {
    const onFinished = vi.fn();
    api.answers = () => fail(409, "ATTEMPT_EXPIRED");
    await open({ waiting: 1, embedded: embedded ? onFinished : undefined });
    await confirmSubmit();
    await wait(5000);
    expect(submits).toEqual([]);
    expect(screen.getByText(T7(1))).toBeInTheDocument();
    expect(window.sessionStorage.getItem(BACKUP)).toBeNull();
    if (embedded) {
      expect(onFinished).toHaveBeenCalledTimes(1);
    } else {
      expect(onResultPage()).toBe(true);
    }
  });
});
