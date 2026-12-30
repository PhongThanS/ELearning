import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import { zoomSettingApi } from "../../services/api";
import type { ZoomSetting } from "../../types/api";
import { ZoomSettingsPage } from "./ZoomSettingsPage";

const none: ZoomSetting = { connected: false, clientId: null, fromServer: false, secretUnreadable: false, updatedAt: null };
const saved: ZoomSetting = { ...none, connected: true, clientId: "ma-client-id", updatedAt: "2026-12-30T03:00:00Z" };

function show(setting: ZoomSetting) {
  vi.spyOn(zoomSettingApi, "get").mockResolvedValue(setting);
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider><ZoomSettingsPage /></ToastProvider>
    </QueryClientProvider>,
  );
}

describe("Cài đặt Zoom (D-110)", () => {
  afterEach(() => vi.restoreAllMocks());

  it("nhập hai mã: lưu rồi kiểm tra ngay với Zoom, ô bí mật được xóa trắng", async () => {
    show(none);
    const set = vi.spyOn(zoomSettingApi, "set").mockResolvedValue(saved);
    const check = vi.spyOn(zoomSettingApi, "check").mockResolvedValue({ result: "VALID" });
    expect(await screen.findByText("Chưa kết nối")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Lưu và kiểm tra" })).toBeDisabled();

    await userEvent.type(screen.getByLabelText("Client ID"), " ma-client-id ");
    await userEvent.type(screen.getByLabelText("Client Secret"), "ma-bi-mat");
    expect(screen.getByLabelText("Client Secret")).toHaveAttribute("type", "password");
    await userEvent.click(screen.getByRole("button", { name: "Lưu và kiểm tra" }));

    expect(set).toHaveBeenCalledWith({ clientId: "ma-client-id", clientSecret: "ma-bi-mat" });
    expect(check).toHaveBeenCalledTimes(1);
    expect(await screen.findByText("Đã lưu. Zoom xác nhận hai mã đúng.")).toBeInTheDocument();
    expect(screen.getByLabelText("Client Secret")).toHaveValue("");
    expect(screen.getByText("Đã nhập mã")).toBeInTheDocument();
  });

  it("đã lưu: giữ được mã cũ khi Client ID không đổi; đổi Client ID thì phải nhập lại bí mật", async () => {
    show(saved);
    const button = await screen.findByRole("button", { name: "Lưu và kiểm tra" });
    expect(button).toBeEnabled();
    await userEvent.type(screen.getByLabelText("Client ID"), "x");
    expect(button).toBeDisabled();
  });

  it("kiểm tra kết nối báo rõ mã sai; gỡ kết nối phải xác nhận", async () => {
    show(saved);
    vi.spyOn(zoomSettingApi, "check").mockResolvedValue({ result: "INVALID" });
    const remove = vi.spyOn(zoomSettingApi, "remove").mockResolvedValue(none);
    await userEvent.click(await screen.findByRole("button", { name: "Kiểm tra kết nối" }));
    expect(await screen.findByText(/Zoom báo hai mã không khớp/)).toBeInTheDocument();

    await userEvent.click(screen.getByRole("button", { name: "Gỡ kết nối" }));
    expect(remove).not.toHaveBeenCalled();
    const dialog = within(await screen.findByRole("dialog"));
    await userEvent.click(dialog.getAllByRole("button").at(-1)!);
    expect(await screen.findByText("Chưa kết nối")).toBeInTheDocument();
  });

  it("có hướng dẫn cho quản trị viên, giáo viên, học sinh và lỗi thường gặp", async () => {
    show(none);
    for (const title of [/^1\. Kết nối Zoom/, /^2\. Mở lớp/, /^3\. Vào học/, /^Lỗi thường gặp/]) {
      expect(await screen.findByRole("button", { name: title })).toBeInTheDocument();
    }
    expect(screen.getByText(/bật Meeting SDK\. Không cần tải file nào/)).toBeInTheDocument();
  });
});
