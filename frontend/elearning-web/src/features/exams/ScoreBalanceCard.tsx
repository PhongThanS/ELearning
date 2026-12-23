import { useState } from "react";
import { Badge, Button, Card, Form, InputGroup, Table } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { ScoreInput } from "../../components/common/ScoreInput";
import { examsApi } from "../../services/api";
import { formatNumber } from "../../utils/format";
import { parseScore, parseTwoDecimals, scoreText, sumScores } from "../../utils/score";
import type { QuestionType, VersionDetail } from "../../types/api";
import { distributeScores } from "./scoreBalance";
import { isVersionConflict, type VersionChange } from "./versionChange";

const TYPES: QuestionType[] = ["SINGLE_CHOICE", "MULTIPLE_CHOICE", "TRUE_FALSE", "FILL_IN", "ESSAY"];
const TARGET_TOTAL = 10;

interface BalanceRow {
  key: string;
  label: string;
  /** Câu cố định của dòng, hoặc đúng một quy tắc pool. */
  ids: string[];
  /** Số câu mỗi học viên làm. */
  count: number;
}

/**
 * Cân đối điểm (D-82): mỗi loại câu cố định và mỗi quy tắc pool một dòng. Chỉ sửa trên màn hình, bấm "Áp dụng" mới lưu, một
 * lần cho cả đề. Câu tự luận và quy tắc pool loại Tự luận của phiên bản không chấm tay thì không tính điểm nên không có ở
 * đây, giống cách server tính tổng điểm của phiên bản.
 */
