import type { ReactNode } from "react";
import type { TFunction } from "i18next";
import { useTranslation } from "react-i18next";
import { AnswerImageGallery } from "../../components/common/AnswerImageGallery";
import { MarkdownView } from "../../components/common/MarkdownView";
import { QuestionTimeBadge } from "../../components/common/QuestionTimeBadge";
import { TheoryBasisBox } from "../../components/common/TheoryBasisBox";
import type { ReviewQuestion } from "../../types/api";
import { formatAnswerNumber, formatNumber, optionLabel } from "../../utils/format";

type Status = "is-correct" | "is-wrong" | "is-voided" | "is-essay";

/**
 * Trạng thái hiển thị của câu. Câu tự luận không có đúng / sai: không tính điểm (D-70) hoặc giáo viên chấm (D-80, maxScore > 0).
 */
export function reviewStatus(q: { isVoided: boolean; isCorrect: boolean | null; type?: string; maxScore?: number }): Status {
  if (q.type === "ESSAY" && q.isVoided && (q.maxScore ?? 0) > 0) return "is-voided";
  if (q.type === "ESSAY" || (q.isCorrect === null && !q.isVoided)) return "is-essay";
  return q.isVoided ? "is-voided" : q.isCorrect ? "is-correct" : "is-wrong";
}

/** Câu cần để xem lại; isCorrect / score null = không chấm (dữ liệu trang giáo viên). */
export type ReviewItem = Omit<ReviewQuestion, "isCorrect" | "score"> & { isCorrect: boolean | null; score: number | null };

/** student: "Bạn chọn"; teacher: "Học sinh chọn". */
type Audience = "student" | "teacher";

/**
 * Một câu khi học viên xem lại bài: đầu câu (số câu, đúng / sai, điểm, thời gian), nội dung, bài làm so với đáp án, lời giải.
 * Màu chỉ dùng để báo đúng (xanh) / sai (đỏ), ở mức nhạt; còn lại trung tính.
 */
export function ReviewQuestionView({
  q,
  actions,
  extra,
  footer,
  audience = "student",
}: {
  q: ReviewItem;
  actions?: ReactNode;
  /** Nhãn thêm ở đầu câu (VD "Đánh dấu xem lại" trên trang giáo viên). */
  extra?: ReactNode;
  /** Nội dung thêm ở cuối câu (VD nút "Luyện 5 câu cùng dạng" cho câu sai, D-64). */
  footer?: ReactNode;
  audience?: Audience;
}) {
  const { t } = useTranslation();
  const status = reviewStatus(q);
  return (
    <article id={`review-q-${q.order}`} className={`review-item ${status}`}>
      <header className="review-item-head">
        <span className="review-item-no">Câu {q.order}</span>
        <span className={`review-item-status ${status}`}>
          {status === "is-essay"
            ? essayLabel(q, t)
            : status === "is-voided"
              ? t("result.voided")
              : status === "is-correct"
                ? t("result.itemCorrect")
                : t("result.itemWrong")}
          {status !== "is-essay" && (
            <span className="review-item-score">
              {" · "}
              {q.score === null ? "—" : formatNumber(q.score)}/{formatNumber(q.maxScore)} {t("result.points")}
            </span>
          )}
        </span>
        <QuestionTimeBadge timeSpentSeconds={q.timeSpentSeconds} slowThresholdSeconds={q.slowThresholdSeconds} />
        {extra}
        {actions && <span className="ms-auto">{actions}</span>}
      </header>

      <div className="review-item-content">
        <MarkdownView content={q.content} format={q.contentFormat} />
      </div>

      {q.type === "TRUE_FALSE" ? (
        <TrueFalseReview q={q} />
      ) : q.type === "FILL_IN" ? (
        <FillInReview q={q} />
      ) : q.type === "ESSAY" ? (
        <TextAnswerReview q={q} />
      ) : (
        <ChoiceReview q={q} audience={audience} />
      )}

      <TheoryBasisBox content={q.theoryBasis} />

      {q.manualComment && (
        <div className="review-note">
          <div className="review-note-title">{t("result.graderComment")}</div>
          <div className="text-break" style={{ whiteSpace: "pre-wrap" }}>{q.manualComment}</div>
        </div>
      )}

      {q.explanation && (
        <div className="review-note">
          <div className="review-note-title">{t(status === "is-essay" ? "result.modelAnswer" : "result.explanation")}</div>
          <MarkdownView content={q.explanation} />
        </div>
      )}

      {footer}
    </article>
  );
}

