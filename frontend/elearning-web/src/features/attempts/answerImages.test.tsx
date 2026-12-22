import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, cleanup, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { studentApi } from "../../services/api";
import type { AnswerImage, Attempt, AttemptQuestion } from "../../types/api";
import { AnswerImageError, prepareAnswerImage } from "../../utils/answerImage";
import { ExamPlayerPage } from "./ExamPlayerPage";

// jsdom không giải mã ảnh và không có canvas: chỉ giả bước thu nhỏ, mọi luật khác chạy thật
vi.mock("../../utils/answerImage", async (original) => ({
  ...(await original<typeof import("../../utils/answerImage")>()),
  prepareAnswerImage: vi.fn(async (file: File) => ({ file, thumbnail: THUMBNAIL })),
}));

const THUMBNAIL = "data:image/jpeg;base64,eA==";
const img = (order: number): AnswerImage => ({ id: `i${order}`, url: `/api/attempt-images/i${order}?s=x`, sizeBytes: 204_800, order });
const jpg = (name = "trang.jpg") => new File(["x"], name, { type: "image/jpeg" });

function attempt(images: AnswerImage[], score = 2): Attempt {
  return {
    attemptId: "a1", examId: "e1", examName: "Đề thử", attemptNumber: 1, status: "IN_PROGRESS", resumed: false,
    startedAt: new Date().toISOString(), serverTime: new Date().toISOString(), expiredAt: new Date(Date.now() + 3600_000).toISOString(),
    questions: [{
      id: "q1", order: 1, content: "Trình bày lời giải", contentFormat: "PLAIN", type: "ESSAY", answerDataType: null, score, options: [], images,
      answer: { selectedOptions: [], answerText: null, isMarkedForReview: false, clientSeq: 0 },
    } as unknown as AttemptQuestion],
  } as Attempt;
}

