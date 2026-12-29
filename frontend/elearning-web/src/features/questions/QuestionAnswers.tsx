import { Badge } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { MarkdownView } from "../../components/common/MarkdownView";
import type { QuestionInput } from "../../types/api";
import { formatAnswerNumber } from "../../utils/format";

type AnswerFields = Pick<QuestionInput, "questionType" | "options" | "answerDataType" | "correctAnswerNumber" | "numericTolerance" | "acceptedAnswers">;

type Props = {
  question: AnswerFields;
  /** Tô nổi các chữ đã đánh dấu trong phương án (xem MarkdownView). */
  marks?: boolean;
};

/** Đáp án của câu hỏi cho người soạn: dùng ở phần xem trước khi soạn và màn "Rà câu trùng". */
export function QuestionAnswers({ question, marks }: Props) {
  return question.questionType === "FILL_IN" ? <FillInPreview question={question} /> : <OptionsPreview question={question} marks={marks} />;
}

/**
 * Phương án ở chế độ xem trước: nội dung hiển thị như học viên thấy (công thức, hình), đánh dấu đáp án đúng;
 * câu Đúng/Sai nhiều mệnh đề ghi Đúng / Sai cho từng mệnh đề.
 */
function OptionsPreview({ question, marks }: Props) {
  const { t } = useTranslation();
  const propositions = question.questionType === "TRUE_FALSE";
  return (
    <div className="d-grid gap-2">
      {question.options.map((o) => (
        <div
          key={o.optionCode}
          className={`d-flex align-items-center gap-2 px-3 py-2 rounded border ${
            !propositions && o.isCorrect ? "border-success bg-success-subtle" : "bg-white"
          }`}
        >
          <strong>{propositions ? `${o.optionCode})` : `${o.optionCode}.`}</strong>
          <div className="flex-grow-1 min-w-0">
            <MarkdownView content={o.content || "…"} inline marks={marks} />
          </div>
          {propositions ? (
            <Badge bg={o.isCorrect ? "success" : "danger"}>{o.isCorrect ? t("questionEditor.statementTrue") : t("questionEditor.statementFalse")}</Badge>
          ) : (
            o.isCorrect && (
              <Badge bg="success">
                <i className="bi bi-check-lg me-1" aria-hidden="true" />
                {t("questionEditor.correct")}
              </Badge>
            )
          )}
        </div>
      ))}
    </div>
  );
}

/** Câu điền đáp án ở chế độ xem trước: đáp án số (kèm sai số) hoặc các đáp án chữ được chấp nhận. */
function FillInPreview({ question }: { question: AnswerFields }) {
  const { t } = useTranslation();
  const answers =
    question.answerDataType === "NUMBER"
      ? question.correctAnswerNumber == null
        ? []
        : [`${formatAnswerNumber(question.correctAnswerNumber)}${question.numericTolerance ? ` (± ${formatAnswerNumber(question.numericTolerance)})` : ""}`]
      : question.acceptedAnswers.filter((a) => a.trim());
  if (answers.length === 0) {
    return <p className="text-secondary small mb-0">{t("questionEditor.noAnswer")}</p>;
  }
  return (
    <div className="d-flex flex-wrap gap-2">
      {answers.map((a) => (
        <span key={a} className="px-3 py-2 rounded border border-success bg-success-subtle fw-semibold">
          <i className="bi bi-check-lg me-1 text-success" aria-hidden="true" />
          {a}
        </span>
      ))}
    </div>
  );
}