/** Đề không chấm tay: maxScore = 0; score null = giáo viên chưa chấm. */
function essayLabel(q: ReviewItem, t: TFunction): string {
  if (q.maxScore === 0) return t("result.essayNoScore");
  return q.score === null ? t("result.essayPending") : t("result.essayScore", { score: formatNumber(q.score), max: formatNumber(q.maxScore) });
}

/** Chọn một / nhiều đáp án: mỗi phương án một dòng, nhãn bên phải cho phương án đã chọn và đáp án đúng. */
function ChoiceReview({ q, audience }: { q: ReviewItem; audience: Audience }) {
  const { t } = useTranslation();
  return (
    <>
      <ul className="review-options">
        {q.options.map((o, index) => {
          const selected = q.selectedOptions.includes(o.code);
          const correct = q.correctOptions.includes(o.code);
          const state = selected ? (correct ? "is-picked-correct" : "is-picked-wrong") : correct ? "is-answer" : "";
          const picked = audience === "teacher" ? t("result.studentPicked") : t("result.picked");
          const tag = selected ? (correct ? `${picked} · ${t("result.itemCorrect").toLowerCase()}` : picked) : correct ? t("result.correctAnswer") : null;
          return (
            <li key={o.code} className={`review-option ${state}`}>
              <span className="review-option-key">{optionLabel(index)}</span>
              <div className="review-option-text">
                <MarkdownView content={o.content} inline />
              </div>
              {tag && (
                <span className="review-option-tag">
                  <i className={`bi ${selected && !correct ? "bi-x-lg" : "bi-check-lg"} me-1`} aria-hidden="true" />
                  {tag}
                </span>
              )}
            </li>
          );
        })}
      </ul>
      {q.selectedOptions.length === 0 && <div className="text-secondary fst-italic mt-2">{t("result.blank")}</div>}
    </>
  );
}

/** Trả lời ngắn: bài làm và (khi sai) đáp án đúng, hiển thị theo ô như lúc làm bài. */
function FillInReview({ q }: { q: ReviewItem }) {
  const { t } = useTranslation();
  const correct = q.answerDataType === "NUMBER" ? formatAnswerNumber(q.correctAnswerNumber) : (q.acceptedAnswers[0] ?? "");
  return (
    <dl className="review-answer">
      <div>
        <dt>{t("result.studentAnswer")}</dt>
        <dd>
          {q.answerText?.trim() ? (
            <AnswerBoxes value={q.answerText.trim()} tone={q.isCorrect ? "is-correct" : "is-wrong"} />
          ) : (
            <span className="text-secondary fst-italic fw-normal">{t("result.blank")}</span>
          )}
        </dd>
      </div>
      {!q.isCorrect && correct && (
        <div>
          <dt>{t("result.correctAnswer")}</dt>
          <dd>
            <AnswerBoxes value={correct} tone="is-correct" />
          </dd>
        </div>
      )}
    </dl>
  );
}

function AnswerBoxes({ value, tone }: { value: string; tone: "is-correct" | "is-wrong" }) {
  return (
    <span className={`answer-boxes ${tone}`} aria-label={value}>
      {value.split("").map((c, i) => (
        <span key={i} className="answer-box" aria-hidden="true">
          {c === " " ? " " : c}
        </span>
      ))}
    </span>
  );
}