export function ScoreBalanceCard({ examId, version, change }: { examId: string; version: VersionDetail; change: VersionChange }) {
  const { t } = useTranslation();
  /** Điểm mới theo id câu / id quy tắc; không có thì giữ điểm đang lưu. */
  const [edits, setEdits] = useState<Record<string, number>>({});
  /** Chữ đang gõ ở ô của từng dòng (kể cả khi chưa hợp lệ). */
  const [texts, setTexts] = useState<Record<string, string>>({});
  const [total, setTotal] = useState(String(TARGET_TOTAL));
  const [error, setError] = useState<string | null>(null);

  const essaysCounted = version.essayGradingMode === "MANUAL";
  const allFixed = version.questions.filter((q) => q.poolRuleId === null).sort((a, b) => a.order - b.order);
  const fixed = allFixed.filter((q) => essaysCounted || q.questionType !== "ESSAY");
  const pools = version.poolRules.filter((r) => essaysCounted || r.questionType !== "ESSAY");
  const saved = new Map<string, number>([...fixed.map((q) => [q.id, q.score] as const), ...pools.map((r) => [r.id, r.scorePerQuestion] as const)]);
  const scoreOf = (id: string) => edits[id] ?? saved.get(id) ?? 0;

  const rows: BalanceRow[] = [
    ...TYPES.map((type) => {
      const ids = fixed.filter((q) => q.questionType === type).map((q) => q.id);
      return { key: type, label: t(`enums.questionType.${type}`), ids, count: ids.length };
    }).filter((r) => r.count > 0),
    ...pools.map((r) => ({ key: r.id, label: t("scoring.poolRow", { order: r.order }), ids: [r.id], count: r.drawCount })),
  ];
  if (rows.length === 0) {
    return null;
  }

  const rowTotal = (r: BalanceRow) => sumScores(r.ids.map((id) => ({ score: scoreOf(id), count: r.count / r.ids.length })));
  const sum = sumScores(rows.map((r) => ({ score: rowTotal(r) })));
  const changed = [...saved].filter(([id, score]) => scoreOf(id) !== score).map(([id]) => id);
  const invalid = Object.entries(texts).some(([key, text]) => rows.some((r) => r.key === key) && text.trim() !== "" && parseScore(text) === null);

  /** Các câu trong dòng khác điểm nhau (sau khi chia lẻ): ô để trống, ghi khoảng điểm. */
  const display = (r: BalanceRow) => {
    const scores = r.ids.map(scoreOf);
    const min = Math.min(...scores);
    const max = Math.max(...scores);
    return {
      value: texts[r.key] ?? (min === max ? scoreText(min) : ""),
      placeholder: min === 0 ? t("scoring.missing") : min === max ? scoreText(min) : `${scoreText(min)} – ${scoreText(max)}`,
    };
  };

  const setRow = (r: BalanceRow, text: string) => {
    const score = parseScore(text);
    setTexts({ ...texts, [r.key]: text });
    setEdits((prev) => {
      const next = Object.fromEntries(Object.entries(prev).filter(([id]) => !r.ids.includes(id)));
      return score === null ? next : { ...next, ...Object.fromEntries(r.ids.map((id) => [id, score])) };
    });
  };

  const distribute = () => {
    const value = parseTwoDecimals(total);
    const result = value ? distributeScores(value, fixed.map((q) => q.id), pools) : null;
    if (!result || "error" in result) {
      setError(t(result ? `scoring.distributeErrors.${result.error}` : "scoring.totalInvalid"));
      return;
    }
    setError(null);
    setTexts({});
    setEdits(result.scores);
  };

  const reset = () => {
    setTexts({});
    setEdits({});
    setError(null);
  };

  const apply = () => {
    const rules = new Set(pools.map((r) => r.id));
    change.mutate(
      () =>
        examsApi.updateScores(examId, version.id, {
          questions: changed.filter((id) => !rules.has(id)).map((id) => ({ examQuestionId: id, score: scoreOf(id) })),
          poolRules: changed.filter((id) => rules.has(id)).map((id) => ({ poolRuleId: id, scorePerQuestion: scoreOf(id) })),
        }),
      {
        onSuccess: reset,
        // Người khác vừa lưu điểm: bỏ số đang sửa để thấy điểm mới nhất, tránh bấm lại là ghi đè. Lỗi khác thì giữ để sửa tiếp
        onError: (e) => {
          if (isVersionConflict(e)) reset();
        },
      },
    );
  };

  return (
    <Card className="mb-3" data-testid="score-balance">
      <Card.Body>
        <h2 className="h6">{t("scoring.title")}</h2>
        <p className="small text-secondary mb-2">{t("scoring.hint")}</p>
        <Form
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            if (!invalid && changed.length > 0 && !change.isPending) apply();
          }}
        >
          <Table size="sm" responsive className="mb-2 align-middle">
            <thead>
              <tr>
                <th>{t("scoring.group")}</th>
                <th className="text-end">{t("scoring.count")}</th>
                <th style={{ width: 140 }}>{t("scoring.perQuestion")}</th>
                <th className="text-end">{t("scoring.subtotal")}</th>
              </tr>
            </thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.key}>
                  <td className="small">{r.label}</td>
                  <td className="text-end">{r.count}</td>
                  <td>
                    <ScoreInput size="sm" aria-label={`${t("scoring.perQuestion")}: ${r.label}`} {...display(r)} onChange={(text) => setRow(r, text)} />
                  </td>
                  <td className="text-end">{formatNumber(rowTotal(r))}</td>
                </tr>
              ))}
            </tbody>
          </Table>
          {allFixed.length > fixed.length && <div className="small text-secondary mb-2">{t("scoring.essaySkipped", { value: allFixed.length - fixed.length })}</div>}
          {version.poolRules.length > pools.length && <div className="small text-secondary mb-2">{t("scoring.essayPoolSkipped", { value: version.poolRules.length - pools.length })}</div>}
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
                  setError(null);
                }}
              />
              <Button variant="outline-primary" onClick={distribute}>{t("scoring.distribute")}</Button>
            </InputGroup>
            <Badge bg={sum === TARGET_TOTAL ? "success" : "warning"} text={sum === TARGET_TOTAL ? undefined : "dark"} data-testid="score-balance-total">
              {t("scoring.totalValue", { score: formatNumber(sum) })}
            </Badge>
            {sum !== TARGET_TOTAL && <span className="small text-secondary">{t("scoring.notTen")}</span>}
            <span className="ms-auto d-flex gap-2">
              {(changed.length > 0 || Object.keys(texts).length > 0) && (
                <Button size="sm" variant="outline-secondary" onClick={reset}>{t("common.cancel")}</Button>
              )}
              <Button size="sm" type="submit" disabled={invalid || changed.length === 0 || change.isPending}>{t("scoring.apply")}</Button>
            </span>
          </div>
        </Form>
        {error && <div className="small text-danger mt-1" role="alert">{error}</div>}
        {invalid && <div className="small text-danger mt-1" role="alert">{t("scoring.invalid")}</div>}
        {changed.length > 0 && !invalid && <div className="small text-primary mt-1">{t("scoring.unsaved")}</div>}
      </Card.Body>
    </Card>
  );
}
