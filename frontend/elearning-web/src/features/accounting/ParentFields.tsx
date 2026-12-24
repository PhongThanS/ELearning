import { useState, type KeyboardEvent } from "react";
import { Form } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQueryClient, type QueryKey } from "@tanstack/react-query";
import { accountingApi } from "../../services/api";
import { useToast } from "../../components/common/toast";
import type { TuitionHistory } from "../../types/api";
import { MAX_PARENT_NAME_LENGTH, MAX_PHONE_LENGTH, isValidPhone } from "./accountingLogic";
import { TUITION_SCOPE } from "./tuitionSave";

// Esc đóng popup làm ô biến mất mà không có sự kiện rời ô, nên rời ô trước để kịp lưu
const leaveOnKey = (e: KeyboardEvent<HTMLInputElement>) => {
  if (e.key === "Enter" || e.key === "Escape") e.currentTarget.blur();
};

/**
 * Tên và SĐT phụ huynh trong popup lịch sử học phí (D-97), tự lưu khi rời ô. Mỗi lần sửa là một lệnh gửi đúng ô vừa đổi; số liệu
 * học phí không đổi nên không tải lại bảng tháng. Cùng scope với các lệnh lưu học phí vì chúng trả về cả hai trường này.
 */
export function ParentFields({ history, historyKey }: { history: TuitionHistory; historyKey: QueryKey }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const toast = useToast();
  const [phoneInvalid, setPhoneInvalid] = useState(false);
  const { studentId, parentName, parentPhone } = history;
  const save = useMutation({
    scope: TUITION_SCOPE,
    mutationFn: (patch: { parentName?: string; parentPhone?: string }) => accountingApi.updateParent(studentId, patch),
    onSuccess: (saved) => {
      qc.setQueryData<TuitionHistory>(historyKey, (h) => h && { ...h, parentName: saved.parentName, parentPhone: saved.parentPhone });
      // Các trang khác dùng chung liên hệ này: chỉ đánh dấu cũ, mở trang mới tải
      void qc.invalidateQueries({ queryKey: ["user", studentId] });
      void qc.invalidateQueries({ queryKey: ["attendance-session"] });
      void qc.invalidateQueries({ queryKey: ["dashboard-insights"] });
    },
    onError: (e) => toast.error(e),
  });

  const commitPhone = (raw: string) => {
    const value = raw.trim();
    const invalid = value !== "" && !isValidPhone(value);
    setPhoneInvalid(invalid);
    // Bấm thẳng "Xong" thì popup đóng ngay, lỗi cạnh ô không kịp thấy
    if (invalid) toast.error(t("accounting.parentPhoneInvalid"));
    else if (value !== (parentPhone ?? "")) save.mutate({ parentPhone: value });
  };

  return (
    <div className="kh-info kh-parent">
      <Form.Group controlId="kh-parent-name">
        <Form.Label>{t("accounting.parentName")}</Form.Label>
        <Form.Control
          key={parentName ?? ""}
          size="sm"
          autoComplete="off"
          defaultValue={parentName ?? ""}
          maxLength={MAX_PARENT_NAME_LENGTH}
          onKeyDown={leaveOnKey}
          onBlur={(e) => {
            const value = e.target.value.trim();
            if (value !== (parentName ?? "")) save.mutate({ parentName: value });
          }}
        />
      </Form.Group>
      <Form.Group controlId="kh-parent-phone">
        <Form.Label>{t("accounting.parentPhone")}</Form.Label>
        <Form.Control
          key={parentPhone ?? ""}
          size="sm"
          type="tel"
          autoComplete="off"
          defaultValue={parentPhone ?? ""}
          maxLength={MAX_PHONE_LENGTH}
          isInvalid={phoneInvalid}
          onChange={() => setPhoneInvalid(false)}
          onKeyDown={leaveOnKey}
          onBlur={(e) => commitPhone(e.target.value)}
        />
        <Form.Control.Feedback type="invalid">{t("accounting.parentPhoneInvalid")}</Form.Control.Feedback>
      </Form.Group>
    </div>
  );
}