/** Tự luận: bài làm và ảnh giáo viên đã chữa (điểm, nhận xét hiện ở nơi khác). */
function TextAnswerReview({ q }: { q: ReviewItem }) {
  const { t } = useTranslation();
  return (
    <dl className="review-answer">
      <div>
        <dt>{t("result.studentAnswer")}</dt>
        <dd className="text-break fw-normal" style={{ whiteSpace: "pre-wrap" }}>
          {q.answerText?.trim() || (!q.images?.length && <span className="text-secondary fst-italic fw-normal">{t("result.blank")}</span>)}
          <AnswerImageGallery images={q.images} />
        </dd>
      </div>
      {!!q.gradedImages?.length && (
        <div>
          <dt>{t("answerImages.graded")}</dt>
          <dd>
            <AnswerImageGallery images={q.gradedImages} />
          </dd>
        </div>
      )}
    </dl>
  );
}

/** Lựa chọn Đúng / Sai của học viên cho từng mệnh đề (answerText dạng JSON, hoặc mã đã chọn). */
function readTrueFalseChoices(q: ReviewItem): Record<string, boolean> {
  const text = q.answerText?.trim() ?? "";
  if (text.startsWith("{")) {
    try {
      return JSON.parse(text) as Record<string, boolean>;
    } catch {
      return {};
    }
  }
  const choices: Record<string, boolean> = {};
  if (q.selectedOptions.length > 0) {
    // Giống TrueFalseGrader: không có JSON thì chỉ mã đã chọn là "Đúng", mệnh đề còn lại là chưa trả lời.
    for (const code of q.selectedOptions) choices[code] = true;
  } else if (q.options.length === 1 && text) {
    const v = text.toLowerCase();
    if (v === "true" || v === "đúng") choices[q.options[0]!.code] = true;
    if (v === "false" || v === "sai") choices[q.options[0]!.code] = false;
  }
  return choices;
}

/**
 * Đúng / Sai. Câu một mệnh đề kiểu cũ lưu hai phương án mã TRUE / FALSE: hiện "Bạn chọn / Đáp án" trên một dòng.
 * Câu nhiều mệnh đề: bảng mỗi mệnh đề một dòng, cột cuối đánh dấu đúng / sai.
 */
function TrueFalseReview({ q }: { q: ReviewItem }) {
  const { t } = useTranslation();
  const label = (v: boolean | undefined) => (v === undefined ? t("result.notChosen") : v ? t("result.true") : t("result.false"));
  const codes = q.options.map((o) => o.code).sort().join(",");

  if (codes === "FALSE,TRUE") {
    const picked = q.selectedOptions[0];
    const answer = q.correctOptions[0];
    return (
      <dl className="review-answer">
        <div>
          <dt>{t("result.studentAnswer")}</dt>
          <dd className={picked ? `review-item-status ${q.isCorrect ? "is-correct" : "is-wrong"}` : undefined}>
            {picked ? label(picked === "TRUE") : <span className="text-secondary fst-italic fw-normal">{t("result.blank")}</span>}
          </dd>
        </div>
        <div>
          <dt>{t("result.correctAnswer")}</dt>
          <dd>{answer ? label(answer === "TRUE") : "—"}</dd>
        </div>
      </dl>
    );
  }

  const choices = readTrueFalseChoices(q);
  return (
    <div className="table-responsive">
      <table className="table review-tf mb-0 align-middle">
        <thead>
          <tr>
            <th>{t("result.statement")}</th>
            <th className="text-center">{t("result.studentAnswer")}</th>
            <th className="text-center">{t("result.correctAnswer")}</th>
            <th className="text-center" aria-label={t("result.itemCorrect")} />
          </tr>
        </thead>
        <tbody>
          {q.options.map((o, i) => {
            const picked = choices[o.code];
            const answer = q.correctOptions.includes(o.code);
            const ok = picked !== undefined && picked === answer;
            return (
              <tr key={o.code}>
                <td>
                  <span className="review-tf-key">{String.fromCharCode(97 + i)})</span>
                  <MarkdownView content={o.content} inline />
                </td>
                <td className="text-center">{label(picked)}</td>
                <td className="text-center">{label(answer)}</td>
                <td className="text-center">
                  <i className={`bi ${ok ? "bi-check-lg text-success" : "bi-x-lg text-danger"}`} title={ok ? t("result.itemCorrect") : t("result.itemWrong")} />
                </td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
