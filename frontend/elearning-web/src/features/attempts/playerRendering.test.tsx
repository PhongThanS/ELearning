import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter, Route, Routes } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { fakeServer, ok } from "../../test/fakeServer";
import type { SaveAnswerItem } from "../../types/api";
import { ExamPlayerPage } from "./ExamPlayerPage";

/** Nội dung của mỗi lần react-markdown phân tích lại Markdown và dựng công thức. */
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
const LATENCY_MS = 200;
const IMAGE = "0f8fad5b-d9cb-469f-a165-70867728950e";

const question = (order: number, over: object = {}) => ({
  id: `q${order}`, order, content: `Câu ${order}: tính $\\dfrac{${order}}{x}$`, contentFormat: "MARKDOWN", type: "SINGLE_CHOICE", answerDataType: null, score: 1,
  options: ["A", "B", "C", "D"].map((code, i) => ({ code, content: `$x^{${order}${i}}$` })),
  answer: { selectedOptions: [], answerText: null, isMarkedForReview: false, clientSeq: 0 },
  ...over,
});
/** Một câu trắc nghiệm có 5 khối nội dung: đề bài và 4 lựa chọn. */
const BLOCKS_PER_QUESTION = 5;

let server: ReturnType<typeof fakeServer>;
let saves: SaveAnswerItem[][];

const wait = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));

/** Mở màn làm bài và trả về số lần dựng nội dung kể từ lần gọi trước. */
async function open(questions: object[], kind: "PRACTICE" | "GRADED" = "PRACTICE") {
  const expiredAt = new Date(START + 3600_000).toISOString();
  const attempt = {
    attemptId: "a1", examId: "e1", examName: "Đề thử", attemptNumber: 1, status: "IN_PROGRESS", resumed: false, kind, media: {},
    startedAt: new Date(START).toISOString(), serverTime: new Date(START).toISOString(), expiredAt, questions,
  };
  server = fakeServer(async (config) => {
    const url = config.url ?? "";
    if (url.endsWith("/answers")) {
      const { answers } = JSON.parse(config.data as string) as { answers: SaveAnswerItem[] };
      saves.push(answers);
      await new Promise((resolve) => setTimeout(resolve, LATENCY_MS));
      return ok({ serverTime: new Date().toISOString(), expiredAt, answers: answers.map((a) => ({ questionId: a.questionId, clientSeq: a.clientSeq })) });
    }
    if (url.includes("/hint")) {
      return ok({ theoryBasis: `Gợi ý $y^2$ ![hình gợi ý](media:${IMAGE})`, media: { [IMAGE]: "/api/media/signed" }, hintsUsed: 1 });
    }
    return ok(url.endsWith("/a1") ? attempt : {});
  });
  render(
    <QueryClientProvider client={new QueryClient()}>
      <ToastProvider>
        <MemoryRouter initialEntries={["/student/attempts/a1"]}>
          <Routes>
            <Route path="/student/attempts/:attemptId" element={<ExamPlayerPage />} />
          </Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  await wait(10);
  return () => rendered.splice(0).length;
}

describe("Màn làm bài chỉ dựng lại công thức khi nội dung đổi", () => {
  beforeEach(() => {
    window.sessionStorage.clear();
    vi.useFakeTimers({ now: START });
    rendered.length = 0;
    saves = [];
  });
  afterEach(() => {
    cleanup();
    server.restore();
    vi.useRealTimers();
  });

  it.each(["PRACTICE", "GRADED"] as const)("đồng hồ chạy không dựng lại nội dung câu (%s)", async (kind) => {
    const renders = await open([question(1), question(2)], kind);
    expect(renders()).toBe(BLOCKS_PER_QUESTION);
    await wait(5000);
    expect(renders()).toBe(0);
  });

  it("chọn đáp án, tự lưu, đánh dấu xem lại đều không dựng lại nội dung câu; vẫn lưu như trước", async () => {
    const renders = await open([question(1), question(2)]);
    renders();

    fireEvent.click(screen.getAllByRole("radio")[1]!);
    expect(renders()).toBe(0);
    expect(screen.getAllByRole("radio")[1]).toBeChecked();

    // 500 ms gom thay đổi, gửi, nhận phản hồi, không hiện nhãn cảnh báo
    await wait(500 + LATENCY_MS + 50);
    expect(saves).toHaveLength(1);
    expect(saves[0]).toMatchObject([{ questionId: "q1", selectedOptions: ["B"] }]);
    expect(document.querySelector(".player-save")).toBeNull();
    expect(renders()).toBe(0);

    fireEvent.click(screen.getByRole("checkbox", { name: "Đánh dấu xem lại" }));
    await wait(500 + LATENCY_MS + 50);
    expect(saves).toHaveLength(2);
    expect(renders()).toBe(0);
  });

  it("câu Đúng / Sai nhiều mệnh đề: chọn từng mệnh đề không dựng lại nội dung", async () => {
    const renders = await open([question(1, { type: "TRUE_FALSE" })]);
    renders();
    fireEvent.click(screen.getByRole("button", { name: /Đúng.*a/ }));
    await wait(500 + LATENCY_MS + 50);
    expect(saves).toHaveLength(1);
    expect(renders()).toBe(0);
  });

  it("chuyển câu thì dựng đúng nội dung câu mới, một lần", async () => {
    const renders = await open([question(1), question(2)]);
    renders();
    fireEvent.click(screen.getByRole("listitem", { name: /^Câu 2,/ }));
    expect(rendered).toContain("Câu 2: tính $\\dfrac{2}{x}$");
    expect(renders()).toBe(BLOCKS_PER_QUESTION);
    expect(screen.getByText(/Câu 2: tính/)).toBeInTheDocument();
    expect(screen.queryByText(/Câu 1: tính/)).toBeNull();
  });

  it("mở gợi ý thì hiện nội dung và ảnh vừa nhận (bảng ảnh đổi vẫn vẽ lại)", async () => {
    await open([question(1, { hintAvailable: true, content: `Hình ![hình đề](media:${IMAGE})` })]);
    expect(screen.queryByRole("img", { name: "hình đề" })).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: /gợi ý/i }));
    await wait(10);
    expect(screen.getByRole("img", { name: "hình gợi ý" })).toHaveAttribute("src", "/api/media/signed");
    expect(screen.getByRole("img", { name: "hình đề" })).toHaveAttribute("src", "/api/media/signed");
  });
});
