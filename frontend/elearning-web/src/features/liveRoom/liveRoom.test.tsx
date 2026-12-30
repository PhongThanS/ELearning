import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { ToastProvider } from "../../components/common/Feedback";
import { liveRoomsApi } from "../../services/api";
import type { LiveRoom } from "../../types/api";
import { AuthContext, type AuthContextValue } from "../auth/useAuth";
import { LiveRoomPage } from "./LiveRoomPage";
import { MyLiveRooms } from "./MyLiveRooms";

const base: LiveRoom = {
  classroomId: "c1", classroomName: "Toán 10A1", hasRoom: true, meetingNumber: "84512345678", joinUrl: "https://zoom.us/j/84512345678?pwd=x",
  canManage: false, embedded: true, passcode: null,
};
const ticket = { signature: "chu.ky.bi-mat", meetingNumber: "84512345678", passcode: "123456", userName: "Nguyễn Văn An" };

function show(room: Partial<LiveRoom> = {}, path = "/student/live/c1", isAdmin = false) {
  vi.spyOn(liveRoomsApi, "get").mockResolvedValue({ ...base, ...room });
  const join = vi.spyOn(liveRoomsApi, "join").mockResolvedValue(ticket);
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <AuthContext.Provider value={{ hasPermission: () => isAdmin } as unknown as AuthContextValue}>
      <ToastProvider>
        <MemoryRouter initialEntries={[path]}>
          <Routes>
            <Route path="/student/live/:classId" element={<LiveRoomPage />} />
            <Route path="/admin/live/:classId" element={<LiveRoomPage />} />
          </Routes>
        </MemoryRouter>
      </ToastProvider>
      </AuthContext.Provider>
    </QueryClientProvider>,
  );
  return { join };
}

const frame = () => screen.getByTitle<HTMLIFrameElement>("Phòng học Zoom");
const fromFrame = (data: object, over: Partial<MessageEventInit> = {}) =>
  act(() => void window.dispatchEvent(new MessageEvent("message", { data, origin: window.location.origin, source: frame().contentWindow, ...over })));

