import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { strToU8, zipSync } from "fflate";
import type { ReactNode } from "react";
import { ToastProvider } from "../../components/common/Feedback";
import i18n from "../../i18n";
import { ApiError, apiClient } from "../../services/apiClient";
import { essayPackageApi, type ImportItem, type ImportRow, type PackageSummary } from "../../services/essayPackageApi";
import * as answerImage from "../../utils/answerImage";
import type { ManualGradeResult } from "../../types/api";
import { DownloadPackageDialog } from "./DownloadPackageDialog";
import { ImportGradesDialog } from "./ImportGradesDialog";

const t = (key: string, options?: Record<string, unknown>) => i18n.t(`essayPackage.${key}`, options);
const GRADES = "# elearning-grading/1\n@exam: e1\n";
const JPG = new Uint8Array([0xff, 0xd8, 0xff]);

function show(dialog: ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const invalidate = vi.spyOn(client, "invalidateQueries");
  const view = render(
    <QueryClientProvider client={client}>
      <ToastProvider>{dialog}</ToastProvider>
    </QueryClientProvider>,
  );
  return { ...view, invalidate };
}

const row = (code: string, over: Partial<ImportRow> = {}, item: Partial<ImportItem> = {}): ImportRow => ({
  code, status: "READY", fileName: "cham-diem.md", line: 4, score: 1.25, comment: "Đúng công thức", gradedImages: [], errors: [], warnings: [], ...over,
  item: {
    attemptId: `a-${code}`, attemptQuestionId: `q-${code}`, userName: code.toLowerCase(), fullName: `Học sinh ${code}`, attemptNumber: 1, questionCode: "Q1",
    maxScore: 1.5, currentScore: null, currentGradedAt: null, answerText: null, images: [], ...item,
  },
});
const result: ManualGradeResult = { attemptId: "a", totalScore: 1, maxScore: 10, percentage: 10, passed: null, pendingManualCount: 0, manualGradedAt: "2026-12-22T14:00:00Z" };
const failure = (status: number, code: string, message: string) => new ApiError(status, code, message, [], null);

/** Mở hộp thoại nạp và chọn một zip có ảnh chữa của các mã đã cho. */
async function openPreview(rows: ImportRow[], images: string[] = [], unmatchedImages: string[] = []) {
  const preview = vi.spyOn(essayPackageApi, "preview").mockResolvedValue({ rows, unmatchedImages, ignoredFiles: [] });
  const grade = vi.spyOn(essayPackageApi, "gradeWithImages").mockResolvedValue(result);
  vi.spyOn(answerImage, "prepareAnswerImage").mockImplementation(async (file) => ({ file, thumbnail: "" }));
  const onHide = vi.fn();
  const view = show(<ImportGradesDialog examId="e1" onHide={onHide} />);
  const zip = zipSync({ "cham-diem.md": strToU8(GRADES), ...Object.fromEntries(images.map((name) => [`da-chua/${name}`, JPG])) });
  await userEvent.upload(screen.getByLabelText(t("chooseFiles")), new File([zip as Uint8Array<ArrayBuffer>], "ket-qua.zip"));
  if (rows[0]) await screen.findByText(rows[0].code);
  return { ...view, preview, grade, onHide };
}
const box = (r: ImportRow) => within(screen.getByText(r.code).closest("tr")!).getByRole("checkbox");
const button = (key: string, options?: Record<string, unknown>) => screen.getByRole("button", { name: t(key, options) });

afterEach(() => vi.restoreAllMocks());

