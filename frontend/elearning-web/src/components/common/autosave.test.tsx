import { act, renderHook } from "@testing-library/react";
import { useAutoSave } from "./autosave";

describe("useAutoSave", () => {
  beforeEach(() => vi.useFakeTimers());
  afterEach(() => vi.useRealTimers());

  it("gom nhiều thay đổi thành một lần lưu với giá trị mới nhất", async () => {
    const save = vi.fn().mockResolvedValue(undefined);
    const { result } = renderHook(() => useAutoSave<number>({ save, enabled: true }));
    act(() => {
      result.current.schedule(1);
      result.current.schedule(2);
      result.current.schedule(3);
    });
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1000);
    });
    expect(save).toHaveBeenCalledTimes(1);
    expect(save).toHaveBeenLastCalledWith(3);
    expect(result.current.status.kind).toBe("saved");
  });

  it("đang lưu mà có thay đổi mới thì lưu tiếp sau khi xong", async () => {
    let release: () => void = () => undefined;
    const save = vi.fn().mockImplementationOnce(() => new Promise<void>((r) => (release = r))).mockResolvedValue(undefined);
    const { result } = renderHook(() => useAutoSave<string>({ save, enabled: true }));
    act(() => result.current.schedule("a"));
    act(() => {
      void result.current.flush(); // lần lưu "a" đang chạy, chưa xong
    });
    act(() => result.current.schedule("b"));
    await act(async () => {
      void result.current.flush();
      release();
      await vi.advanceTimersByTimeAsync(10);
    });
    expect(save.mock.calls.map((c) => c[0])).toEqual(["a", "b"]);
  });

  it("không gửi khi dữ liệu chưa hợp lệ hoặc không có quyền sửa", async () => {
    const save = vi.fn().mockResolvedValue(undefined);
    const { result } = renderHook(() => useAutoSave<string>({ save, enabled: true, validate: (v) => (v ? null : "Thiếu tên") }));
    act(() => result.current.schedule(""));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1000);
    });
    expect(save).not.toHaveBeenCalled();
    expect(result.current.status).toEqual({ kind: "error", message: "Thiếu tên" });

    const readOnly = renderHook(() => useAutoSave<string>({ save, enabled: false }));
    act(() => readOnly.result.current.schedule("x"));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1000);
    });
    expect(save).not.toHaveBeenCalled();
  });
});
