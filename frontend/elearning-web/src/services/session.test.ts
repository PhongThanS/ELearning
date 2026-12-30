import { fail, fakeServer, ok, type FakeReply } from "../test/fakeServer";
import type { AuthResponse } from "../types/api";
import { authApi, studentApi } from "./api";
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

describe("kết quả refresh của phiên cũ về muộn", () => {
  const expired = vi.fn();
  const refreshed = vi.fn();
  let answerRefresh: ((reply: FakeReply) => void)[];
  let answerData: ((reply: FakeReply) => void)[];
  let server: ReturnType<typeof fakeServer>;

  beforeEach(() => {
    expired.mockReset();
    refreshed.mockReset();
    answerRefresh = [];
    answerData = [];
    setSessionHandlers({ expired, refreshed });
    tokenStore.set("phien-a");
    server = fakeServer((config) => {
      if (config.url === "/auth/refresh") return new Promise<FakeReply>((resolve) => answerRefresh.push(resolve));
      if (config.url === "/student/exams") return new Promise<FakeReply>((resolve) => answerData.push(resolve));
      return ok(null);
    });
  });
  afterEach(() => {
    server.restore();
    setSessionHandlers({ expired: () => undefined, refreshed: () => undefined });
    tokenStore.set(null);
  });

  const tick = () => new Promise((resolve) => setTimeout(resolve, 0));

  it.each([
    { name: "đăng nhập tài khoản khác", token: "phien-b" },
    { name: "đăng xuất", token: null },
  ])("$name trong lúc chờ: refresh thành công của phiên cũ bị bỏ", async ({ token }) => {
    const pending = refreshSession().catch((e: unknown) => e);
    await tick();
    tokenStore.set(token);
    answerRefresh[0]!(ok(session("a-moi")));

    expect(await pending).toBeInstanceOf(ApiError);
    expect(tokenStore.get()).toBe(token);
    expect(refreshed).not.toHaveBeenCalled();
    expect(expired).not.toHaveBeenCalled();
  });

  it("phiên mới không dùng chung lượt refresh của phiên cũ", async () => {
    const old = refreshSession().catch((e: unknown) => e);
    await tick();
    tokenStore.set("phien-b");
    const current = refreshSession();
    await tick();
    expect(answerRefresh).toHaveLength(2);

    answerRefresh[0]!(ok(session("a-moi")));
    await old;
    // Lượt cũ kết thúc không được làm mất promise dùng chung của lượt mới
    expect(refreshSession()).toBe(current);
    answerRefresh[1]!(ok(session("b-moi")));
    await current;
    expect(tokenStore.get()).toBe("b-moi");
  });

  it("401 của request phiên cũ về sau khi đã đổi tài khoản: không refresh, không gửi lại bằng token mới", async () => {
    const result = http.get<string>("/student/exams").catch((e: unknown) => e);
    await tick();
    tokenStore.set("phien-b");
    answerData[0]!(fail(401, "TOKEN_INVALID"));
    await tick();

    expect(server.urls()).toEqual(["/student/exams"]);
    expect(((await result) as ApiError).status).toBe(401);
    expect(expired).not.toHaveBeenCalled();
  });

  it.each([
    { name: "đăng nhập", path: "/auth/login", run: () => authApi.login("b", "x", false) },
    { name: "đăng xuất", path: "/auth/logout", run: () => authApi.logout() },
    { name: "đổi mật khẩu", path: "/auth/change-password", run: () => authApi.changePassword("x", "y") },
  ])("$name chờ refresh đang chạy xong rồi mới gửi, để cookie cũ không ghi đè cookie mới", async ({ path, run }) => {
    const pending = refreshSession();
    const action = run();
    await tick();
    expect(server.urls()).toEqual(["/auth/refresh"]);

    answerRefresh[0]!(ok(session("a-moi")));
    await Promise.all([pending, action]);
    expect(server.urls()).toEqual(["/auth/refresh", path]);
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
