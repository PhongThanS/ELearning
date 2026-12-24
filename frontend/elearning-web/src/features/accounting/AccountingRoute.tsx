import { PayrollGate } from "../payroll/PayrollGate";
import { AccountingPage } from "./AccountingPage";

/** Trang kế toán sau lớp mật khẩu cấp 2, dùng chung với trang lương (D-85). */
export function AccountingRoute() {
  return (
    <PayrollGate>
      <AccountingPage />
    </PayrollGate>
  );
}
