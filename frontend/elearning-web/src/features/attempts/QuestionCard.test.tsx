import { useState } from "react";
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

  it("đầu câu ghi loại câu và điểm", () => {
    const note = (over: object) => {
      const { unmount, container } = render(
        <QuestionCard
          question={{ ...base, type: "SINGLE_CHOICE", answerDataType: null, options: [], ...over }}
          total={5}
          draft={{ selectedOptions: [], answerText: null, isMarkedForReview: false }}
          onSelect={vi.fn()}
          onText={vi.fn()}
          onMark={vi.fn()}
        />,
      );
      const text = container.querySelector(".fw-semibold")!.textContent;
      unmount();
      return text;
    };
    expect(note({ type: "TRUE_FALSE", options: [{ code: "A", content: "x" }] })).toBe("Câu 1/5 (đúng / sai, 1 điểm)");
    expect(note({ type: "FILL_IN", answerDataType: "NUMBER", score: 0.5 })).toBe("Câu 1/5 (trả lời ngắn, 0,5 điểm)");
    // Đề không chấm tay: server trả score = 0 cho câu tự luận (D-80)
    expect(note({ type: "ESSAY", score: 0 })).toBe("Câu 1/5 (tự luận, không tính điểm)");
    expect(note({ type: "ESSAY", score: 2 })).toBe("Câu 1/5 (tự luận, 2 điểm)");
    expect(note({ score: 0.25 })).toBe("Câu 1/5 (0,25 điểm)");
    expect(note({ type: "MULTIPLE_CHOICE" })).toBe("Câu 1/5 (1 điểm)");
  });

  describe("câu Đúng/Sai theo mệnh đề", () => {
    function setup(codes: string[], draft: { selectedOptions: string[]; answerText: string | null }, readOnly = false) {
      const onSelect = vi.fn();
      const onText = vi.fn();
      render(
        <QuestionCard
          question={{ ...base, type: "TRUE_FALSE", answerDataType: null, options: codes.map((code) => ({ code, content: `Mệnh đề số ${code}` })) }}
          total={5}
          draft={{ ...draft, isMarkedForReview: false }}
          onSelect={onSelect}
          onText={onText}
          onMark={vi.fn()}
          readOnly={readOnly}
        />,
      );
      return { onSelect, onText };
    }
    const button = (name: string) => screen.getByRole("button", { name });

    it("mỗi mệnh đề một dòng a) … với hai nút chữ, nút đang chọn có aria-pressed", () => {
      setup(["A", "B", "C", "D"], { selectedOptions: ["A"], answerText: '{"A":true,"B":false}' });
      expect(screen.getByText("a)")).toBeInTheDocument();
      expect(screen.getByText("d)")).toBeInTheDocument();
      expect(button("Đúng, mệnh đề a")).toHaveTextContent("Đúng");
      expect(button("Đúng, mệnh đề a")).toHaveAttribute("aria-pressed", "true");
      expect(button("Sai, mệnh đề a")).toHaveAttribute("aria-pressed", "false");
      expect(button("Sai, mệnh đề b")).toHaveAttribute("aria-pressed", "true");
      expect(button("Đúng, mệnh đề c")).toHaveAttribute("aria-pressed", "false");
      expect(button("Sai, mệnh đề c")).toHaveAttribute("aria-pressed", "false");
    });

    it("dữ liệu gửi lên giữ nguyên định dạng: mã các mệnh đề Đúng và JSON mọi mệnh đề đã chọn", async () => {
      const { onSelect, onText } = setup(["A", "B"], { selectedOptions: ["A"], answerText: '{"A":true}' });
      await userEvent.click(button("Sai, mệnh đề b"));
      expect(onSelect).toHaveBeenLastCalledWith(["A"]);
      expect(onText).toHaveBeenLastCalledWith('{"A":true,"B":false}');
      await userEvent.click(button("Sai, mệnh đề a"));
      expect(onSelect).toHaveBeenLastCalledWith([]);
      expect(onText).toHaveBeenLastCalledWith('{"A":false}');
    });

    it("chọn được bằng bàn phím", async () => {
      const { onSelect, onText } = setup(["A", "B"], { selectedOptions: [], answerText: null });
      button("Đúng, mệnh đề b").focus();
      await userEvent.keyboard("{Enter}");
      expect(onSelect).toHaveBeenLastCalledWith(["B"]);
      expect(onText).toHaveBeenLastCalledWith('{"B":true}');
      await userEvent.tab();
      await userEvent.keyboard(" ");
      expect(onText).toHaveBeenLastCalledWith('{"B":false}');
    });

    it("câu một mệnh đề: chọn, bỏ chọn, và đọc được bài lưu kiểu cũ", async () => {
      const { onSelect, onText } = setup(["A"], { selectedOptions: [], answerText: "sai" });
      expect(button("Sai, mệnh đề a")).toHaveAttribute("aria-pressed", "true");
      await userEvent.click(button("Đúng, mệnh đề a"));
      expect(onSelect).toHaveBeenLastCalledWith(["A"]);
      expect(onText).toHaveBeenLastCalledWith('{"A":true}');
      await userEvent.click(button("Bỏ chọn"));
      expect(onSelect).toHaveBeenLastCalledWith([]);
      expect(onText).toHaveBeenLastCalledWith("");
    });

    it("xem trước ở trang soạn đề: không đổi được đáp án; dữ liệu hỏng không làm vỡ trang", async () => {
      const { onSelect, onText } = setup(["A", "B"], { selectedOptions: [], answerText: "{hỏng" }, true);
      expect(button("Đúng, mệnh đề a")).toBeDisabled();
      await userEvent.click(button("Đúng, mệnh đề a"));
      expect(onSelect).not.toHaveBeenCalled();
      expect(onText).not.toHaveBeenCalled();
    });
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

  describe("câu điền số: bàn phím số trên trang", () => {
    function NumberQuestion({ initial = "", readOnly = false }: { initial?: string; readOnly?: boolean }) {
      const [text, setText] = useState(initial);
      return (
        <>
          <QuestionCard
            question={{ ...base, type: "FILL_IN", answerDataType: "NUMBER", options: [] }}
            total={1}
            draft={{ selectedOptions: [], answerText: text, isMarkedForReview: false }}
            onSelect={vi.fn()}
            onText={setText}
            onMark={vi.fn()}
            readOnly={readOnly}
          />
          <output>{text}</output>
        </>
      );
    }
    const answer = () => screen.getByRole("status").textContent;
    const press = (name: string) => userEvent.click(screen.getByRole("button", { name }));

    it("bấm phím điền lần lượt từng ô, có dấu âm và dấu phẩy; Xóa lùi, Xóa hết", async () => {
      render(<NumberQuestion />);
      for (const key of ["Dấu âm", "2", "Dấu phẩy", "5"]) await press(key);
      expect(answer()).toBe("-2,5");
      await press("Xóa lùi");
      expect(answer()).toBe("-2,");
      await press("7");
      expect(answer()).toBe("-2,7");
      await press("Xóa hết");
      expect(answer()).toBe("");
    });

    it("không mở bàn phím điện thoại; bàn phím máy tính vẫn gõ được", async () => {
      render(<NumberQuestion />);
      const cells = screen.getAllByRole("textbox");
      for (const cell of cells) expect(cell).toHaveAttribute("inputmode", "none");
      await userEvent.type(cells[0]!, "5");
      expect(answer()).toBe("5");
    });

    it("bấm vào ô trống phía sau rồi gõ thì điền vào ô trống đầu tiên và chọn ô kế tiếp", async () => {
      render(<NumberQuestion initial="1" />);
      const cells = screen.getAllByRole("textbox");
      await userEvent.click(cells[3]!);
      await userEvent.keyboard("2");
      expect(answer()).toBe("12");
      expect(cells[2]).toHaveFocus();
    });

    it("chỉ xem thì không có bàn phím", () => {
      render(<NumberQuestion initial="5" readOnly />);
      expect(screen.queryByRole("group", { name: "Bàn phím số" })).toBeNull();
    });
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

  it("câu tự luận không có ô gõ, chỉ có phần đính kèm ảnh", () => {
    render(
      <QuestionCard
        question={{ ...base, type: "ESSAY", answerDataType: null, options: [] }}
        total={1}
        draft={{ selectedOptions: [], answerText: "Bài làm", isMarkedForReview: false }}
        onSelect={vi.fn()}
        onText={vi.fn()}
        onMark={vi.fn()}
        attachments={<p>Phần đính kèm ảnh</p>}
      />,
    );

    expect(screen.queryByRole("textbox")).not.toBeInTheDocument();
    expect(screen.getByText("Phần đính kèm ảnh")).toBeInTheDocument();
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
