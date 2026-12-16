import { Card } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { buildAttemptFeedback, type FeedbackQuestion } from "./attemptFeedback";

type Group = { key: "good" | "wrong" | "slow"; tone: "is-correct" | "is-wrong" | "is-slow"; orders: number[] };

/**
 * Nhận xét tự động sau khi làm xong đề (docs/02-nghiep-vu.md mục 6.9): mức tổng quát theo tỉ lệ đúng,
 * danh sách câu làm tốt, câu làm sai, câu làm quá thời gian (bấm số câu để tới câu đó) và gợi ý ôn tập.
 */
export function AttemptFeedbackCard({ questions, audience = "student" }: { questions: FeedbackQuestion[]; audience?: "student" | "teacher" }) {
  const { t } = useTranslation();
  const f = buildAttemptFeedback(questions);
  if (f.graded === 0 || f.level === null) {
    return null;
  }
  const hasTimes = questions.some((q) => q.timeSpentSeconds != null);
  const groups: Group[] = [
    { key: "good", tone: "is-correct", orders: f.good },
    { key: "wrong", tone: "is-wrong", orders: f.wrong },
    ...(hasTimes ? [{ key: "slow" as const, tone: "is-slow" as const, orders: f.slow }] : []),
  ];
  const tips = [
    f.slowWrong.length > 0 && t("result.feedback.tipSlowWrong", { list: f.slowWrong.join(", ") }),
    f.wrong.length > 0 && t("result.feedback.tipWrong", { count: f.wrong.length }),
    f.slow.length > 0 && t("result.feedback.tipSlow", { count: f.slow.length }),
    f.blank.length > 0 && t("result.feedback.tipBlank", { count: f.blank.length }),
    f.wrong.length === 0 && f.slow.length === 0 && t("result.feedback.tipPerfect"),
  ].filter((x): x is string => typeof x === "string");

  return (
    <Card className="attempt-feedback mb-3">
      <Card.Body>
        <h2 className="h6 mb-1">{t("result.feedback.title")}</h2>
        <p className="mb-3 text-secondary">
          {t(`result.feedback.${audience}.${f.level}`)} {t("result.feedback.rate", { correct: f.correct, total: f.graded })}
        </p>

        {groups.map((g) => (
          <div key={g.key} className="attempt-feedback-group">
            <div className="attempt-feedback-label">
              <span className={`status-dot ${g.tone}`} aria-hidden="true" />
              {t(`result.feedback.${g.key}Label`)}
              <span className="count">{g.orders.length}</span>
            </div>
            {g.orders.length === 0 ? (
              <div className="small text-secondary">{t(`result.feedback.${g.key}None`)}</div>
            ) : (
              <nav className="review-jump" aria-label={t(`result.feedback.${g.key}`, { count: g.orders.length })}>
                {g.orders.map((order) => (
                  <a key={order} href={`#review-q-${order}`} className={`review-jump-item ${g.tone}`} aria-label={`${t("result.jumpTo")} ${order}`}>
                    {order}
                  </a>
                ))}
              </nav>
            )}
          </div>
        ))}

        {tips.length > 0 && (
          <>
            <div className="small fw-semibold text-secondary mt-2 pt-2 border-top">{t("result.feedback.tipsTitle")}</div>
            <ul className="attempt-feedback-tips border-0 pt-1">
              {tips.map((tip) => (
                <li key={tip}>{tip}</li>
              ))}
            </ul>
          </>
        )}
      </Card.Body>
    </Card>
  );
}
