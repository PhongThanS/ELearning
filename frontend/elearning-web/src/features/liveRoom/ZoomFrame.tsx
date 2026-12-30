import { useEffect, useRef } from "react";
import { useTranslation } from "react-i18next";
import type { LiveRoomJoin } from "../../types/api";

type FrameMessage = { type: "zoom-ready" | "zoom-joined" | "zoom-left" } | { type: "zoom-error"; code: string | number | null };

/**
 * Khung chứa Zoom Meeting SDK (public/zoom/room.html, D-109). Chữ ký chỉ được gửi cho khung cùng origin, sau khi khung báo sẵn sàng.
 * Không đặt chữ ký lên địa chỉ khung để nó không nằm trong lịch sử hay log.
 */
export function ZoomFrame({ room, onLeft, onError }: { room: LiveRoomJoin; onLeft: () => void; onError: (code: string | null) => void }) {
  const { t } = useTranslation();
  const frame = useRef<HTMLIFrameElement>(null);
  const latest = useRef({ room, onLeft, onError });
  useEffect(() => {
    latest.current = { room, onLeft, onError };
  });

  useEffect(() => {
    const onMessage = (event: MessageEvent<FrameMessage>) => {
      const target = frame.current?.contentWindow;
      if (!target || event.source !== target || event.origin !== window.location.origin) {
        return;
      }
      if (event.data.type === "zoom-ready") {
        target.postMessage({ type: "zoom-join", room: latest.current.room }, window.location.origin);
      } else if (event.data.type === "zoom-left") {
        latest.current.onLeft();
      } else if (event.data.type === "zoom-error") {
        latest.current.onError(event.data.code === null ? null : String(event.data.code));
      }
    };
    window.addEventListener("message", onMessage);
    return () => window.removeEventListener("message", onMessage);
  }, []);

  return (
    <iframe
      ref={frame}
      className="live-frame"
      src="/zoom/room.html"
      title={t("liveRoom.frameTitle")}
      allow="camera; microphone; display-capture; fullscreen; autoplay; screen-wake-lock"
    />
  );
}
