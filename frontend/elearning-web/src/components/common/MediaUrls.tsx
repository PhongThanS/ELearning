import { createContext, useContext, type ReactNode } from "react";
import type { MediaUrlMap } from "../../types/api";

/** Dùng chung một object rỗng: object mới mỗi lần vẽ sẽ làm mọi MarkdownView bên trong dựng lại. */
const NO_MEDIA: MediaUrlMap = {};
const MediaUrlsContext = createContext<MediaUrlMap>(NO_MEDIA);

/**
 * Bảng ảnh (id → URL đã ký) của DTO đang hiển thị (D-27). Mọi MarkdownView bên trong dùng bảng này để
 * hiển thị `![](media:<id>)`; ảnh không có trong bảng (ví dụ ảnh của giải thích chưa được xem) không được tải.
 */
export function MediaUrls({ value, children }: { value: MediaUrlMap | undefined; children: ReactNode }) {
  return <MediaUrlsContext.Provider value={value ?? NO_MEDIA}>{children}</MediaUrlsContext.Provider>;
}

export function useMediaUrls(): MediaUrlMap {
  return useContext(MediaUrlsContext);
}

export const MEDIA_SCHEME = "media:";

/** URL của các ảnh `media:<id>` xuất hiện trong những đoạn nội dung này (để tải trước). */
export function mediaUrlsIn(texts: string[], media: MediaUrlMap): string[] {
  const all = texts.join("\n").toLowerCase();
  return Object.entries(media).filter(([id]) => all.includes(`${MEDIA_SCHEME}${id.toLowerCase()}`)).map(([, url]) => url);
}

/** URL đã ký cho `media:<id>`; chuỗi rỗng nếu không có (react-markdown bỏ ảnh có src rỗng). */
export function resolveMediaUrl(url: string, media: MediaUrlMap): string {
  return media[url.slice(MEDIA_SCHEME.length).toLowerCase()] ?? "";
}
