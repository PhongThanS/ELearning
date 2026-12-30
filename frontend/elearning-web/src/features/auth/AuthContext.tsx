import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { authApi } from "../../services/api";
import { refreshSession, setSessionHandlers, toApiError, tokenStore } from "../../services/apiClient";
import { userSession } from "../../services/userSession";
import type { AuthResponse, AuthUser } from "../../types/api";
import { AuthContext, type AuthContextValue, type AuthStatus, type SessionEnd } from "./useAuth";

const channelName = "elearning-auth";
const RESTORE_BACKOFF_MS = [3000, 5000, 10_000, 15_000];

/**
 * Trạng thái đăng nhập (docs/06-frontend.md mục 2):
 * - khi tải trang gọi /auth/refresh (trình duyệt tự gửi cookie HttpOnly) để lấy access token;
 * - mất mạng, 5xx hoặc 429 lúc đó thì giữ nguyên trang và tự thử lại, chỉ về trang đăng nhập khi server trả 401 / 403 (CS-105);
 * - access token chỉ nằm trong bộ nhớ;
 * - đăng xuất đồng bộ giữa các tab qua BroadcastChannel.
 */
export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<AuthStatus>("loading");
  const [user, setUser] = useState<AuthUser | null>(null);
  const [sessionEnd, setSessionEnd] = useState<SessionEnd | null>(null);
  const userIdRef = useRef<string | null>(null);
  const restoreRef = useRef<() => void>(() => undefined);

  /** Cập nhật giao diện theo phiên server trả; token của lượt refresh đã được apiClient đặt. */
  const showSession = useCallback((session: AuthResponse) => {
    userSession.setUser(session.user.id);
    userIdRef.current = session.user.id;
    setUser(session.user);
    setSessionEnd(null);
    setStatus("authenticated");
  }, []);

  const applySession = useCallback(
    (session: AuthResponse) => {
      tokenStore.set(session.accessToken);
      showSession(session);
    },
    [showSession],
  );

  const clearSession = useCallback(
    (reason: SessionEnd["reason"]) => {
      tokenStore.set(null);
      userSession.setUser(null);
      setSessionEnd(reason === "EXPIRED" ? { reason, userId: userIdRef.current } : { reason });
      userIdRef.current = null;
      setUser(null);
      setStatus("anonymous");
      queryClient.clear();
      // Phiên hết hạn giữa giờ thi: giữ backup để đăng nhập lại không mất câu trả lời chưa lưu.
      if (reason === "LOGOUT") {
        clearExamBackups();
      }
    },
    [queryClient],
  );

  useEffect(() => {
    setSessionHandlers({ expired: () => clearSession("EXPIRED"), refreshed: showSession });
    let cancelled = false;
    let running = false;
    let failures = 0;
    let timer: number | undefined;
    const startVersion = userSession.version();
    // Đã đăng nhập bằng form trong lúc còn thử lại: không đụng tới phiên mới
    const superseded = () => cancelled || userSession.version() !== startVersion;
    const restore = async () => {
      window.clearTimeout(timer);
      if (running || superseded()) {
        return;
      }
      running = true;
      try {
        const session = await refreshSession();
        if (session && !cancelled) {
          showSession(session);
        } else if (!superseded()) {
          setStatus("anonymous");
        }
      } catch (error) {
        // SESSION_CHANGED: đã đăng nhập / đăng xuất trong lúc chờ, nơi đó đã đặt trạng thái
        if (!superseded() && toApiError(error).code !== "SESSION_CHANGED") {
          setStatus("unavailable");
          // Lệch ngẫu nhiên để cả phòng thi không gửi lại cùng một lúc
          const delay = RESTORE_BACKOFF_MS[Math.min(failures++, RESTORE_BACKOFF_MS.length - 1)]!;
          timer = window.setTimeout(() => void restore(), delay + Math.random() * 1000);
        }
      } finally {
        running = false;
      }
    };
    const onOnline = () => {
      if (failures > 0) {
        void restore();
      }
    };
    restoreRef.current = () => {
      if (!superseded()) {
        setStatus("loading"); // đang có lần thử chạy ngầm thì chỉ hiện trạng thái tải, chờ kết quả của lần đó
        void restore();
      }
    };
    window.addEventListener("online", onOnline);
    void restore();

    const channel = typeof BroadcastChannel === "undefined" ? null : new BroadcastChannel(channelName);
    if (channel) {
      channel.onmessage = (event: MessageEvent<string>) => {
        if (event.data === "logout") {
          clearSession("LOGOUT");
        }
      };
    }

    return () => {
      cancelled = true;
      window.clearTimeout(timer);
      window.removeEventListener("online", onOnline);
      channel?.close();
    };
  }, [showSession, clearSession]);

  const login = useCallback(
    async (userName: string, password: string, rememberMe: boolean) => {
      const session = await authApi.login(userName, password, rememberMe);
      applySession(session);
      return session.user;
    },
    [applySession],
  );

  const logout = useCallback(async () => {
    try {
      await authApi.logout();
    } finally {
      clearSession("LOGOUT");
      if (typeof BroadcastChannel !== "undefined") {
        const channel = new BroadcastChannel(channelName);
        channel.postMessage("logout");
        channel.close();
      }
    }
  }, [clearSession]);

  const retrySession = useCallback(() => restoreRef.current(), []);

  const value = useMemo<AuthContextValue>(
    () => ({
      status,
      user,
      sessionEnd,
      login,
      logout,
      applySession,
      retrySession,
      hasPermission: (permission) => user?.permissions.includes(permission) ?? false,
      hasRole: (role) => user?.roles.includes(role) ?? false,
    }),
    [status, user, sessionEnd, login, logout, applySession, retrySession],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}


/** Xóa backup bài làm trong sessionStorage khi đăng xuất (máy dùng chung — D-18). */
function clearExamBackups() {
  try {
    for (let i = sessionStorage.length - 1; i >= 0; i--) {
      const key = sessionStorage.key(i);
      if (key?.startsWith("exam_attempt_")) {
        sessionStorage.removeItem(key);
      }
    }
  } catch {
    // sessionStorage có thể bị chặn; không ảnh hưởng đăng xuất.
  }
}
