import { AxiosError, type AxiosResponse, type InternalAxiosRequestConfig } from "axios";
import { apiClient } from "../services/apiClient";

/** Trả lời của server giả: HTTP status + body, "network" = mất mạng, "hang" = không bao giờ trả lời (chỉ dừng khi hết `timeout`). */
export type FakeReply = { status: number; data?: unknown } | "network" | "hang";

export const ok = (data: unknown): FakeReply => ({ status: 200, data: { success: true, data, message: null, errors: [], traceId: "t" } });
export const fail = (status: number, code: string): FakeReply => ({
  status,
  data: { success: false, data: null, message: code, errors: [{ field: null, code, message: code }], traceId: "t" },
});

/** Thay tầng mạng của apiClient để interceptor và thời gian chờ chạy thật. Trả về các request đã gửi và hàm khôi phục. */
export function fakeServer(handle: (config: InternalAxiosRequestConfig) => FakeReply | Promise<FakeReply>) {
  const original = apiClient.defaults.adapter;
  const calls: InternalAxiosRequestConfig[] = [];
  apiClient.defaults.adapter = async (config) => {
    calls.push(config);
    const reply = await handle(config);
    return new Promise<AxiosResponse>((resolve, reject) => {
      if (reply === "hang") {
        if (config.timeout) {
          setTimeout(() => reject(new AxiosError("timeout", AxiosError.ECONNABORTED, config)), config.timeout);
        }
        return;
      }
      if (reply === "network") {
        reject(new AxiosError("Network Error", AxiosError.ERR_NETWORK, config));
        return;
      }
      const response = { ...reply, statusText: "", headers: {}, config } as AxiosResponse;
      if (reply.status < 400) {
        resolve(response);
      } else {
        reject(new AxiosError(`HTTP ${reply.status}`, AxiosError.ERR_BAD_RESPONSE, config, undefined, response));
      }
    });
  };
  return {
    calls,
    urls: () => calls.map((c) => c.url),
    restore: () => {
      apiClient.defaults.adapter = original;
    },
  };
}
