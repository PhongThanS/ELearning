import { useState } from "react";
import { Form } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { adminApi } from "../../services/api";
import { Pager } from "../../components/common/DataTable";
import { Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { Permissions } from "../../constants/permissions";
import { formatDuration, formatNumber, markdownExcerpt } from "../../utils/format";
import { useAuth } from "../auth/useAuth";
import type { ResultMatrixQuestion, ResultMatrixRow } from "../../types/api";
import { AttemptAnswersModal } from "./AttemptAnswersModal";
import { formatQuestionTime } from "./answerText";
import "./examPages.css";

const PAGE_SIZE = 100;

/** Màu "Số học sinh làm đúng": từ 60% xanh, từ 40% cam, còn lại đỏ. So bằng số nguyên để khỏi sai số thập phân. */
export function correctRateColor(correct: number, total: number): string {
  return correct * 10 >= total * 6 ? "#16a34a" : correct * 10 >= total * 4 ? "#d97706" : "#dc2626";
}

/** Bảng học sinh × câu của các lượt chính thức, theo từng phiên bản (D-76). Cần quyền Result.View. */
export function ResultMatrixTable({ examId }: { examId: string }) {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const canOpen = hasPermission(Permissions.AttemptView);
  const [versionId, setVersionId] = useState<string>();
  const [sortDir, setSortDir] = useState<"asc" | "desc">("desc");
  const [page, setPage] = useState(1);
  const [opened, setOpened] = useState<{ attemptId: string; name: string } | null>(null);
  const params = { versionId, sortBy: "totalScore" as const, sortDir, page, pageSize: PAGE_SIZE };
  const query = useQuery({
    queryKey: ["result-matrix", examId, params],
    queryFn: () => adminApi.resultMatrix(examId, params),
    placeholderData: keepPreviousData,
  });

  if (query.error) {
    return <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />;
  }
  if (!query.data) {
    return <Loading />;
  }
  const { questions, rows, versions } = query.data;

  return (
    <section className="mb-4">
      {versions.length > 1 && (
        <div className="d-flex align-items-center gap-2 mb-2">
          <label className="small text-secondary" htmlFor="matrix-version">{t("resultMatrix.version")}</label>
          <Form.Select
            id="matrix-version"
            size="sm"
            className="w-auto"
            value={versionId ?? query.data.versionId}
            onChange={(e) => {
              setVersionId(e.target.value);
              setPage(1);
            }}
          >
            {versions.map((v) => (
              <option key={v.versionId} value={v.versionId}>v{v.versionNumber} ({v.resultCount})</option>
            ))}
          </Form.Select>
        </div>
      )}
      {rows.items.length === 0 ? (
        <Empty text={t("resultMatrix.empty")} />
      ) : (
        <>
          <div className="sm-lg">
            <span><span className="sm-ok">✓</span> {t("resultMatrix.correct")}</span>
            <span><span className="sm-no">✗</span> {t("resultMatrix.wrong")}</span>
            <span><span className="sm-bl">–</span> {t("resultMatrix.blank")}</span>
            <span>{t("resultMatrix.timeHint")}</span>
            {canOpen && <span className="ms-auto">{t("resultMatrix.openHint")}</span>}
          </div>
          <div className="sm-wrap" tabIndex={0} role="region" aria-label={t("resultMatrix.tableLabel")}>
            <table className="sm-t">
              <thead>
                <tr>
                  <th className="nm" scope="col">{t("resultMatrix.student")}</th>
                  {questions.map((q) => (
                    <th key={q.examQuestionId} className="q" scope="col" title={`${t(`enums.questionType.${q.type}`)}: ${markdownExcerpt(q.contentPreview)}`}>
                      {q.order}
                      {q.isVoided && <span className="d-block fw-normal">{t("resultMatrix.voided")}</span>}
                    </th>
                  ))}
                  <th className="tm" scope="col">{t("resultMatrix.duration")}</th>
                  <th className="sc" scope="col" aria-sort={sortDir === "desc" ? "descending" : "ascending"}>
                    <button
                      type="button"
                      onClick={() => {
                        setSortDir(sortDir === "desc" ? "asc" : "desc");
                        setPage(1);
                      }}
                    >
                      {t("resultMatrix.score")} <span aria-hidden="true">{sortDir === "desc" ? "▼" : "▲"}</span>
                    </button>
                  </th>
                </tr>
              </thead>
              <tbody>
                {rows.items.map((r) => {
                  const name = r.fullName || r.userName;
                  return (
                    <tr key={r.attemptId}>
                      <td className="nm">
                        {canOpen ? (
                          <button type="button" onClick={() => setOpened({ attemptId: r.attemptId, name })}>{name}</button>
                        ) : (
                          <span className="sm-name">{name}</span>
                        )}
                        <small>{r.userName}</small>
                      </td>
                      {r.cells.map((cell, i) => (
                        <Cell key={questions[i]!.examQuestionId} cell={cell} question={questions[i]!} />
                      ))}
                      <td className="tm">{formatDuration(r.durationSeconds)}</td>
                      <td className="sc">{formatNumber(r.totalScore)}</td>
                    </tr>
                  );
                })}
              </tbody>
              <tfoot>
                <tr>
                  <td className="nm">{t("resultMatrix.correctCount")}</td>
                  {questions.map((q) => (
                    <td key={q.examQuestionId}>
                      {!q.isVoided && q.correctCount !== null && q.attemptCount > 0 && (
                        <span style={{ color: correctRateColor(q.correctCount, q.attemptCount) }}>{q.correctCount}/{q.attemptCount}</span>
                      )}
                    </td>
                  ))}
                  <td />
                  <td />
                </tr>
                <tr className="sm-avg">
                  <td className="nm">{t("resultMatrix.averageTime")}</td>
                  {questions.map((q) => <td key={q.examQuestionId}>{formatQuestionTime(q.averageTimeSeconds)}</td>)}
                  <td />
                  <td />
                </tr>
              </tfoot>
            </table>
          </div>
          <p className="small text-secondary mt-2">{t("resultMatrix.lowHint")}</p>
          <Pager data={rows} onPage={setPage} label={t("common.totalCount", { count: rows.totalCount })} />
        </>
      )}
      <AttemptAnswersModal attempt={opened} onHide={() => setOpened(null)} />
    </section>
  );
}

function Cell({ cell, question }: { cell: ResultMatrixRow["cells"][number]; question: ResultMatrixQuestion }) {
  const { t } = useTranslation();
  // Đề rút ngẫu nhiên: lượt này không gặp câu đó, khác với bỏ trống
  if (!cell) {
    return <td title={t("resultMatrix.notDrawn")} />;
  }
  const mark = question.isVoided
    ? { className: "sm-bl", symbol: "H", label: t("resultMatrix.voided") }
    : {
        CORRECT: { className: "sm-ok", symbol: "✓", label: t("resultMatrix.correct") },
        WRONG: { className: "sm-no", symbol: "✗", label: t("resultMatrix.wrong") },
        BLANK: { className: "sm-bl", symbol: "–", label: t("resultMatrix.blank") },
        // Đề chấm tay (D-80): câu được một phần điểm hiện số điểm giáo viên cho
        ESSAY:
          cell.score == null
            ? { className: "sm-bl", symbol: "TL", label: t("resultMatrix.essay") }
            : { className: "sm-bl", symbol: formatNumber(cell.score), label: t("resultMatrix.essayScore", { score: formatNumber(cell.score) }) },
      }[cell.state];
  return (
    <td title={mark.label}>
      <span className={mark.className} aria-hidden="true">{mark.symbol}</span>
      <span className="visually-hidden">{mark.label}</span>
      <span className="sm-tq">{formatQuestionTime(cell.timeSpentSeconds)}</span>
    </td>
  );
}
