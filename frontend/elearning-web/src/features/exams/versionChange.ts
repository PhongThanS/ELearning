import { ApiError } from "../../services/apiClient";
import type { VersionDetail } from "../../types/api";

/** Mutation dùng chung của trang soạn đề: chạy một lời gọi API trả về VersionDetail rồi cập nhật cache. */
export interface VersionChange {
  mutate: (run: () => Promise<VersionDetail>, options?: { onSuccess?: () => void; onError?: (error: unknown) => void }) => void;
  isPending: boolean;
}

/** Người khác vừa lưu cùng phiên bản (409): số đang hiện đã cũ, phải tải lại. */
export const isVersionConflict = (error: unknown) => error instanceof ApiError && error.code === "CONCURRENCY_CONFLICT";