describe("Tải bài về để chữa (D-95)", () => {
  const summary = (over: Partial<PackageSummary> = {}): PackageSummary => ({
    itemCount: 40, imageCount: 80, imageBytes: 52 * 1024 * 1024, partCount: 3, questionsWithoutAnswerCount: 0, guide: "# Hướng dẫn", ...over,
  });

  it("mặc định chỉ bài chưa chấm, mỗi phần một nút, đổi bộ lọc thì hỏi lại", async () => {
    const load = vi.spyOn(essayPackageApi, "summary").mockImplementation(async (_, status) => summary(status === "ALL" ? { partCount: 1 } : {}));
    const download = vi.spyOn(essayPackageApi, "download").mockResolvedValue();
    show(<DownloadPackageDialog examId="e1" onHide={vi.fn()} />);
    expect(await screen.findByText(t("summary", { items: 40, images: 80, size: "52 MB" }))).toBeInTheDocument();
    expect(load).toHaveBeenCalledWith("e1", "PENDING");
    expect(screen.queryByText(t("missingExplanation", { value: 0 }))).toBeNull();
    const parts = document.querySelectorAll(".bi-download");
    expect(parts).toHaveLength(3);
    await userEvent.click(parts[1]!.closest("button")!);
    expect(download).toHaveBeenCalledWith("e1", "PENDING", 2);
    await waitFor(() => expect(document.querySelectorAll(".bi-check2")).toHaveLength(1));

    await userEvent.click(screen.getByRole("radio", { name: t("filterALL") }));
    await waitFor(() => expect(document.querySelectorAll(".bi-download")).toHaveLength(1));
    expect(load).toHaveBeenLastCalledWith("e1", "ALL");
  });

  it("không còn bài: nút tải mờ; có câu thiếu đáp án: cảnh báo", async () => {
    vi.spyOn(essayPackageApi, "summary").mockImplementation(async (_, status) =>
      status === "ALL" ? summary({ questionsWithoutAnswerCount: 2 }) : summary({ itemCount: 0, imageCount: 0, imageBytes: 0, partCount: 0 }),
    );
    show(<DownloadPackageDialog examId="e1" onHide={vi.fn()} />);
    expect(await screen.findByText(t("nothing"))).toBeInTheDocument();
    expect(button("download")).toBeDisabled();
    await userEvent.click(screen.getByRole("radio", { name: t("filterALL") }));
    expect(await screen.findByText(t("missingExplanation", { value: 2 }))).toBeInTheDocument();
  });

  it("sao chép hướng dẫn lấy từ máy chủ; tải lỗi thì báo và hỏi lại số bài", async () => {
    const load = vi.spyOn(essayPackageApi, "summary").mockResolvedValue(summary({ partCount: 1 }));
    vi.spyOn(essayPackageApi, "download").mockRejectedValue(failure(409, "HTTP_409", "Request failed with status code 409"));
    const user = userEvent.setup();
    const write = vi.spyOn(navigator.clipboard, "writeText").mockResolvedValue();
    show(<DownloadPackageDialog examId="e1" onHide={vi.fn()} />);
    await user.click(await screen.findByRole("button", { name: t("copyGuide") }));
    expect(write).toHaveBeenCalledWith("# Hướng dẫn");
    await user.click(button("download"));
    expect(await screen.findByText(t("downloadFailed"))).toBeInTheDocument();
    expect(load).toHaveBeenCalledTimes(2);
  });
});

