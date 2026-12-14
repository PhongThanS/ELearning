import { PayrollGate } from "./PayrollGate";
import { PayrollPage } from "./PayrollPage";

/** Trang lương sau lớp mật khẩu cấp 2 (D-67). */
export function PayrollRoute() {
  return (
    <PayrollGate>
      <PayrollPage />
    </PayrollGate>
  );
}
