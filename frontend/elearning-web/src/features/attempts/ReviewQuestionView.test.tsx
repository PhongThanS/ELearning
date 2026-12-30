import { render, screen } from "@testing-library/react";
import { ReviewQuestionView, reviewStatus, type ReviewItem } from "./ReviewQuestionView";

describe("xem lại câu tự luận (D-70)", () => {
  it("ghi không tính điểm, hiện bài làm và đáp án mẫu, không có đúng / sai", () => {
    render(
      <ReviewQuestionView
        q={{
          id: "q1",
          order: 19,
          content: "Tính độ lớn hợp lực.",
          contentFormat: "MARKDOWN",
          type: "ESSAY",
          answerDataType: null,
          maxScore: 0,
          options: [],
          selectedOptions: [],
          answerText: "Bằng căn 7",
          correctOptions: [],
          acceptedAnswers: [],
          correctAnswerNumber: null,
          isCorrect: false,
          score: 0,
          isVoided: false,
          explanation: "Đáp số căn 7 N.",
          theoryBasis: null,
          manualComment: null,
        }}
      />,
    );
    expect(screen.getByText("Tự luận · không tính điểm")).toBeInTheDocument();
    expect(screen.getByText("Bằng căn 7")).toBeInTheDocument();
    expect(screen.getByText("Đáp án mẫu")).toBeInTheDocument();
    expect(screen.queryByText("Sai")).not.toBeInTheDocument();
    expect(reviewStatus({ type: "ESSAY", isCorrect: false, isVoided: false })).toBe("is-essay");
  });
});

describe("nhận xét của giáo viên", () => {
  it("giữ xuống dòng và hiện thẻ HTML như chữ thường (BUG-C03)", () => {
    const manualComment = "Thiếu bước cuối.\n<b>Xem lại</b> bài 3.";
    render(
      <ReviewQuestionView
        q={{
          id: "q1", order: 1, content: "Đề", contentFormat: "MARKDOWN", type: "ESSAY", answerDataType: null, maxScore: 1, options: [], selectedOptions: [],
          answerText: "Bài làm", correctOptions: [], acceptedAnswers: [], correctAnswerNumber: null, isCorrect: false, score: 0.5, isVoided: false,
          explanation: null, theoryBasis: null, manualComment,
        }}
      />,
    );
    const comment = screen.getByText((_, element) => element?.textContent === manualComment && element.children.length === 0);
    expect(comment).toHaveStyle({ whiteSpace: "pre-wrap" });
  });
});

const base = {
  id: "q1", order: 1, content: "Đề", contentFormat: "MARKDOWN", answerDataType: null, maxScore: 1, selectedOptions: [], answerText: null,
  correctOptions: ["A"], acceptedAnswers: [], correctAnswerNumber: null, isCorrect: false, score: 0, isVoided: false, explanation: null,
  theoryBasis: null, manualComment: null,
} satisfies Partial<ReviewItem>;

const options = ["A", "B", "C"].map((code) => ({ code, content: `Ý ${code}` }));

describe("câu bỏ trống và mệnh đề chưa chọn (khớp cách server chấm)", () => {
  it("ghi Bỏ trống khi câu chọn đáp án chưa được làm, không ghi khi đã chọn", () => {
    const { rerender } = render(<ReviewQuestionView q={{ ...base, type: "SINGLE_CHOICE", options }} />);
    expect(screen.getByText("Bỏ trống")).toBeInTheDocument();

    rerender(<ReviewQuestionView q={{ ...base, type: "SINGLE_CHOICE", options, selectedOptions: ["B"] }} />);
    expect(screen.queryByText("Bỏ trống")).not.toBeInTheDocument();
  });

  it("không suy mệnh đề không chọn thành Sai khi bài làm không có JSON", () => {
    render(<ReviewQuestionView q={{ ...base, type: "TRUE_FALSE", options, selectedOptions: ["A"] }} />);
    const rows = screen.getAllByRole("row").slice(1);
    expect(rows[0]).toHaveTextContent("Đúng");
    expect(screen.getAllByText("Chưa chọn")).toHaveLength(2);
  });
});
