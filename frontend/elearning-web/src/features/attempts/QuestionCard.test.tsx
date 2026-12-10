import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QuestionCard } from "./ExamPlayerPage";

const base = {
  id: "q1",
  order: 1,
  content: "Chọn **B**",
  contentFormat: "MARKDOWN" as const,
  score: 1,
};

describe("QuestionCard", () => {
  it("câu Đúng/Sai kiểu cũ (TRUE/FALSE): hai lựa chọn radio, chỉ chọn được một", async () => {
    const onSelect = vi.fn();
    render(
      <QuestionCard
        question={{ ...base, type: "TRUE_FALSE", answerDataType: null, options: [{ code: "TRUE", content: "" }, { code: "FALSE", content: "" }] }}
        total={1}
        draft={{ selectedOptions: ["TRUE"], answerText: null, isMarkedForReview: false }}
        onSelect={onSelect}
        onText={vi.fn()}
        onMark={vi.fn()}
      />,
    );

    expect(screen.getAllByRole("radio")).toHaveLength(2);
    expect(screen.getByRole("radio", { name: "Đúng" })).toBeChecked();
    await userEvent.click(screen.getByRole("radio", { name: "Sai" }));
    expect(onSelect).toHaveBeenLastCalledWith(["FALSE"]);
  });

  it("câu chọn nhiều: bật / tắt từng lựa chọn", async () => {
    const onSelect = vi.fn();
    render(
      <QuestionCard
        question={{ ...base, type: "MULTIPLE_CHOICE", answerDataType: null, options: [{ code: "A", content: "A1" }, { code: "B", content: "B1" }] }}
        total={5}
        draft={{ selectedOptions: ["A"], answerText: null, isMarkedForReview: false }}
        onSelect={onSelect}
        onText={vi.fn()}
        onMark={vi.fn()}
      />,
    );

    await userEvent.click(screen.getByRole("checkbox", { name: /B1/ }));
    expect(onSelect).toHaveBeenLastCalledWith(["A", "B"]);
    await userEvent.click(screen.getByRole("checkbox", { name: /A1/ }));
    expect(onSelect).toHaveBeenLastCalledWith([]);
  });

  it("nội dung lựa chọn render inline, không có phần tử block bên trong label", () => {
    render(
      <QuestionCard
        question={{ ...base, type: "SINGLE_CHOICE", answerDataType: null, options: [{ code: "A", content: "Dùng `async`\n\n**await**" }] }}
        total={1}
        draft={{ selectedOptions: [], answerText: null, isMarkedForReview: false }}
        onSelect={vi.fn()}
        onText={vi.fn()}
        onMark={vi.fn()}
      />,
    );

    const label = document.querySelector("label")!;
    expect(label.querySelector("div, p, pre")).toBeNull();
    expect(screen.getByText("async").tagName).toBe("CODE");
    expect(screen.getByRole("radio", { name: /await/ })).toBeInTheDocument();
  });

  it("câu điền số đang gõ dở không hiện cảnh báo, chỉ hiện từng ký tự", () => {
    render(
      <QuestionCard
        question={{ ...base, type: "FILL_IN", answerDataType: "NUMBER", options: [] }}
        total={5}
        draft={{ selectedOptions: [], answerText: "0,", isMarkedForReview: false }}
        onSelect={vi.fn()}
        onText={vi.fn()}
        onMark={vi.fn()}
      />,
    );

    // Câu điền số hiển thị dạng lưới, mỗi ký tự một ô (kiểu phiếu trả lời THPT).
    const cells = within(screen.getByRole("group", { name: "Các ô điền đáp án số" })).getAllByRole("textbox");
    expect(cells.map((c) => (c as HTMLInputElement).value).join("")).toBe("0,");
    for (const cell of cells) {
      expect(cell).not.toHaveClass("is-invalid");
      expect(cell).not.toHaveAttribute("aria-invalid");
    }
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.queryByText(/Số không hợp lệ/)).toBeNull();
  });

  it("câu điền số gõ bằng bàn phím của thiết bị, không có bàn phím ảo trên trang", async () => {
    const onText = vi.fn();
    render(
      <QuestionCard
        question={{ ...base, type: "FILL_IN", answerDataType: "NUMBER", options: [] }}
        total={1}
        draft={{ selectedOptions: [], answerText: "", isMarkedForReview: false }}
        onSelect={vi.fn()}
        onText={onText}
        onMark={vi.fn()}
      />,
    );

    const cells = screen.getAllByRole("textbox");
    for (const cell of cells) expect(cell).not.toHaveAttribute("inputmode", "none");
    expect(screen.queryByRole("button", { name: "7" })).toBeNull();
    expect(screen.queryByRole("button", { name: /Xóa lùi/ })).toBeNull();

    await userEvent.type(cells[0]!, "5");
    expect(onText).toHaveBeenLastCalledWith("5");
  });

  it("câu điền chữ dùng một ô nhập nhận được chữ cái", async () => {
    const onText = vi.fn();
    render(
      <QuestionCard
        question={{ ...base, type: "FILL_IN", answerDataType: "TEXT", options: [] }}
        total={1}
        draft={{ selectedOptions: [], answerText: "", isMarkedForReview: false }}
        onSelect={vi.fn()}
        onText={onText}
        onMark={vi.fn()}
      />,
    );

    await userEvent.type(screen.getByRole("textbox", { name: "Nhập câu trả lời" }), "a");
    expect(onText).toHaveBeenLastCalledWith("a");
    expect(screen.getAllByRole("textbox")).toHaveLength(1);
  });

  it("câu tự luận có ô soạn bài và bộ đếm ký tự", () => {
    render(
      <QuestionCard
        question={{ ...base, type: "ESSAY", answerDataType: null, options: [] }}
        total={1}
        draft={{ selectedOptions: [], answerText: "Bài làm", isMarkedForReview: false }}
        onSelect={vi.fn()}
        onText={vi.fn()}
        onMark={vi.fn()}
      />,
    );

    expect(screen.getByRole("textbox", { name: "Viết bài làm của bạn…" }).tagName).toBe("TEXTAREA");
    expect(screen.getByText("7 / 20000 ký tự")).toBeInTheDocument();
  });

  it("render Markdown nhưng không render HTML thô", () => {
    render(
      <QuestionCard
        question={{ ...base, content: "<script>alert(1)</script>\n\nChữ <b>thô</b> và **đậm**", type: "FILL_IN", answerDataType: "TEXT", options: [] }}
        total={1}
        draft={{ selectedOptions: [], answerText: null, isMarkedForReview: false }}
        onSelect={vi.fn()}
        onText={vi.fn()}
        onMark={vi.fn()}
      />,
    );

    expect(document.querySelector("script")).toBeNull();
    expect(screen.getByText("đậm").tagName).toBe("STRONG");
    expect(document.querySelector(".md-content b")).toBeNull();
  });
});
