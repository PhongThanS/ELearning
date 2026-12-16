import { render, screen } from "@testing-library/react";
import { ReviewQuestionView, reviewStatus } from "./ReviewQuestionView";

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
