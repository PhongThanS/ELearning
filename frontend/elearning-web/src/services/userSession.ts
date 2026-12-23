import { payrollLock } from "./payrollLock";

/**
 * Số thứ tự phiên đăng nhập trong tab: đổi khi đăng xuất, hết phiên hoặc sang người khác; làm mới token của cùng một
 * người thì giữ nguyên. Việc còn chờ gửi (ô chấm công) so số này để không gửi nhầm bằng phiên của người sau.
 */
let userId: string | null = null;
let version = 0;

export const userSession = {
  version: () => version,
  setUser: (next: string | null) => {
    if (next === userId) return;
    userId = next;
    version++;
    payrollLock.set(null); // mật khẩu cấp 2 đã nhập là của người trước (D-67)
  },
};