describe("Phòng học Zoom (D-109)", () => {
  afterEach(() => vi.restoreAllMocks());

  it("học viên bấm Vào lớp: khung mở, chữ ký gửi qua tin nhắn cùng origin chứ không nằm trên địa chỉ", async () => {
    const { join } = show();
    expect(screen.queryByTitle("Phòng học Zoom")).toBeNull();
    await userEvent.click(await screen.findByRole("button", { name: "Vào lớp" }));
    await waitFor(() => expect(join).toHaveBeenCalledWith("c1"));

    expect(await screen.findByTitle("Phòng học Zoom")).toHaveAttribute("src", "/zoom/room.html");
    expect(frame().getAttribute("allow")).toMatch(/camera; microphone/);
    const post = vi.spyOn(frame().contentWindow!, "postMessage");
    fromFrame({ type: "zoom-ready" }, { origin: "https://evil.example" });
    fromFrame({ type: "zoom-ready" }, { source: window });
    expect(post).not.toHaveBeenCalled();
    fromFrame({ type: "zoom-ready" });
    expect(post).toHaveBeenCalledWith({ type: "zoom-join", room: ticket }, window.location.origin);
  });

  it("rời phòng thì về màn chờ và vào lại được với chữ ký mới; lỗi của Zoom hiện tiếng Việt", async () => {
    const { join } = show();
    await userEvent.click(await screen.findByRole("button", { name: "Vào lớp" }));
    await screen.findByTitle("Phòng học Zoom");
    fromFrame({ type: "zoom-left" });
    expect(await screen.findByText("Bạn đã rời phòng học.")).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Vào lớp" }));
    await screen.findByTitle("Phòng học Zoom");
    expect(join).toHaveBeenCalledTimes(2);
    fromFrame({ type: "zoom-error", code: 4011 });
    expect(await screen.findByText(/thuộc tài khoản Zoom khác/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Mở bằng ứng dụng Zoom" })).toHaveAttribute("href", base.joinUrl);
  });

  it("phòng họp nhanh đã kết thúc (mã 3707): báo dán lại link, không đổ lỗi cho kết nối hệ thống", async () => {
    show();
    await userEvent.click(await screen.findByRole("button", { name: "Vào lớp" }));
    await screen.findByTitle("Phòng học Zoom");
    fromFrame({ type: "zoom-error", code: 3707 });
    expect(await screen.findByText(/Zoom không tìm thấy phòng này/)).toBeInTheDocument();
  });

  it("học viên không thấy phần cài đặt và nút mở phòng của giáo viên", async () => {
    show();
    await screen.findByRole("button", { name: "Vào lớp" });
    expect(screen.queryByRole("button", { name: "Cài đặt phòng" })).toBeNull();
    expect(screen.queryByRole("link", { name: "Mở phòng (chủ phòng)" })).toBeNull();
  });

  it("chưa kết nối ứng dụng Zoom: chỉ mở được bằng ứng dụng", async () => {
    show({ embedded: false });
    expect(await screen.findByRole("link", { name: "Mở bằng ứng dụng Zoom" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Vào lớp" })).toBeNull();
  });

  it("chưa kết nối: chỉ quản trị viên thấy đường dẫn tới Cài đặt Zoom", async () => {
    show({ embedded: false, canManage: true }, "/admin/live/c1", true);
    expect(await screen.findByRole("link", { name: "Mở Cài đặt Zoom để kết nối" })).toHaveAttribute("href", "/admin/zoom-settings");
  });

  it("giáo viên thêm phòng cho lớp chưa có", async () => {
    show({ hasRoom: false, meetingNumber: null, joinUrl: null, canManage: true }, "/admin/live/c1");
    const set = vi.spyOn(liveRoomsApi, "set").mockResolvedValue({ ...base, canManage: true, passcode: "123456" });
    await userEvent.click(await screen.findByRole("button", { name: "Thêm phòng Zoom" }));
    await userEvent.type(screen.getByLabelText("Link mời của Zoom"), " https://zoom.us/j/84512345678 ");
    await userEvent.type(screen.getByLabelText("Mật mã phòng (Passcode)"), "123456");
    await userEvent.click(screen.getByRole("button", { name: "Lưu" }));
    expect(set).toHaveBeenCalledWith("c1", { link: "https://zoom.us/j/84512345678", passcode: "123456" });
    expect(await screen.findByRole("link", { name: "Mở phòng (chủ phòng)" })).toHaveAttribute("href", "https://zoom.us/s/84512345678");
  });

  it("dán link mời đầy đủ thì không hỏi mật mã, và không gửi mật mã cũ hay do trình duyệt tự điền", async () => {
    show({ canManage: true, joinUrl: "https://zoom.us/j/84512345678", passcode: "999999999" }, "/admin/live/c1");
    const set = vi.spyOn(liveRoomsApi, "set").mockResolvedValue({ ...base, canManage: true });
    await userEvent.click(await screen.findByRole("button", { name: "Cài đặt phòng" }));
    expect(screen.getByLabelText("Mật mã phòng (Passcode)")).toHaveValue("999999999");
    const link = screen.getByLabelText("Link mời của Zoom");
    await userEvent.clear(link);
    await userEvent.type(link, "https://us05web.zoom.us/j/84599999999?pwd=abc.1");
    expect(screen.queryByLabelText("Mật mã phòng (Passcode)")).toBeNull();
    expect(screen.getByText("Link đã kèm mật mã, không cần nhập thêm.")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Lưu" }));
    expect(set).toHaveBeenCalledWith("c1", { link: "https://us05web.zoom.us/j/84599999999?pwd=abc.1", passcode: "" });
  });

  describe("nút vào lớp ở trang Thông tin", () => {
    const showLinks = (classId: string, className: string, rooms: [string, string][]) => {
      vi.spyOn(liveRoomsApi, "mine").mockResolvedValue(rooms.map(([id, name]) => ({ classroomId: id, classroomName: name })));
      return render(<QueryClientProvider client={new QueryClient()}><MemoryRouter><MyLiveRooms classId={classId} className={className} /></MemoryRouter></QueryClientProvider>);
    };

    it("chỉ hiện phòng của lớp đang chọn", async () => {
      showLinks("c1", "10A1", [["c1", "10A1"], ["c2", "11A2"]]);
      expect(await screen.findByRole("link", { name: "Vào lớp 10A1" })).toHaveClass("btn-primary");
      expect(screen.getAllByRole("link")).toHaveLength(1);
    });

    it("lớp đang chọn chưa có phòng: nói rõ, không hiện nút của lớp khác", async () => {
      showLinks("c9", "10A1 Chuyên Toán", [["c2", "têt"]]);
      expect(await screen.findByText("Lớp 10A1 Chuyên Toán chưa có phòng Zoom.")).toBeInTheDocument();
      expect(screen.queryByRole("link")).toBeNull();
    });

    it("không lớp nào có phòng thì không hiện gì", async () => {
      const { container } = showLinks("c1", "10A1", []);
      await waitFor(() => expect(liveRoomsApi.mine).toHaveBeenCalled());
      expect(container).toBeEmptyDOMElement();
    });
  });
});
