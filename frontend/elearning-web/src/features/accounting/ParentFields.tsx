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
 * Chữ trong một ô tự lưu. Chữ người dùng gõ được giữ tới khi server có đúng chữ đó: kết quả của lần lưu trước về muộn không được
 * xóa phần gõ thêm. Không có gì đang sửa thì ô theo dữ liệu server.
 */
function useDraft(serverValue: string, send: (value: string) => Promise<unknown>) {
  const [draft, setDraft] = useState<string | null>(null);
  const [focused, setFocused] = useState(false);
  const [sending, setSending] = useState<{ value: string } | null>(null);

  // Đang ở trong ô thì chỉ bỏ khi giống hệt, để không nuốt dấu cách vừa gõ
  if (draft !== null && !sending && (focused ? draft : draft.trim()) === serverValue) setDraft(null);

  const commit = (value: string) => {
    // So với lần gửi gần nhất: dữ liệu server còn cũ khi lần gửi đó chưa xong
    if (value === (sending?.value ?? serverValue)) return;
    const job = { value };
    setSending(job);
    const done = () => setSending((s) => (s === job ? null : s));
    // Lỗi đã báo ở onError; chữ còn trong ô, rời ô lần nữa thì gửi lại
    send(value).then(done, done);
  };

  return { value: draft ?? serverValue, setDraft, setFocused, commit };
}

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

  const name = useDraft(parentName ?? "", (value) => save.mutateAsync({ parentName: value }));
  const phone = useDraft(parentPhone ?? "", (value) => save.mutateAsync({ parentPhone: value }));

  const commitPhone = (raw: string) => {
    const value = raw.trim();
    const invalid = value !== "" && !isValidPhone(value);
    setPhoneInvalid(invalid);
    // Bấm thẳng "Xong" thì popup đóng ngay, lỗi cạnh ô không kịp thấy
    if (invalid) toast.error(t("accounting.parentPhoneInvalid"));
    else phone.commit(value);
  };

  return (
    <div className="kh-info kh-parent">
      <Form.Group controlId="kh-parent-name">
        <Form.Label>{t("accounting.parentName")}</Form.Label>
        <Form.Control
          size="sm"
          autoComplete="off"
          value={name.value}
          maxLength={MAX_PARENT_NAME_LENGTH}
          onChange={(e) => name.setDraft(e.target.value)}
          onKeyDown={leaveOnKey}
          onFocus={() => name.setFocused(true)}
          onBlur={(e) => {
            name.setFocused(false);
            name.commit(e.target.value.trim());
          }}
        />
      </Form.Group>
      <Form.Group controlId="kh-parent-phone">
        <Form.Label>{t("accounting.parentPhone")}</Form.Label>
        <Form.Control
          size="sm"
          type="tel"
          autoComplete="off"
          value={phone.value}
          maxLength={MAX_PHONE_LENGTH}
          isInvalid={phoneInvalid}
          onChange={(e) => {
            phone.setDraft(e.target.value);
            setPhoneInvalid(false);
          }}
          onKeyDown={leaveOnKey}
          onFocus={() => phone.setFocused(true)}
          onBlur={(e) => {
            phone.setFocused(false);
            commitPhone(e.target.value);
          }}
        />
        <Form.Control.Feedback type="invalid">{t("accounting.parentPhoneInvalid")}</Form.Control.Feedback>
      </Form.Group>
    </div>
  );
}
