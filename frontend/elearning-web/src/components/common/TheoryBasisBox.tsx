import { useTranslation } from "react-i18next";
import type { ContentFormat, MediaUrlMap } from "../../types/api";
import { MarkdownView } from "./MarkdownView";

type Props = {
  content: string | null | undefined;
  format?: ContentFormat;
  media?: MediaUrlMap;
  className?: string;
};

/** Khung làm nổi bật cơ sở lý thuyết áp dụng cho câu hỏi (D-48). Không có nội dung thì không hiện gì. */
export function TheoryBasisBox({ content, format, media, className = "mt-2" }: Props) {
  const { t } = useTranslation();
  if (!content?.trim()) {
    return null;
  }
  return (
    <aside className={`theory-basis ${className}`} aria-label={t("theoryBasis.title")}>
      <div className="theory-basis-title">
        <i className="bi bi-journal-bookmark-fill me-2" aria-hidden="true" />
        {t("theoryBasis.title")}
      </div>
      <MarkdownView content={content} format={format} media={media} />
    </aside>
  );
}
