import type { ReactNode } from "react";
import { Form } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { MarkdownView } from "../../components/common/MarkdownView";
import type { VersionOption, VersionQuestion } from "../../types/api";
import { isClassic, isStatements, type AnswerKeyDraft } from "./answerKey";
import "./examPages.css";

/**
 * Ô sửa đáp án đúng theo loại câu, dùng ở tab "Sửa nội dung" và hộp "Sửa đáp án" của trang phiên bản.
 * `renderOption`: cách hiện chữ phương án (mặc định chỉ đọc).
 */
export function AnswerKeyFields({
  question,
  value,
  onChange,
  disabled = false,
  renderOption,
}: {
  question: VersionQuestion;
  value: AnswerKeyDraft;
  onChange: (next: AnswerKeyDraft) => void;
  disabled?: boolean;
  renderOption?: (option: VersionOption) => ReactNode;
}) {
  const { t } = useTranslation();
  const id = `key-${question.id}`;
  const order = question.order;

  if (question.questionType === "ESSAY") {
    return <p className="small text-secondary mb-0">{t("answerEdit.essayNoKey")}</p>;
  }

  if (question.questionType === "FILL_IN") {
    return question.answerDataType === "NUMBER" ? (
      <div className="ed-opt ok flex-wrap">
        <label className="text-secondary small" htmlFor={`${id}-number`}>{t("answerEdit.correctAnswer")}</label>
        <Form.Control id={`${id}-number`} size="sm" className="ed-number" inputMode="decimal" disabled={disabled} value={value.number}
          onChange={(e) => onChange({ ...value, number: e.target.value })} />
        <label className="text-secondary small" htmlFor={`${id}-tolerance`}>{t("answerEdit.tolerance")}</label>
        <Form.Control id={`${id}-tolerance`} size="sm" className="ed-number" inputMode="decimal" disabled={disabled} value={value.tolerance}
          onChange={(e) => onChange({ ...value, tolerance: e.target.value })} />
      </div>
    ) : (
      <Form.Group controlId={`${id}-accepted`}>
        <Form.Label className="small text-secondary mb-1">{t("answerEdit.acceptedAnswers")}</Form.Label>
        <Form.Control as="textarea" size="sm" rows={Math.min(5, Math.max(2, value.accepted.split("\n").length))} disabled={disabled} value={value.accepted}
          onChange={(e) => onChange({ ...value, accepted: e.target.value })} />
      </Form.Group>
    );
  }

  const statements = isStatements(question);
  const classic = isClassic(question);
  const multiple = question.questionType === "MULTIPLE_CHOICE";
  const setCode = (code: string, on: boolean) =>
    onChange({
      ...value,
      codes: statements || multiple ? (on ? [...value.codes.filter((c) => c !== code), code] : value.codes.filter((c) => c !== code)) : [code],
    });

  return (
    <div className="ed-ans">
      {[...question.options].sort((a, b) => a.displayOrder - b.displayOrder).map((o, i) => {
        const correct = value.codes.includes(o.optionCode);
        const content = renderOption?.(o) ?? <MarkdownView content={o.content} inline format={question.contentFormat} />;
        if (statements) {
          const letter = String.fromCharCode(97 + i);
          return (
            <div key={o.optionCode} className="ed-opt">
              <b>{letter})</b>
              <div className="ed-opt-text">{content}</div>
              <div className="btn-group btn-group-sm ed-ds" role="group" aria-label={t("answerEdit.statementKey", { order, letter })}>
                <button type="button" disabled={disabled} aria-pressed={correct} className={`btn ${correct ? "btn-success" : "btn-outline-secondary"}`}
                  onClick={() => setCode(o.optionCode, true)}>
                  {t("result.true")}
                </button>
                <button type="button" disabled={disabled} aria-pressed={!correct} className={`btn ${correct ? "btn-outline-secondary" : "btn-danger"}`}
                  onClick={() => setCode(o.optionCode, false)}>
                  {t("result.false")}
                </button>
              </div>
            </div>
          );
        }
        return (
          <div key={o.optionCode} className={`ed-opt ${correct ? "ok" : ""}`}>
            <Form.Check
              type={multiple ? "checkbox" : "radio"}
              id={`${id}-${o.optionCode}`}
              name={id}
              aria-label={t("answerEdit.optionKey", { order, code: o.optionCode })}
              disabled={disabled}
              checked={correct}
              onChange={(e) => setCode(o.optionCode, e.target.checked)}
            />
            {!classic && <b>{o.optionCode}.</b>}
            <div className="ed-opt-text">{content}</div>
          </div>
        );
      })}
    </div>
  );
}
