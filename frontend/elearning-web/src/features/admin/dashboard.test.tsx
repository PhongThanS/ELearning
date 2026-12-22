import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { MemoryRouter } from "react-router";
import { Permissions } from "../../constants/permissions";
import { ToastProvider } from "../../components/common/Feedback";
import { adminApi, attendanceApi, usersApi } from "../../services/api";
import { DashboardPage } from "./DashboardPage";

const auth = vi.hoisted(() => ({ permissions: [] as string[] }));
vi.mock("../auth/useAuth", () => ({ useAuth: () => ({ hasPermission: (p: string) => auth.permissions.includes(p) }) }));

const as = <T,>(v: unknown) => v as T;

function setup(permissions: string[]) {
  auth.permissions = permissions;
  vi.spyOn(adminApi, "dashboard").mockResolvedValue(as({ upcomingExams: [] }));
  vi.spyOn(adminApi, "dashboardInsights").mockResolvedValue(
    as({
      year: 2026, month: 12, activeStudents: 3, activeClasses: 3, totalExams: 1, totalQuestions: 1, topByClass: [],
      watchlist: [
        { classroomId: "c1", classCode: "L1", studentId: "s1", fullName: "Lê An", userName: "an", assessmentAverage: 4, homeworkAverage: 5, monthlyScore: 6, absences: 0 },
      ],
      newStudents: [
        { studentId: "s2", fullName: "Trần Bình", userName: "binh", classCodes: ["L2"], studentPhone: null, parentName: "Trần Mẹ", parentPhone: "0900000001", createdAt: "2026-12-20T03:00:00Z" },
      ],
    }),
  );
  vi.spyOn(attendanceApi, "classes").mockResolvedValue(
    as([
      { id: "c1", code: "L1", name: "L1", isActive: true, studentCount: 5 },
      { id: "c2", code: "L2", name: "L2", isActive: true, studentCount: 2 },
      { id: "c3", code: "L3", name: "L3", isActive: true, studentCount: 0 },
      { id: "c4", code: "L4", name: "L4", isActive: false, studentCount: 9 },
    ]),
  );
  const user = vi.spyOn(usersApi, "get").mockResolvedValue(
    as({ id: "s2", email: "binh@example.test", isActive: true, lastLoginAt: null, roles: [{ id: "r", code: "STUDENT", name: "Học viên" }] }),
  );
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <ToastProvider>
        <MemoryRouter>
          <DashboardPage />
        </MemoryRouter>
      </ToastProvider>
    </QueryClientProvider>,
  );
  return user;
}

describe("Tổng quan", () => {
  afterEach(() => vi.restoreAllMocks());

  it("AC-110: bộ lọc có mọi lớp đang hoạt động có học viên", async () => {
    setup([Permissions.AttendanceTake]);
    const filter = await screen.findByLabelText("Lọc theo lớp");
    await waitFor(() => expect(within(filter).getAllByRole("option").map((o) => o.textContent)).toEqual(["Tất cả lớp", "L1", "L2"]));
  });

  it("AC-107: đủ quyền thì popup có email, vai trò, lần đăng nhập và hai nút", async () => {
    setup([Permissions.AttendanceTake, Permissions.UserView]);
    await userEvent.click(await screen.findByRole("button", { name: "Trần Bình" }));
    const dialog = within(await screen.findByRole("dialog"));
    expect(await dialog.findByText("binh@example.test")).toBeInTheDocument();
    expect(dialog.getByText("Chưa đăng nhập")).toBeInTheDocument();
    expect(dialog.getByText("Học viên")).toBeInTheDocument();
    expect(dialog.getByRole("link", { name: "Trang Người dùng" })).toHaveAttribute("href", "/admin/users/s2");
    expect(await dialog.findByRole("button", { name: "Xem nhận xét từng buổi" })).toBeInTheDocument();
  });

  it("AC-107: không có User.View thì không gọi chi tiết người dùng, không có ô email và không báo lỗi", async () => {
    const user = setup([]);
    await userEvent.click(await screen.findByRole("button", { name: "Trần Bình" }));
    const dialog = within(await screen.findByRole("dialog"));
    expect(dialog.getByText("0900000001")).toBeInTheDocument();
    expect(dialog.queryByText("Email")).not.toBeInTheDocument();
    expect(dialog.queryByRole("alert")).not.toBeInTheDocument();
    expect(dialog.queryByRole("link", { name: "Trang Người dùng" })).not.toBeInTheDocument();
    expect(user).not.toHaveBeenCalled();
  });

  it("AC-108: báo cáo nhận xét tháng lấy điểm KT tháng từ bảng điểm cùng tháng; bảng điểm lỗi thì báo, không hiện số", async () => {
    vi.spyOn(attendanceApi, "history").mockResolvedValue(
      as({ studentId: "s1", fullName: "Lê An", userName: "an", classroomCode: "L1", classroomName: "L1", year: 2026, month: 12, items: [], summary: {} }),
    );
    const gradebook = vi.spyOn(attendanceApi, "gradebook").mockRejectedValue(new Error("mất mạng"));
    setup([Permissions.AttendanceTake]);
    await userEvent.click(await screen.findByRole("button", { name: "Xem nhận xét" }));
    const dialog = within(await screen.findByRole("dialog"));
    expect(await dialog.findByRole("button", { name: /Tải lại/ })).toBeInTheDocument();
    gradebook.mockResolvedValue(as({ students: [{ userId: "s1", finalScore: 7.25 }] }));
    await userEvent.click(dialog.getByRole("button", { name: /Tải lại/ }));
    expect(await dialog.findByText("KT tháng: 7,25")).toBeInTheDocument();
  });
});
