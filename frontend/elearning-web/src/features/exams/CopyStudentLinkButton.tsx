import type { MouseEvent } from "react";
import { Button } from "react-bootstrap";
import { useToast } from "../../components/common/toast";
import type { AccessMode, ExamStatus } from "../../types/api";

/**
 * Link học sinh mở để vào đề: trang đề phía học sinh (chưa đăng nhập thì đăng nhập xong quay lại đúng trang này).
 * Dùng địa chỉ theo tên đề (D-91), đề chưa có thì dùng mã.
 */
export function studentExamLink(exam: { examId: string; slug?: string | null }, origin: string = window.location.origin): string {
  return `${origin}/student/exams/${exam.slug || exam.examId}`;
}

/** Chép văn bản: Clipboard API, trình duyệt chặn thì thử cách cũ (ô ẩn + execCommand). Trả false nếu không chép được. */
async function copyText(text: string): Promise<boolean> {
  try {
    await navigator.clipboard.writeText(text);
    return true;
  } catch {
    const area = document.createElement("textarea");
    area.value = text;
    area.setAttribute("readonly", "");
    area.style.position = "fixed";
    area.style.opacity = "0";
    document.body.appendChild(area);
    area.select();
    let ok = false;
    try {
      ok = document.execCommand("copy");
    } catch {
      ok = false;
    }
    document.body.removeChild(area);
    return ok;
  }
}

/**
 * Nút "Sao chép link cho học sinh": giáo viên chép link trang đề phía học sinh để gửi (Zalo…).
 * Đề nháp thì khóa (học sinh chưa vào được); đề chỉ cho người được gán / đang đóng thì vẫn chép nhưng nhắc trước.
 * compact: chỉ hiện biểu tượng (dòng trong bảng / danh sách).
 */
export function CopyStudentLinkButton({
  examId,
  slug,
  status,
  accessMode,
  compact = false,
}: {
  examId: string;
  slug: string | null | undefined;
  status: ExamStatus;
  accessMode: AccessMode;
  compact?: boolean;
}) {
  const toast = useToast();
  const draft = status === "DRAFT";
  const label = "Sao chép link cho học sinh";
  const title = draft ? "Xuất bản đề trước khi gửi link cho học sinh" : `${label}: học sinh mở link là vào trang làm đề`;

  const copy = async (e: MouseEvent) => {
    // Nút nằm trong dòng bấm được (bảng đề, danh sách mục): không mở dòng
    e.stopPropagation();
    e.preventDefault();
    const link = studentExamLink({ examId, slug });
    if (!(await copyText(link))) {
      toast.info(`Trình duyệt chặn sao chép tự động — hãy chép link này: ${link}`);
      return;
    }
    toast.success("Đã sao chép link đề — dán (Ctrl+V) vào Zalo để gửi học sinh.");
    if (status === "CLOSED") {
      toast.info("Đề đang đóng: học sinh mở link sẽ chưa làm bài được cho tới khi mở lại đề.");
    } else if (accessMode === "ASSIGNED") {
      toast.info("Đề chỉ dành cho người được gán: học sinh chưa được gán (hoặc không thuộc lớp được gán) sẽ không vào được.");
    }
  };

  return (
    <Button
      variant="outline-secondary"
      size={compact ? "sm" : undefined}
      disabled={draft}
      title={title}
      aria-label={label}
      onClick={(e) => void copy(e)}
    >
      <i className={`bi bi-link-45deg${compact ? "" : " me-1"}`} aria-hidden="true" />
      {!compact && "Sao chép link cho học sinh"}
    </Button>
  );
}
