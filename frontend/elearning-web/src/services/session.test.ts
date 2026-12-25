import { fail, fakeServer, ok, type FakeReply } from "../test/fakeServer";
import type { AuthResponse } from "../types/api";
import { studentApi } from "./api";
import { ApiError, http, refreshSession, setSessionHandlers, tokenStore } from "./apiClient";

const session = (token: string) => ({ accessToken: token, user: { id: "u1" } }) as unknown as AuthResponse;

describe("làm mới phiên khi access token hết hạn (CS-105)", () => {
  const expired = vi.fn();
  let refreshReply: () => FakeReply;
  let server: ReturnType<typeof fakeServer>;

  beforeEach(() => {
    vi.useFakeTimers();
    expired.mockReset();
    setSessionHandlers({ expired, refreshed: () => undefined });
    tokenStore.set("cu");
    server = fakeServer((config) => {
      if (config.url === "/auth/refresh") return refreshReply();
      return config.headers.get("Authorization") === "Bearer moi" ? ok("du-lieu") : fail(401, "TOKEN_INVALID");
    });
  });
  afterEach(() => {
    server.restore();
    setSessionHandlers({ expired: () => undefined, refreshed: () => undefined });
    tokenStore.set(null);
    vi.useRealTimers();
  });

  const call = async () => {
    const result = http.get<string>("/student/exams").catch((e: unknown) => e);
    await vi.advanceTimersByTimeAsync(60_000);
    return result;
  };
  const refreshCount = () => server.urls().filter((u) => u === "/auth/refresh").length;

  it.each<{ name: string; reply: FakeReply; status: number }>([
    { name: "mất mạng", reply: "network", status: 0 },
    { name: "server không trả lời", reply: "hang", status: 0 },
    { name: "502 từ Nginx", reply: { status: 502, data: "<html>" }, status: 502 },
    { name: "429", reply: fail(429, "RATE_LIMITED"), status: 429 },
    { name: "200 nhưng không phải response của API", reply: { status: 200, data: "<html>" }, status: 0 },
  ])("$name: vẫn đăng nhập, request báo lỗi tạm thời, gọi lại sau đó thì được", async ({ reply, status }) => {
    refreshReply = () => reply;
    const error = await call();
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).status).toBe(status);
    expect(expired).not.toHaveBeenCalled();
    expect(tokenStore.get()).toBe("cu");

    refreshReply = () => ok(session("moi"));
    expect(await call()).toBe("du-lieu");
  });

  it.each([401, 403])("server trả %s cho lệnh refresh: hết phiên, không thử lại", async (status) => {
    refreshReply = () => fail(status, "TOKEN_INVALID");
    expect(((await call()) as ApiError).status).toBe(401);
    expect(expired).toHaveBeenCalledTimes(1);
    expect(tokenStore.get()).toBeNull();
    expect(refreshCount()).toBe(1);
  });

  it("lỗi thoáng qua được thử lại, người dùng không thấy lỗi", async () => {
    refreshReply = () => (refreshCount() < 3 ? { status: 502 } : ok(session("moi")));
    expect(await call()).toBe("du-lieu");
    expect(refreshCount()).toBe(3);
  });

  it("server treo: không bắt đầu lần thử mới sau 15 giây (token cũ chỉ dùng lại được trong 30 giây)", async () => {
    refreshReply = () => "hang";
    await call();
    expect(refreshCount()).toBe(2);
  });

  it("429: không thử lại ngay", async () => {
    refreshReply = () => fail(429, "RATE_LIMITED");
    await call();
    expect(refreshCount()).toBe(1);
  });

  it("đăng nhập lại trong lúc đang thử: kết quả của phiên cũ không xóa phiên mới", async () => {
    refreshReply = () => (refreshCount() === 1 ? "network" : fail(401, "TOKEN_INVALID"));
    const pending = refreshSession().catch((e: unknown) => e);
    await vi.advanceTimersByTimeAsync(500);
    tokenStore.set("phien-moi");
    await vi.advanceTimersByTimeAsync(60_000);
    expect(await pending).toBeInstanceOf(ApiError);
    expect(tokenStore.get()).toBe("phien-moi");
    expect(refreshCount()).toBe(1);
  });
});

describe("thời gian chờ tối đa (CS-107)", () => {
  it("có ở lưu đáp án, thời gian từng câu, nộp bài và refresh; tải ảnh giữ 120 giây; request khác không đặt", async () => {
    const server = fakeServer(() => ok({ accessToken: "a" }));
    try {
      await studentApi.saveAnswers("a1", []);
      await studentApi.questionTimes("a1", []);
      await studentApi.submit("a1");
      await refreshSession();
      await studentApi.uploadAnswerImage("a1", "q1", new File(["x"], "a.jpg"));
      await studentApi.exam("e1");
      expect(server.calls.map((c) => c.timeout ?? 0)).toEqual([15_000, 15_000, 15_000, 10_000, 120_000, 0]);
    } finally {
      server.restore();
      tokenStore.set(null);
    }
  });
});
