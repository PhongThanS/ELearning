import { createContext, useContext } from "react";
import type { AuthResponse, AuthUser } from "../../types/api";

/** unavailable: mở trang nhưng chưa gọi được máy chủ nên chưa biết còn phiên hay không; AuthProvider tự thử lại (CS-105). */
export type AuthStatus = "loading" | "unavailable" | "authenticated" | "anonymous";

/**
 * LOGOUT: người dùng chủ động đăng xuất (kể cả từ tab khác) → đăng nhập lại về trang chủ.
 * EXPIRED: phiên hết hạn → đăng nhập lại đúng người đó thì quay về trang đang xem.
 */
export type SessionEnd = { reason: "LOGOUT" } | { reason: "EXPIRED"; userId: string | null };

/** State gửi kèm khi chuyển tới /login. userId: chỉ quay lại `from` nếu cùng người dùng. */
export interface LoginRedirectState {
  from?: string;
  userId?: string | null;
  notice?: string;
}

/**
 * Khu vực của đường dẫn có mở được với tài khoản này không: /admin cần quyền quản trị hoặc vai trò giáo viên / trợ giảng,
 * /student cần vai trò học viên (khớp HomeRedirect). Chỉ để chọn trang sau đăng nhập; backend vẫn kiểm tra quyền.
 */
export function canOpenArea(path: string, user: Pick<AuthUser, "roles" | "permissions">): boolean {
  if (path === "/admin" || path.startsWith("/admin/")) {
    return user.permissions.length > 0 || user.roles.includes("TEACHER") || user.roles.includes("TEACHING_ASSISTANT");
  }
  if (path === "/student" || path.startsWith("/student/")) {
    return user.roles.includes("STUDENT");
  }
  return true;
}

/**
 * Trang cần quay lại sau khi đăng nhập. Về "/" (trang chủ đúng vai trò) nếu trang đó thuộc về người dùng khác,
 * hoặc thuộc khu vực tài khoản này không vào được (vd. học viên đăng nhập trên tab đang mở trang quản trị).
 */
export function resolveLoginRedirect(state: LoginRedirectState | null, user: Pick<AuthUser, "id" | "roles" | "permissions">): string {
  if (!state?.from) {
    return "/";
  }
  if (state.userId && state.userId !== user.id) {
    return "/";
  }
  return canOpenArea(state.from.split("?")[0]!, user) ? state.from : "/";
}

export interface AuthContextValue {
  status: AuthStatus;
  user: AuthUser | null;
  /** Phiên trước kết thúc thế nào (null: chưa từng đăng nhập trong lần tải trang này). */
  sessionEnd: SessionEnd | null;
  login: (userName: string, password: string, rememberMe: boolean) => Promise<AuthUser>;
  logout: () => Promise<void>;
  applySession: (session: AuthResponse) => void;
  /** Thử lấy lại phiên ngay (khi status là unavailable). */
  retrySession: () => void;
  hasPermission: (permission: string) => boolean;
  hasRole: (role: string) => boolean;
}

export const AuthContext = createContext<AuthContextValue | null>(null);

export function useAuth(): AuthContextValue {
  const context = useContext(AuthContext);
  if (!context) {
    throw new Error("useAuth phải nằm trong AuthProvider");
  }
  return context;
}
