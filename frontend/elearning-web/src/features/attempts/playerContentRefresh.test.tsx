import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { fakeServer, ok } from "../../test/fakeServer";
import type { SaveAnswerItem } from "../../types/api";
import { EmbeddedExamPlayer, ExamPlayerPage } from "./ExamPlayerPage";

const { rendered } = vi.hoisted(() => ({ rendered: [] as string[] }));
vi.mock("react-markdown", async (original) => {
  const actual = await original<typeof import("react-markdown")>();
  return {
    ...actual,
    default: (props: Parameters<typeof actual.default>[0]) => {
      rendered.push(props.children ?? "");
      return actual.default(props);
    },
  };
});

const START = new Date("2026-12-25T03:00:00Z").getTime();
const IMAGE = "0f8fad5b-d9cb-469f-a165-70867728950e";
const HINT_IMAGE = "7c9e6679-7425-40de-944b-e07fc1f90ae7";
const wait = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));
const options = (...codes: string[]) => codes.map((code) => ({ code, content: `$${code}$` }));
const question = (order: number, over: object = {}) => ({
  id: `q${order}`, order, content: `Đề số ${order} $x$`, contentFormat: "MARKDOWN", type: "SINGLE_CHOICE", answerDataType: null, score: 1,
  options: options("A", "B"), answer: { selectedOptions: [], answerText: null, isMarkedForReview: false, clientSeq: 0 }, ...over,
});

let server: ReturnType<typeof fakeServer>;
let saves: SaveAnswerItem[][];
let signature: number;
let client: QueryClient;

