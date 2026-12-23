import { useState } from "react";
import { Alert, Button, Form, InputGroup, Table } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { ScoreInput } from "../../components/common/ScoreInput";
import { formatNumber } from "../../utils/format";
import { parseTwoDecimals, scoreText } from "../../utils/score";
import { distributeScores } from "../exams/scoreBalance";
import type { ExamKind } from "../../types/api";
import type { DrawInput, DrawMode, DrawRow } from "./importDraw";

const MODES: DrawMode[] = ["ALL", "TYPE", "LEVEL"];
const KINDS: ExamKind[] = ["GRADED", "PRACTICE"];

/** Form "Tạo đề bốc ngẫu nhiên từ file này" trong hộp thoại Import (D-81). Trạng thái do hộp thoại giữ. */
export function ImportDrawForm({
  kind,
  onKind,
  mode,
  onMode,
  rows,
  onInput,
  questionCount,
  totalScore,
  skippedEssays,
  unleveled,
}: {
  kind: ExamKind;
  onKind: (kind: ExamKind) => void;
  mode: DrawMode;
  onMode: (mode: DrawMode) => void;
  rows: DrawRow[];
  onInput: (changes: Record<string, DrawInput>) => void;
  questionCount: number;
  totalScore: number;
  skippedEssays: number;
  unleveled: number;
}) {
  const { t } = useTranslation();
  const [total, setTotal] = useState("10");
  const [splitError, setSplitError] = useState<string | null>(null);

  const rowName = ({ group }: DrawRow) =>
    group.questionType ? t(`enums.questionType.${group.questionType}`) : group.difficulty ? t(`enums.difficulty.${group.difficulty}`) : t("importDraw.wholeFile");

  const split = () => {
    const value = parseTwoDecimals(total);
    const drawn = rows.filter((r) => r.draw > 0);
    const result = value ? distributeScores(value, [], drawn.map((r) => ({ id: r.group.key, drawCount: r.draw }))) : null;
    if (!result || "error" in result) {
      setSplitError(t(result ? `scoring.distributeErrors.${result.error}` : "scoring.totalInvalid"));
      return;
    }
    setSplitError(null);
    onInput(Object.fromEntries(drawn.map((r) => [r.group.key, { ...r.input, score: scoreText(result.scores[r.group.key]) }])));
  };

  return (
    <div className="border rounded p-3 mt-2" data-testid="import-draw">
      <div className="d-flex flex-wrap gap-3 mb-2" role="radiogroup" aria-label={t("importDraw.kind")}>
        <span className="small fw-semibold">{t("importDraw.kind")}</span>
        {KINDS.map((k) => (
          <Form.Check key={k} type="radio" id={`import-draw-kind-${k}`} name="import-draw-kind" className="small" checked={kind === k} onChange={() => onKind(k)} label={t(`importDraw.kinds.${k}`)} />
        ))}
      </div>
      <div className="d-flex flex-wrap gap-3 mb-2" role="radiogroup" aria-label={t("importDraw.mode")}>
        <span className="small fw-semibold">{t("importDraw.mode")}</span>
        {MODES.map((m) => (
          <Form.Check key={m} type="radio" id={`import-draw-mode-${m}`} name="import-draw-mode" className="small" checked={mode === m} onChange={() => onMode(m)} label={t(`importDraw.modes.${m}`)} />
        ))}
      </div>

      {rows.length > 0 && (
        <Table size="sm" className="align-middle mb-2">
          <thead>
            <tr className="small">
              <th>{t("importDraw.group")}</th>
              <th className="text-end">{t("importDraw.available")}</th>
              <th style={{ width: 130 }}>{t("importDraw.draw")}</th>
              <th style={{ width: 130 }}>{t("scoring.perQuestion")}</th>
            </tr>
          </thead>
          <tbody>
            {rows.map((row) => {
              const name = rowName(row);
              const { group, input, error } = row;
              return (
                <tr key={group.key}>
                  <td>
                    {name}
                    {error && <div className="small text-danger" role="alert">{t(`importDraw.errors.${error}`, { available: group.available })}</div>}
                  </td>
                  <td className="text-end">{group.available}</td>
                  <td>
                    <Form.Control
                      size="sm"
                      type="number"
                      min={0}
                      max={group.available}
                      aria-label={`${t("importDraw.draw")}: ${name}`}
                      value={input.draw}
                      isInvalid={error === "DRAW_INVALID" || error === "DRAW_TOO_MANY"}
                      onChange={(e) => onInput({ [group.key]: { ...input, draw: e.target.value } })}
                    />
                  </td>
                  <td>
                    <ScoreInput
                      size="sm"
                      aria-label={`${t("scoring.perQuestion")}: ${name}`}
                      value={input.score}
                      isInvalid={error === "SCORE_REQUIRED"}
                      onChange={(score) => onInput({ [group.key]: { ...input, score } })}
                    />
                  </td>
                </tr>
              );
            })}
          </tbody>
        </Table>
      )}

      {rows.length === 0 && <Alert variant="warning" className="small py-2 mb-2">{t(mode === "LEVEL" ? "importDraw.noLevel" : "importDraw.noQuestion")}</Alert>}
      {unleveled > 0 && <div className="small text-warning-emphasis mb-2">{t("importDraw.unleveled", { value: unleveled })}</div>}
      {skippedEssays > 0 && <div className="small text-secondary mb-2">{t(kind === "PRACTICE" ? "importDraw.essaysPractice" : "importDraw.essaysSkipped", { value: skippedEssays })}</div>}

      <div className="d-flex flex-wrap align-items-center gap-2">
        <InputGroup size="sm" style={{ width: "auto" }}>
          <Form.Control
            type="text"
            inputMode="decimal"
            aria-label={t("scoring.total")}
            style={{ width: 70 }}
            value={total}
            onChange={(e) => {
              setTotal(e.target.value);
              setSplitError(null);
            }}
          />
          <Button variant="outline-primary" onClick={split}>{t("scoring.distribute")}</Button>
        </InputGroup>
        <span className={`small fw-semibold ${questionCount === 0 ? "text-danger" : ""}`} data-testid="import-draw-summary">
          {questionCount === 0 ? t("importDraw.empty") : t("importDraw.summary", { questions: questionCount, score: formatNumber(totalScore) })}
        </span>
      </div>
      {splitError && <div className="small text-danger mt-1" role="alert">{splitError}</div>}
      <div className="small text-secondary mt-2">{t("importDraw.draftHint")}</div>
    </div>
  );
}
