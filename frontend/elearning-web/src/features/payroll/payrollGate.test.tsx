import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { ToastProvider } from "../../components/common/Feedback";
import { payrollLockApi } from "../../services/api";
import { payrollLock } from "../../services/payrollLock";
import "../../i18n";
import { PayrollGate } from "./PayrollGate";

describe("PayrollGate", () => {
  afterEach(() => {
    payrollLock.set(null);
    vi.restoreAllMocks();
  });

  it("chỉ hiện trang lương sau khi nhập mật khẩu cấp 2", async () => {
    vi.spyOn(payrollLockApi, "status").mockResolvedValue({ hasPassword: true });
    const unlock = vi.spyOn(payrollLockApi, "unlock").mockResolvedValue({ token: "t", expiresAt: "2026-12-14T00:00:00Z" });
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ToastProvider>
          <PayrollGate>
            <p>Bảng lương</p>
          </PayrollGate>
        </ToastProvider>
      </QueryClientProvider>,
    );

    await userEvent.type(await screen.findByLabelText("Mật khẩu cấp 2"), "Luong-cap-2!");
    expect(screen.queryByText("Bảng lương")).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Mở khóa" }));

    expect(await screen.findByText("Bảng lương")).toBeInTheDocument();
    expect(unlock).toHaveBeenCalledWith("Luong-cap-2!");
  });
});