async function open(questions: object[], { embedded = false } = {}) {
  const expiredAt = new Date(START + 3600_000).toISOString();
  server = fakeServer((config) => {
    const url = config.url ?? "";
    if (url.endsWith("/answers")) {
      const { answers } = JSON.parse(config.data as string) as { answers: SaveAnswerItem[] };
      saves.push(answers);
      return ok({ serverTime: new Date().toISOString(), expiredAt, answers: answers.map((a) => ({ questionId: a.questionId, clientSeq: a.clientSeq })) });
    }
    if (url.includes("/hint")) {
      return ok({ theoryBasis: `Lý thuyết $t$ ![hình gợi ý](media:${HINT_IMAGE})`, media: { [HINT_IMAGE]: "/api/media/goi-y" }, hintsUsed: 1 });
    }
    return ok(url.endsWith("/a1") ? {
      attemptId: "a1", examId: "e1", examName: "Đề thử", attemptNumber: 1, status: "IN_PROGRESS", resumed: false, kind: "PRACTICE",
      media: { [IMAGE]: `/api/media/de?sig=${signature}` }, startedAt: new Date(START).toISOString(), serverTime: new Date(START).toISOString(), expiredAt, questions,
    } : {});
  });
  client = new QueryClient();
  render(
    <QueryClientProvider client={client}>
      <ToastProvider>
        <MemoryRouter initialEntries={["/student/attempts/a1"]}>
          <Routes>
            <Route path="/student/attempts/:attemptId" element={embedded ? <EmbeddedExamPlayer attemptId="a1" onFinished={() => undefined} /> : <ExamPlayerPage />} />
          </Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  await wait(10);
  rendered.length = 0;
}

const go = (order: number) => fireEvent.click(screen.getByRole("listitem", { name: new RegExp(`^Câu ${order},`) }));

describe("màn làm bài: nội dung đổi đúng lúc, tự lưu như cũ (CS-304)", () => {
  beforeEach(() => {
    window.sessionStorage.clear();
    vi.useFakeTimers({ now: START });
    saves = [];
    signature = 1;
  });
  afterEach(() => {
    cleanup();
    server.restore();
    vi.useRealTimers();
  });

  it.each([
    ["chọn nhiều", { type: "MULTIPLE_CHOICE" }, () => fireEvent.click(screen.getAllByRole("checkbox")[1]!), { selectedOptions: ["A"] }],
    ["Đúng / Sai kiểu cũ", { type: "TRUE_FALSE", options: options("TRUE", "FALSE") }, () => fireEvent.click(screen.getByRole("radio", { name: "Đúng" })), { selectedOptions: ["TRUE"] }],
    ["điền số", { type: "FILL_IN", answerDataType: "NUMBER", options: [] }, () => fireEvent.change(screen.getAllByRole("textbox")[0]!, { target: { value: "7" } }), { answerText: "7" }],
    ["điền chữ", { type: "FILL_IN", answerDataType: "TEXT", options: [] }, () => fireEvent.change(screen.getByRole("textbox"), { target: { value: "ha noi" } }), { answerText: "ha noi" }],
  ] as const)("câu %s: trả lời không dựng lại nội dung, sau 0,5 giây lưu đúng một request", async (_name, over, answer, expected) => {
    await open([question(1, over)]);
    answer();
    await wait(499);
    expect(saves).toHaveLength(0);
    await wait(1);
    expect(saves).toHaveLength(1);
    expect(saves[0]).toMatchObject([{ questionId: "q1", ...expected }]);
    await wait(5000);
    expect(saves).toHaveLength(1);
    expect(rendered).toEqual([]);
  });

  it("khung cạnh video: chọn đáp án và đồng hồ chạy không dựng lại nội dung", async () => {
    await open([question(1)], { embedded: true });
    fireEvent.click(screen.getAllByRole("radio")[1]!);
    await wait(3000);
    expect(saves).toHaveLength(1);
    expect(rendered).toEqual([]);
  });

  it("đi qua lại nhiều câu: luôn đúng nội dung và đáp án đã chọn của câu đang mở", async () => {
    await open([question(1), question(2, { content: `Đề số 2 ![hình đề](media:${IMAGE})` }), question(3)]);
    fireEvent.click(screen.getAllByRole("radio")[0]!);
    go(2);
    expect(screen.getByText(/Đề số 2/)).toBeInTheDocument();
    expect(screen.getByRole("img", { name: "hình đề" })).toHaveAttribute("src", "/api/media/de?sig=1");
    expect(screen.getAllByRole("radio").some((r) => (r as HTMLInputElement).checked)).toBe(false);
    fireEvent.click(screen.getAllByRole("radio")[1]!);
    go(3);
    expect(screen.getByText(/Đề số 3/)).toBeInTheDocument();
    expect(screen.queryByRole("img")).toBeNull();
    go(1);
    expect(screen.getByText(/Đề số 1/)).toBeInTheDocument();
    expect(screen.getAllByRole("radio")[0]).toBeChecked();
    go(2);
    expect(screen.getAllByRole("radio")[1]).toBeChecked();
  });

  it("gợi ý có ảnh: vẫn còn khi chuyển câu qua lại; câu khác không hiện gợi ý đó", async () => {
    await open([question(1, { hintAvailable: true }), question(2)]);
    fireEvent.click(screen.getByRole("button", { name: /gợi ý/i }));
    await wait(10);
    expect(screen.getByRole("img", { name: "hình gợi ý" })).toHaveAttribute("src", "/api/media/goi-y");
    go(2);
    expect(screen.queryByText(/Lý thuyết/)).toBeNull();
    go(1);
    expect(screen.getByText(/Lý thuyết/)).toBeInTheDocument();
    expect(screen.getByRole("img", { name: "hình gợi ý" })).toHaveAttribute("src", "/api/media/goi-y");
  });

  it("tải lại lượt thi với URL ảnh ký mới: ảnh đang hiện dùng URL mới", async () => {
    await open([question(1, { content: `Hình ![hình đề](media:${IMAGE})` })]);
    expect(screen.getByRole("img", { name: "hình đề" })).toHaveAttribute("src", "/api/media/de?sig=1");
    signature = 2;
    void client.refetchQueries({ queryKey: ["attempt", "a1"] });
    await wait(10);
    expect(screen.getByRole("img", { name: "hình đề" })).toHaveAttribute("src", "/api/media/de?sig=2");
  });
});
