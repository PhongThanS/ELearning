import { useState } from "react";
import { Button, Modal } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import type { DuplicateCheckResult, QuestionMatch } from "../../types/api";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import { duplicateText, isStrongMatch, type FileRef } from "./duplicateCheck";

/** Link mở câu trong kho ở tab mới, để không mất phần đang soạn hoặc file đang nhập. */
export function MatchLink({ match, className }: { match: QuestionMatch; className?: string }) {
  const { t } = useTranslation();
  return (
    <a href={`/admin/questions/${match.questionId}/edit`} target="_blank" rel="noopener" className={className}>
      {t("duplicates.openQuestion", { code: match.code })}
    </a>
  );
}

/** Danh sách câu giống nhau (server trả tối đa 5 câu) kèm số câu còn lại. "Cùng dạng" là dòng chữ nhỏ. */
export function DuplicateMatches({ matches, total, fileRef }: { matches: readonly QuestionMatch[]; total: number; fileRef?: FileRef }) {
  const { t } = useTranslation();
  // Có quyền thêm câu chưa chắc có quyền xem kho
  const canOpen = useAuth().hasPermission(Permissions.QuestionView);
  return (
    <>
      <ul className="mb-0 ps-3">
        {matches.map((match) => (
          <li key={`${match.questionId ?? match.fileIndex}-${match.kind}`} className={isStrongMatch(match) ? undefined : "small text-secondary"}>
            {duplicateText(t, match, fileRef)}
            {canOpen && match.questionId && <MatchLink match={match} className="ms-1" />}
          </li>
        ))}
      </ul>
      {total > matches.length && <div className="small text-secondary mt-1">{t("duplicates.more", { value: total - matches.length })}</div>}
    </>
  );
}

/** Hỏi lại trước khi lưu câu đã có trong kho. Đóng hộp thoại = quay lại sửa, không lưu. */
export function DuplicateDialog({ result: current, onBack, onSave }: { result: DuplicateCheckResult | null; onBack: () => void; onSave: () => void }) {
  const { t } = useTranslation();
  // Giữ nội dung trong lúc hộp thoại mờ dần, nếu không tiêu đề đổi ngay trước mắt
  const [result, setResult] = useState(current);
  if (current && current !== result) setResult(current);
  // "AA" và "Aa" có thể là hai câu khác nhau: không khẳng định câu đã có
  const caseOnly = !!result && !result.matches.some((m) => m.kind === "EXACT" || m.kind === "ANSWER_CONFLICT");
  return (
    <Modal show={!!current} onHide={onBack} centered aria-labelledby="duplicate-dialog-title">
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5" id="duplicate-dialog-title">{t(caseOnly ? "duplicates.dialogTitleCaseOnly" : "duplicates.dialogTitle")}</Modal.Title>
      </Modal.Header>
      <Modal.Body>
        {result && <DuplicateMatches matches={result.matches} total={result.total} />}
        {result?.ready === false && <div className="small text-secondary mt-2">{t("duplicates.notReady")}</div>}
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onBack}>{t("duplicates.backToEdit")}</Button>
        <Button onClick={onSave}>{t("duplicates.saveAnyway")}</Button>
      </Modal.Footer>
    </Modal>
  );
}
