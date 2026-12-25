import { act, fireEvent, render, screen } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter, Route, Routes } from "react-router";
import { tokenStore } from "../../services/apiClient";
import { userSession } from "../../services/userSession";
import { fail, fakeServer, ok, type FakeReply } from "../../test/fakeServer";
import { AuthProvider } from "./AuthContext";
import { RequireAuth } from "./guards";

const session = ok({
  accessToken: "moi",
  user: { id: "u1", userName: "hs", fullName: "Học Sinh", roles: ["STUDENT"], permissions: [], mustChangePassword: false },
});

/** Tải lại trang làm bài đúng lúc máy chủ lỗi: trước đây bị đưa về trang đăng nhập. */
describe("mở trang khi chưa gọi được máy chủ (CS-105)", () => {
  let reply: FakeReply;
  let server: ReturnType<typeof fakeServer>;

  beforeEach(() => {
    vi.useFakeTimers();
    server = fakeServer(() => reply);
  });
  afterEach(() => {
    server.restore();
    tokenStore.set(null);
    userSession.setUser(null);
    vi.useRealTimers();
  });

  const wait = (ms: number) => act(() => vi.advanceTimersByTimeAsync(ms));
  const open = async () => {
    render(
      <QueryClientProvider client={new QueryClient()}>
        <AuthProvider>
          <MemoryRouter initialEntries={["/student/attempts/a1"]}>
            <Routes>
              <Route path="/login" element={<p>trang đăng nhập</p>} />
              <Route element={<RequireAuth />}>
                <Route path="/student/attempts/a1" element={<p>trang làm bài</p>} />
              </Route>
            </Routes>
          </MemoryRouter>
        </AuthProvider>
      </QueryClientProvider>,
    );
    await wait(3500); // đủ cho hai lần thử lại nhanh (1 + 2 giây)
  };

  it.each<{ name: string; first: FakeReply }>([
    { name: "mất mạng", first: "network" },
    { name: "502", first: { status: 502 } },
    { name: "429", first: fail(429, "RATE_LIMITED") },
  ])("$name: báo chưa kết nối, tự thử lại rồi vào đúng trang đang mở", async ({ first }) => {
    reply = first;
    await open();
    expect(screen.queryByText("trang đăng nhập")).toBeNull();
    expect(screen.getByRole("status")).toHaveTextContent("Chưa kết nối được máy chủ.");

    reply = session;
    await wait(8000); // lâu hơn hai nhịp chờ đầu (3 và 5 giây, cộng ngẫu nhiên)
    expect(screen.getByText("trang làm bài")).toBeInTheDocument();
  });

  it("bấm Thử lại hoặc có mạng trở lại thì gọi ngay, không đợi hết giờ chờ", async () => {
    reply = "network";
    await open();
    await wait(60_000); // giãn cách đã lên 15 giây
    const before = server.calls.length;
    await act(async () => void window.dispatchEvent(new Event("online")));
    expect(server.calls.length).toBeGreaterThan(before);
    await wait(3500);

    reply = session;
    fireEvent.click(screen.getByRole("button", { name: "Thử lại" }));
    await wait(0);
    expect(screen.getByText("trang làm bài")).toBeInTheDocument();
  });

  it("server trả 401: về trang đăng nhập và không gọi lại", async () => {
    reply = fail(401, "TOKEN_INVALID");
    await open();
    expect(screen.getByText("trang đăng nhập")).toBeInTheDocument();
    await wait(60_000);
    expect(server.calls).toHaveLength(1);
  });
});
