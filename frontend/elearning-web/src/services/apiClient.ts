import axios, { AxiosError, type AxiosRequestConfig, type InternalAxiosRequestConfig } from "axios";
import type { ApiEnvelope, ApiErrorItem, AuthResponse } from "../types/api";
import { errorMessage } from "../i18n";
import { payrollLock } from "./payrollLock";

/**
 * Một instance Axios duy nhất (docs/03-kien-truc.md mục 7):
 * - access token chỉ giữ trong bộ nhớ (D-15), không lưu localStorage;
 * - gặp 401 thì refresh MỘT lần, các request song song dùng chung promise, rồi gửi lại;
 * - chỉ khi server trả 401 / 403 cho lệnh refresh mới báo AuthProvider hết phiên; mất mạng, 5xx, 429 thì giữ phiên (CS-105);
 * - kết quả của phiên cũ (refresh, 401) về sau khi đã đăng nhập / đăng xuất không được đụng tới phiên hiện tại.
 */

/** Lưu đáp án và nộp bài chờ tối đa 15 giây: request treo không được chặn lần lưu sau và việc nộp (CS-107). */
export const EXAM_WRITE_TIMEOUT_MS = 15_000;
const REFRESH_TIMEOUT_MS = 10_000;

/**
 * Lỗi tạm thời khi refresh thì thử lại ngay vài lần. Lần refresh bị mất phản hồi có thể đã xoay vòng token ở server, nên
 * phải gửi lại trong 30 giây (Auth:RefreshReuseGraceSeconds, D-24); vì vậy quá 15 giây thì không bắt đầu lần thử mới.
 */
const REFRESH_RETRY_DELAYS_MS = [1000, 2000];
const REFRESH_RETRY_WINDOW_MS = 15_000;

let accessToken: string | null = null;
let onSessionExpired: (() => void) | null = null;
let onSessionRefreshed: ((session: AuthResponse) => void) | null = null;
let refreshPromise: Promise<AuthResponse | null> | null = null;
/** Xong khi mọi lượt refresh đã gửi (kể cả của phiên cũ) đã kết thúc. */
let refreshSettled: Promise<unknown> = Promise.resolve();
/** Tăng mỗi khi đăng nhập / đăng xuất / hết phiên; làm mới token của cùng phiên thì giữ nguyên. */
let sessionId = 0;

export const tokenStore = {
  get: () => accessToken,
  /** Bắt đầu phiên khác (đăng nhập, đổi mật khẩu), hoặc null khi hết phiên. Refresh không đi qua đây. */
  set: (token: string | null) => {
    accessToken = token;
    sessionId++;
    refreshPromise = null;
  },
};

export function setSessionHandlers(handlers: {
  expired: () => void;
  refreshed: (session: AuthResponse) => void;
}) {
  onSessionExpired = handlers.expired;
  onSessionRefreshed = handlers.refreshed;
}

/** Lỗi API đã chuẩn hóa: frontend quyết định theo `code`, không theo message (docs/05-api.md mục 2). */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly errors: ApiErrorItem[];
  readonly traceId: string | null;

  constructor(status: number, code: string, message: string, errors: ApiErrorItem[], traceId: string | null) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.code = code;
    this.errors = errors;
    this.traceId = traceId;
  }

  /** Lỗi theo trường, dùng để gắn vào form. */
  fieldErrors(): Record<string, string> {
    const result: Record<string, string> = {};
    for (const e of this.errors) {
      if (e.field && !result[e.field]) {
        result[e.field] = e.code ? errorMessage(e.code, e.message) : e.message;
      }
    }
    return result;
  }

  get isNetworkError() {
    return this.status === 0;
  }
}

export const apiClient = axios.create({
  baseURL: "/api",
  withCredentials: true,
  headers: { "X-Requested-With": "XMLHttpRequest" },
});

type SessionConfig = InternalAxiosRequestConfig & { _retried?: boolean; _sessionId?: number };

apiClient.interceptors.request.use((config: SessionConfig) => {
  config._sessionId ??= sessionId;
  if (accessToken) {
    config.headers.set("Authorization", `Bearer ${accessToken}`);
  }
  const unlock = payrollLock.token();
  if (unlock && (config.url?.startsWith("/payroll") || config.url?.startsWith("/accounting"))) {
    config.headers.set("X-Payroll-Unlock", unlock);
  }
  return config;
});

apiClient.interceptors.response.use(
  (response) => response,
  async (error: AxiosError<ApiEnvelope<unknown>>) => {
    const config = error.config as SessionConfig | undefined;
    const isAuthCall = config?.url?.startsWith("/auth/") ?? false;
    // Request của phiên cũ: chỉ báo lỗi cho nơi gọi, không refresh và không gửi lại bằng token của phiên mới
    const isCurrentSession = config?._sessionId === sessionId;
    if (error.response?.status === 401 && config && isCurrentSession && !config._retried && !isAuthCall) {
      config._retried = true;
      // Lỗi tạm thời khi refresh: ném ra cho nơi gọi thử lại như lỗi mạng, không đăng xuất
      const session = await refreshSession();
      if (session) {
        config.headers.set("Authorization", `Bearer ${session.accessToken}`);
        return apiClient.request(config);
      }
      onSessionExpired?.();
    }
    const apiError = toApiError(error);
    if (apiError.code === "PAYROLL_LOCKED") {
      payrollLock.set(null); // hết phiên mở khóa: quay về màn nhập mật khẩu cấp 2
    }
    return Promise.reject(apiError);
  },
);

