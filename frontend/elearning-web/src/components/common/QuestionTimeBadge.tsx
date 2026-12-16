import { useTranslation } from "react-i18next";
import { formatDuration } from "../../utils/format";

/** Câu làm lâu: thời gian đo được vượt ngưỡng theo loại câu và mức độ (docs/02-nghiep-vu.md mục 6.8). */
export function isSlowQuestion(timeSpentSeconds: number | null | undefined, slowThresholdSeconds: number | null | undefined): boolean {
  return timeSpentSeconds != null && slowThresholdSeconds != null && timeSpentSeconds > slowThresholdSeconds;
}

/**
 * Thời gian làm một câu khi xem lại bài, kèm nhắc "Làm lâu" khi vượt ngưỡng.
 * Lượt thi làm trước khi có tính năng (chưa ghi nhận) thì không hiện gì.
 */
export function QuestionTimeBadge({ timeSpentSeconds, slowThresholdSeconds }: { timeSpentSeconds?: number | null; slowThresholdSeconds?: number | null }) {
  const { t } = useTranslation();
  if (timeSpentSeconds == null) {
    return null;
  }
  const slow = isSlowQuestion(timeSpentSeconds, slowThresholdSeconds);
  const limitMinutes = slowThresholdSeconds != null ? Math.round(slowThresholdSeconds / 60) : null;
  return (
    <span className="q-time" title={t("result.questionTimeHint")}>
      <i className="bi bi-stopwatch" aria-hidden="true" />
      {formatDuration(timeSpentSeconds)}
      {slow && (
        <span className="q-time-slow" title={t("result.slowQuestionHint", { minutes: limitMinutes })}>
          {t("result.slowQuestion", { minutes: limitMinutes })}
        </span>
      )}
    </span>
  );
}