describe("Nạp bài đã chữa (D-95)", () => {
  it("AC-07: xem trước chưa ghi gì; xác nhận mới gửi điểm, nhận xét và ảnh đúng trang", async () => {
    const ready = row("K7M2Q9XD", {
      gradedImages: [{ name: "da-chua/K7M2Q9XD_t1-chua.jpg", page: 1 }, { name: "da-chua/K7M2Q9XD_t2.jpg", page: 2 }], warnings: ["Cảnh báo thử"],
    });
    const { preview, grade, invalidate } = await openPreview([ready], ["K7M2Q9XD_t2.jpg", "K7M2Q9XD_t1-chua.jpg", "la.jpg"], ["da-chua/la.jpg"]);
    expect(preview).toHaveBeenCalledWith("e1", {
      files: [{ name: "cham-diem.md", content: GRADES }],
      imageNames: ["da-chua/K7M2Q9XD_t2.jpg", "da-chua/K7M2Q9XD_t1-chua.jpg", "da-chua/la.jpg"],
    });
    expect(screen.getByText(/la\.jpg/)).toBeInTheDocument();
    expect(screen.getByText("Cảnh báo thử")).toBeInTheDocument();
    expect(box(ready)).toBeChecked();
    expect(grade).not.toHaveBeenCalled();
    expect(invalidate).not.toHaveBeenCalled();

    await userEvent.click(button("confirm", { value: 1 }));
    expect(await screen.findByText(t("step.done"))).toBeInTheDocument();
    const [attemptId, questionId, input] = grade.mock.calls[0]!;
    expect([attemptId, questionId]).toEqual(["a-K7M2Q9XD", "q-K7M2Q9XD"]);
    expect(input).toMatchObject({ score: 1.25, comment: "Đúng công thức", expectedGradedAt: null });
    expect(input.images.map((i) => [i.page, i.file.name])).toEqual([[1, "K7M2Q9XD_t1-chua.jpg"], [2, "K7M2Q9XD_t2.jpg"]]);
    // Số đỏ trên menu và danh sách học sinh
    await waitFor(() => expect(invalidate).toHaveBeenCalledWith({ queryKey: ["essay-grading"] }));
  });

  it("AC-06, AC-11: bài trống và lỗi không chọn được; bài đã có điểm không tích sẵn, ghi đè phải tự chọn", async () => {
    const graded = row("AAAAAAAA", { status: "ALREADY_GRADED" }, { currentScore: 1, currentGradedAt: "2026-12-24T03:04:05.123456Z" });
    const empty = row("BBBBBBBB", { status: "EMPTY", score: null, comment: null });
    const error = row("CCCCCCCC", { status: "ERROR", score: null, errors: ["Dòng 12: điểm 2 lớn hơn điểm của câu (1,5)."] });
    const unknown: ImportRow = { ...row("DDDDDDDD", { status: "ERROR", score: null, errors: ["Dòng 20: mã DDDDDDDD không có trong đề này."] }), item: null };
    const { grade } = await openPreview([graded, empty, error, unknown]);
    expect(box(graded)).not.toBeChecked();
    expect(box(empty)).toBeDisabled();
    expect(box(error)).toBeDisabled();
    expect(screen.getByText(/^Dòng 12:/)).toBeInTheDocument();
    expect(screen.getByText(/^Dòng 20:/)).toBeInTheDocument();
    expect(button("confirm", { value: 0 })).toBeDisabled();

    await userEvent.click(screen.getByRole("checkbox", { name: t("overwriteAll", { value: 1 }) }));
    expect(box(graded)).toBeChecked();
    await userEvent.click(button("confirm", { value: 1 }));
    await waitFor(() => expect(grade).toHaveBeenCalledTimes(1));
    // Gửi lại nguyên chuỗi giờ chấm để server so khớp
    expect(grade.mock.calls[0]![2].expectedGradedAt).toBe("2026-12-24T03:04:05.123456Z");
  });

  it("AC-14: một bài lỗi không chặn bài khác, thử lại chỉ gửi bài lỗi", async () => {
    const rows = ["AAAAAAAA", "BBBBBBBB", "CCCCCCCC", "DDDDDDDD", "EEEEEEEE"].map((c) => row(c));
    const { grade, onHide } = await openPreview(rows);
    let running = 0;
    let peak = 0;
    let broken = true;
    grade.mockImplementation(async (attemptId) => {
      peak = Math.max(peak, ++running);
      await new Promise((resolve) => setTimeout(resolve, 5));
      running--;
      if (broken && attemptId === "a-BBBBBBBB") throw failure(0, "NETWORK_ERROR", "Không kết nối được máy chủ.");
      return result;
    });
    await userEvent.click(button("confirm", { value: 5 }));
    await waitFor(() => expect(screen.getAllByText(t("step.done"))).toHaveLength(4));
    expect(await screen.findByText(/Không kết nối được máy chủ/)).toBeInTheDocument();
    expect(peak).toBe(3);
    expect(onHide).not.toHaveBeenCalled();

    broken = false;
    grade.mockClear();
    await userEvent.click(await screen.findByRole("button", { name: t("retryFailed", { value: 1 }) }));
    await waitFor(() => expect(screen.getAllByText(t("step.done"))).toHaveLength(5));
    expect(grade.mock.calls.map((c) => c[0])).toEqual(["a-BBBBBBBB"]);
  });

  it("AC-12: người khác vừa chấm thì không cho thử lại, phải xem trước lại", async () => {
    const { grade, preview } = await openPreview([row("K7M2Q9XD")]);
    grade.mockRejectedValue(failure(409, "GRADE_CHANGED", "Bài vừa được chấm."));
    await userEvent.click(button("confirm", { value: 1 }));
    const again = await screen.findByRole("button", { name: t("previewAgain") });
    expect(screen.queryByRole("button", { name: t("retryFailed", { value: 1 }) })).toBeNull();
    preview.mockResolvedValue({ rows: [row("K7M2Q9XD", { status: "ALREADY_GRADED" }, { currentScore: 0.5, currentGradedAt: "2026-12-24T03:00:00Z" })], unmatchedImages: [], ignoredFiles: [] });
    await userEvent.click(again);
    await waitFor(() => expect(preview).toHaveBeenCalledTimes(2));
    expect(preview.mock.calls[1]).toEqual(preview.mock.calls[0]);
    await waitFor(() => expect(box(row("K7M2Q9XD"))).not.toBeChecked());
  });

  it("ảnh chữa không đọc được: không gửi điểm của bài đó", async () => {
    const { grade } = await openPreview([row("K7M2Q9XD", { gradedImages: [{ name: "da-chua/K7M2Q9XD_t1.jpg", page: 1 }] })], ["K7M2Q9XD_t1.jpg"]);
    vi.spyOn(answerImage, "prepareAnswerImage").mockRejectedValue(new answerImage.AnswerImageError("unreadable"));
    await userEvent.click(button("confirm", { value: 1 }));
    expect(await screen.findByText(t("imageUnreadable", { name: "da-chua/K7M2Q9XD_t1.jpg" }))).toBeInTheDocument();
    expect(grade).not.toHaveBeenCalled();
  });

  it("mở dòng để so ảnh gốc với ảnh đã chữa; ảnh trên máy dùng data:, không dùng blob:", async () => {
    const ready = row("K7M2Q9XD", { gradedImages: [{ name: "da-chua/K7M2Q9XD_t1.jpg", page: 1 }] }, { images: [{ id: "i1", url: "/api/anh/1", sizeBytes: 3, order: 1 }] });
    await openPreview([ready], ["K7M2Q9XD_t1.jpg"]);
    await userEvent.click(screen.getByRole("button", { name: ready.item!.fullName }));
    await waitFor(() => expect(within(screen.getByRole("table")).getAllByRole("img")).toHaveLength(2));
    const sources = within(screen.getByRole("table")).getAllByRole("img").map((i) => i.getAttribute("src")!);
    expect(sources[0]).toBe("/api/anh/1");
    expect(sources[1]).toMatch(/^data:image\/jpeg;base64,/);
  });

  it("file sai: báo lỗi, không gọi máy chủ; file của đề khác: hiện câu của máy chủ", async () => {
    const preview = vi.spyOn(essayPackageApi, "preview").mockRejectedValue(failure(422, "GRADING_FILE_WRONG_EXAM", "File này của đề khác."));
    show(<ImportGradesDialog examId="e1" onHide={vi.fn()} />);
    const input = screen.getByLabelText(t("chooseFiles"));
    await userEvent.upload(input, new File(["hỏng"], "a.zip"));
    expect(await screen.findByRole("alert")).toHaveTextContent(t("problem.badZip"));
    expect(preview).not.toHaveBeenCalled();
    await userEvent.upload(input, new File([GRADES], "cham-diem.md"));
    expect(await screen.findByText("File này của đề khác.")).toBeInTheDocument();
  });

  it("đóng giữa chừng: không gửi thêm bài mới", async () => {
    const { grade, unmount } = await openPreview(["AAAAAAAA", "BBBBBBBB", "CCCCCCCC", "DDDDDDDD", "EEEEEEEE"].map((c) => row(c)));
    const release: (() => void)[] = [];
    grade.mockImplementation(() => new Promise((resolve) => release.push(() => resolve(result))));
    await userEvent.click(button("confirm", { value: 5 }));
    await waitFor(() => expect(grade).toHaveBeenCalledTimes(3));
    unmount();
    release.forEach((r) => r());
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(grade).toHaveBeenCalledTimes(3);
  });
});

it("gửi một bài: multipart đủ điểm, giờ chấm đã thấy, ảnh và trang cùng thứ tự", async () => {
  const request = vi.spyOn(apiClient, "request").mockResolvedValue({ data: { data: result } });
  await essayPackageApi.gradeWithImages("a1", "q1", {
    score: 0, comment: null, expectedGradedAt: null, images: [{ page: 2, file: new File([JPG], "x.jpg") }, { page: 3, file: new File([JPG], "y.jpg") }],
  });
  const config = request.mock.calls[0]![0];
  const form = config.data as FormData;
  expect(config.url).toBe("/admin/attempts/a1/questions/q1/manual-grade/with-images");
  expect(form.get("score")).toBe("0");
  expect(form.has("comment")).toBe(false);
  expect(form.has("expectedGradedAt")).toBe(false);
  expect(form.getAll("pages")).toEqual(["2", "3"]);
  expect((form.getAll("images") as File[]).map((f) => f.name)).toEqual(["x.jpg", "y.jpg"]);
});
