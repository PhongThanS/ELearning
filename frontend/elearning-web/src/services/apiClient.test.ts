import { AxiosError, type AxiosResponse } from "axios";
import { describeError } from "../utils/errors";
import { toApiError } from "./apiClient";

const failure = (message: string | null, errors: { field: string | null; code: string; message: string }[]) =>
  new AxiosError("Request failed", "ERR_BAD_REQUEST", undefined, undefined, {
    status: 400,
    data: { success: false, data: null, message, errors, traceId: "t1" },
  } as AxiosResponse);

describe("toApiError", () => {
  it("lỗi kiểm tra dữ liệu nói rõ lý do của lỗi đầu tiên, không chỉ câu chung (BUG-B04)", () => {
    const error = failure("Dữ liệu không hợp lệ.", [{ field: "closeAt", code: "VALIDATION_FAILED", message: "Giờ đóng riêng phải sau giờ mở đề." }]);
    expect(describeError(error)).toBe("Giờ đóng riêng phải sau giờ mở đề.");
    expect(toApiError(error).errors).toHaveLength(1);
  });

  it("lỗi đọc request của ASP.NET giữ câu chung vì nội dung có thể là tiếng Anh", () => {
    const error = failure("Dữ liệu không hợp lệ.", [{ field: "closeAt", code: "INVALID_VALUE", message: "The JSON value could not be converted." }]);
    expect(describeError(error)).toBe("Dữ liệu không hợp lệ.");
  });

  it("lỗi nghiệp vụ và response không có danh sách lỗi như cũ", () => {
    expect(describeError(failure("Đề đã đóng.", [{ field: null, code: "X", message: "Đề đã đóng." }]))).toBe("Đề đã đóng.");
    expect(describeError(failure("Có lỗi.", []))).toBe("Có lỗi.");
  });
});
