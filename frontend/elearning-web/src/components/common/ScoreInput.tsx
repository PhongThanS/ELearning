import { Form } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { parseScore } from "../../utils/score";

/**
 * Ô nhập điểm một câu (D-82). Dùng ô chữ thay cho type="number": trình duyệt tiếng Anh bỏ mất dấu phẩy của "0,2" và
 * nhận thành 2. Ô trống không báo lỗi; nơi dùng tự quyết định có bắt buộc hay không.
 */
export function ScoreInput({
  value,
  onChange,
  isInvalid = false,
  ...rest
}: {
  value: string;
  onChange: (text: string) => void;
  isInvalid?: boolean;
  id?: string;
  size?: "sm" | "lg";
  placeholder?: string;
  disabled?: boolean;
  style?: React.CSSProperties;
  onBlur?: () => void;
  "aria-label"?: string;
}) {
  const { t } = useTranslation();
  const invalid = isInvalid || (value.trim() !== "" && parseScore(value) === null);
  return (
    <Form.Control
      {...rest}
      type="text"
      inputMode="decimal"
      autoComplete="off"
      value={value}
      isInvalid={invalid}
      aria-invalid={invalid}
      title={invalid ? t("scoring.invalid") : undefined}
      onChange={(e) => onChange(e.target.value)}
    />
  );
}
