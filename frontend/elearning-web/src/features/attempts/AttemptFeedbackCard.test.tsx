import { render, screen } from "@testing-library/react";
import { AttemptFeedbackCard } from "./AttemptFeedbackCard";

describe("thẻ nhận xét bài làm", () => {
  it("hiện mức tổng quát, ba nhóm câu và gợi ý ôn tập", () => {
    render(
      <AttemptFeedbackCard
        questions={[
          { order: 1, isCorrect: true, isVoided: false, timeSpentSeconds: 20, slowThresholdSeconds: 60 },
          { order: 2, isCorrect: false, isVoided: false, answered: true, timeSpentSeconds: 400, slowThresholdSeconds: 300 },
        ]}
      />,
    );
    expect(screen.getByText("Nhận xét bài làm")).toBeInTheDocument();
    expect(screen.getByText(/Em đã nắm được kiến thức cơ bản/)).toBeInTheDocument();
    expect(screen.getByText("Câu làm tốt")).toBeInTheDocument();
    expect(screen.getByText("Câu làm sai")).toBeInTheDocument();
    expect(screen.getByText("Câu làm quá thời gian")).toBeInTheDocument();
    expect(screen.getByText(/Ưu tiên ôn lại câu 2/)).toBeInTheDocument();
  });

  it("ẩn nhóm quá thời gian khi bài chưa có số liệu thời gian", () => {
    render(<AttemptFeedbackCard questions={[{ order: 1, isCorrect: true, isVoided: false }]} />);
    expect(screen.queryByText(/quá thời gian/)).not.toBeInTheDocument();
    expect(screen.getByText(/Giữ vững phong độ/)).toBeInTheDocument();
  });
});