async function open(images: AnswerImage[] = [], score = 2) {
  vi.spyOn(studentApi, "attempt").mockResolvedValue(attempt(images, score));
  vi.spyOn(studentApi, "events").mockResolvedValue({ accepted: 0 });
  vi.spyOn(studentApi, "questionTimes").mockResolvedValue({ updated: 0 });
  const submit = vi.spyOn(studentApi, "submit").mockResolvedValue({} as never);
  const { container } = render(
    <QueryClientProvider client={new QueryClient()}>
      <ToastProvider>
        <MemoryRouter initialEntries={["/student/attempts/a1"]}>
          <Routes>
            <Route path="/student/attempts/:attemptId" element={<ExamPlayerPage />} />
            <Route path="/student/results/a1" element={<p>trang kết quả</p>} />
          </Routes>
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  await screen.findByText("Trình bày lời giải");
  const picker = container.querySelector<HTMLInputElement>("input[type=file][multiple]")!;
  return { submit, pick: (files: File[]) => fireEvent.change(picker, { target: { files } }) };
}

const openDialog = async () => {
  await userEvent.click(screen.getByRole("button", { name: "Nộp bài" }));
  return within(await screen.findByRole("dialog"));
};

describe("ảnh bài làm câu tự luận (D-80)", () => {
  beforeEach(() => {
    window.sessionStorage.clear();
    vi.mocked(prepareAnswerImage).mockImplementation(async (file) => ({ file, thumbnail: THUMBNAIL }));
  });
  afterEach(() => vi.restoreAllMocks());

  it("đầu câu ghi điểm khi giáo viên chấm, ghi không tính điểm khi không chấm", async () => {
    await open([], 2);
    expect(screen.getByText("(tự luận, 2 điểm)")).toBeInTheDocument();
    cleanup();
    await open([], 0);
    expect(screen.getByText("(tự luận, không tính điểm)")).toBeInTheDocument();
  });

  it("chỉ gửi ảnh, không gõ chữ: câu vẫn tính là đã trả lời", async () => {
    vi.spyOn(studentApi, "uploadAnswerImage").mockResolvedValue([img(1)]);
    const { pick } = await open();
    expect(screen.getByRole("listitem", { name: "Câu 1, Chưa trả lời" })).toBeInTheDocument();
    pick([jpg()]);
    expect(await screen.findByRole("img", { name: "Trang 1" })).toBeInTheDocument();
    expect(screen.getByText("Đã đính kèm 1/10 ảnh")).toBeInTheDocument();
    expect(screen.getByRole("listitem", { name: "Câu 1, Đã trả lời" })).toBeInTheDocument();
  });

  it("bỏ qua file không phải ảnh, quá 10 MB và ảnh vượt quá 10 ảnh", async () => {
    const upload = vi.spyOn(studentApi, "uploadAnswerImage").mockResolvedValue([]);
    const { pick } = await open(Array.from({ length: 9 }, (_, i) => img(i + 1)));
    const big = jpg("to.jpg");
    Object.defineProperty(big, "size", { value: 10 * 1024 * 1024 + 1 });
    pick([new File(["x"], "bai.pdf", { type: "application/pdf" }), big, jpg("a.jpg"), jpg("b.jpg")]);
    expect(await screen.findByText(/^3 ảnh không được thêm/)).toBeInTheDocument();
    await waitFor(() => expect(upload).toHaveBeenCalledTimes(1));
    expect(upload.mock.calls[0]![2].name).toBe("a.jpg");
  });

  it("đang tải ảnh thì chưa nộp được; tải xong mới nộp", async () => {
    let done!: (images: AnswerImage[]) => void;
    vi.spyOn(studentApi, "uploadAnswerImage").mockReturnValue(new Promise((resolve) => (done = resolve)));
    const { pick, submit } = await open();
    pick([jpg()]);
    const dialog = await openDialog();
    expect(dialog.getByText("Còn 1 ảnh đang tải lên. Hãy chờ tải xong rồi nộp bài.")).toBeInTheDocument();
    expect(dialog.getByText("Phần tự luận sẽ được giáo viên chấm.")).toBeInTheDocument();
    expect(dialog.getByRole("button", { name: "Nộp bài" })).toBeDisabled();
    await act(async () => done([img(1)]));
    await userEvent.click(dialog.getByRole("button", { name: "Nộp bài" }));
    expect(await screen.findByText("trang kết quả")).toBeInTheDocument();
    expect(submit).toHaveBeenCalledTimes(1);
  });

  it("tải lỗi: báo lý do, thử lại được, hoặc nộp không kèm ảnh", async () => {
    vi.mocked(prepareAnswerImage).mockRejectedValueOnce(new AnswerImageError("heic")).mockRejectedValueOnce(new AnswerImageError("unreadable"));
    const upload = vi.spyOn(studentApi, "uploadAnswerImage").mockResolvedValue([]);
    const { pick, submit } = await open();
    pick([new File(["x"], "IMG_1.HEIC", { type: "" })]);
    expect(await screen.findByText(/Trình duyệt không đọc được ảnh HEIC/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Thử lại" }));
    expect(await screen.findByText(/Không đọc được ảnh này/)).toBeInTheDocument();

    const dialog = await openDialog();
    expect(dialog.getByText("Có 1 ảnh chưa tải lên được.")).toBeInTheDocument();
    expect(dialog.getByRole("button", { name: "Nộp bài" })).toBeDisabled();
    await userEvent.click(dialog.getByRole("button", { name: "Nộp không kèm ảnh này" }));
    expect(await screen.findByText("trang kết quả")).toBeInTheDocument();
    expect(upload).not.toHaveBeenCalled();
    expect(submit).toHaveBeenCalledTimes(1);
  });

  it("đổi thứ tự và xóa ảnh gọi đúng API", async () => {
    const reorder = vi.spyOn(studentApi, "reorderAnswerImages").mockResolvedValue([img(1), img(2)]);
    const remove = vi.spyOn(studentApi, "deleteAnswerImage").mockResolvedValue([img(1)]);
    await open([img(1), img(2)]);
    expect(screen.getByRole("button", { name: "Lên trước: Trang 1" })).toBeDisabled();
    await userEvent.click(screen.getByRole("button", { name: "Ra sau: Trang 1" }));
    await waitFor(() => expect(reorder).toHaveBeenCalledWith("a1", "q1", ["i2", "i1"]));
    await userEvent.click(screen.getByRole("button", { name: "Xóa trang 2" }));
    await waitFor(() => expect(remove).toHaveBeenCalledWith("a1", "q1", "i2"));
    await waitFor(() => expect(screen.queryByRole("img", { name: "Trang 2" })).toBeNull());
  });
});
