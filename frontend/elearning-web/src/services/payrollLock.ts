/**
 * Phiên mở khóa trang Chấm công & lương và trang Kế toán bằng mật khẩu cấp 2 (D-67, D-85). Token chỉ giữ trong bộ nhớ:
 * tải lại trang hoặc rời hai trang này là phải nhập lại. Server mới là nơi quyết định token còn hiệu lực.
 */
let token: string | null = null;
const listeners = new Set<() => void>();

export const payrollLock = {
  token: () => token,
  isUnlocked: () => token !== null,
  set: (value: string | null) => {
    if (value === token) return;
    token = value;
    listeners.forEach((listener) => listener());
  },
  subscribe: (listener: () => void) => {
    listeners.add(listener);
    return () => {
      listeners.delete(listener);
    };
  },
};