/**
 * Refresh dùng chung một promise cho mọi request đang chờ.
 * Trả về null khi server xác nhận hết phiên (401 / 403); ném ApiError khi chưa biết phiên còn hay không (mất mạng, 5xx, 429).
 * Phiên đổi trong lúc chờ thì ném SESSION_CHANGED.
 */
export function refreshSession(): Promise<AuthResponse | null> {
  if (!refreshPromise) {
    const current: Promise<AuthResponse | null> = refreshWithRetry().finally(() => {
      if (refreshPromise === current) {
        refreshPromise = null;
      }
    });
    refreshPromise = current;
    refreshSettled = Promise.allSettled([refreshSettled, current]);
  }
  return refreshPromise;
}

/**
 * Gọi trước khi đăng nhập / đăng xuất / đổi mật khẩu: cookie refresh do trình duyệt ghi khi phản hồi về, nên lượt refresh
 * về muộn có thể ghi đè cookie của thao tác sau.
 */
export async function settleRefresh(): Promise<void> {
  await refreshSettled;
}

function assertSameSession(startedSessionId: number) {
  if (startedSessionId !== sessionId) {
    throw new ApiError(0, "SESSION_CHANGED", "Phiên đăng nhập đã thay đổi. Thử lại.", [], null);
  }
}

async function refreshWithRetry(): Promise<AuthResponse | null> {
  const startedSessionId = sessionId;
  const startedAt = Date.now();
  for (let attempt = 0; ; attempt++) {
    try {
      const response = await apiClient.post<ApiEnvelope<AuthResponse>>("/auth/refresh", undefined, { timeout: REFRESH_TIMEOUT_MS });
      assertSameSession(startedSessionId);
      const session = response.data.data;
      if (!session?.accessToken) {
        // 200 nhưng không phải response của API (ví dụ trang đăng nhập wifi)
        throw new ApiError(0, "NETWORK_ERROR", "Không kết nối được máy chủ. Kiểm tra mạng và thử lại.", [], null);
      }
      accessToken = session.accessToken;
      onSessionRefreshed?.(session);
      return session;
    } catch (error) {
      const apiError = toApiError(error);
      assertSameSession(startedSessionId);
      if (apiError.status === 401 || apiError.status === 403) {
        tokenStore.set(null);
        return null;
      }
      const delay = REFRESH_RETRY_DELAYS_MS[attempt];
      // 429: giới hạn tính theo phút, thử lại ngay chỉ tốn thêm lượt
      if (delay === undefined || apiError.status === 429 || Date.now() - startedAt + delay > REFRESH_RETRY_WINDOW_MS) {
        throw apiError;
      }
      await new Promise((resolve) => setTimeout(resolve, delay));
      assertSameSession(startedSessionId);
    }
  }
}

/**
 * Lỗi kiểm tra dữ liệu có `message` chung "Dữ liệu không hợp lệ."; lý do cụ thể nằm ở lỗi đầu tiên.
 * INVALID_VALUE do ASP.NET sinh khi không đọc được request, có thể là tiếng Anh nên giữ câu chung.
 */
function describeEnvelope(body: ApiEnvelope<unknown>): string | null | undefined {
  const first = body.errors[0];
  return first && first.code !== "INVALID_VALUE" ? first.message || body.message : (body.message ?? first?.message);
}

export function toApiError(error: unknown): ApiError {
  if (error instanceof ApiError) {
    return error;
  }
  if (axios.isAxiosError(error)) {
    const body = error.response?.data as ApiEnvelope<unknown> | undefined;
    if (error.response && body && Array.isArray(body.errors)) {
      const first = body.errors[0];
      return new ApiError(
        error.response.status,
        first?.code ?? "UNKNOWN",
        describeEnvelope(body) ?? "Đã xảy ra lỗi.",
        body.errors,
        body.traceId,
      );
    }
    if (!error.response) {
      return new ApiError(0, "NETWORK_ERROR", "Không kết nối được máy chủ. Kiểm tra mạng và thử lại.", [], null);
    }
    if (error.response.status === 413) {
      // Nginx chặn trước khi tới API (client_max_body_size), body là trang HTML
      return new ApiError(413, "PAYLOAD_TOO_LARGE", "File quá lớn so với giới hạn của máy chủ.", [], null);
    }
    return new ApiError(error.response.status, "HTTP_" + error.response.status, error.message, [], null);
  }
  return new ApiError(0, "UNKNOWN", error instanceof Error ? error.message : "Đã xảy ra lỗi.", [], null);
}

/** Gọi API và trả về `data` của ApiResponse. */
export async function request<T>(config: AxiosRequestConfig): Promise<T> {
  const response = await apiClient.request<ApiEnvelope<T>>(config);
  return response.data.data as T;
}

type RequestOptions = Pick<AxiosRequestConfig, "timeout">;

export const http = {
  get: <T>(url: string, params?: object) => request<T>({ method: "GET", url, params }),
  post: <T>(url: string, data?: unknown, options?: RequestOptions) => request<T>({ ...options, method: "POST", url, data }),
  put: <T>(url: string, data?: unknown, options?: RequestOptions) => request<T>({ ...options, method: "PUT", url, data }),
  patch: <T>(url: string, data?: unknown) => request<T>({ method: "PATCH", url, data }),
  delete: <T>(url: string) => request<T>({ method: "DELETE", url }),
};
