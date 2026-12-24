import { Fragment, useEffect, useRef, useState } from "react";
import { Alert, Badge, Button, Form, Modal, ProgressBar, Table } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AnswerImageGallery } from "../../components/common/AnswerImageGallery";
import { toApiError } from "../../services/apiClient";
import { essayPackageApi, type ImportItem, type ImportPreview, type ImportRow, type ImportRowStatus } from "../../services/essayPackageApi";
import { AnswerImageError, prepareAnswerImage } from "../../utils/answerImage";
import { describeError } from "../../utils/errors";
import { formatNumber } from "../../utils/format";
import type { AnswerImage } from "../../types/api";
import { GradingFilesError, readGradingFiles, type GradingFiles } from "./gradingFiles";

/** Số bài gửi cùng lúc. */
const PARALLEL = 3;
const STATUSES: ImportRowStatus[] = ["READY", "ALREADY_GRADED", "EMPTY", "ERROR"];
const STATUS_COLOR: Record<ImportRowStatus, string> = { READY: "primary", ALREADY_GRADED: "secondary", EMPTY: "light", ERROR: "danger" };

type SendState =
  | { step: "waiting" | "sending" | "done" }
  /** `changed`: người khác vừa chấm bài này, gửi lại cũng bị từ chối; phải xem trước lại. */
  | { step: "failed"; message: string; changed: boolean };

interface GradedImage {
  name: string;
  page: number;
  file: File;
}

/** Dòng ghi điểm được: đã xác định bài và có điểm hợp lệ. */
type SavableRow = ImportRow & { item: ImportItem; score: number };
const isSavable = (row: ImportRow): row is SavableRow =>
  (row.status === "READY" || row.status === "ALREADY_GRADED") && row.item !== null && row.score !== null;

/** Ảnh đã chữa không đọc được: cả bài không gửi, để không ghi điểm thiếu ảnh. */
class GradedImageError extends Error {}

/**
 * Nạp file điểm và ảnh đã chữa (D-95): chọn file → xem trước (chưa ghi gì) → giáo viên xác nhận → gửi từng bài.
 * Nơi gọi chỉ vẽ khi mở; đóng rồi mở lại là bắt đầu từ đầu.
 */
export function ImportGradesDialog({ examId, onHide }: { examId: string; onHide: () => void }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());
  const [states, setStates] = useState<Record<string, SendState>>({});
  const [sending, setSending] = useState(false);
  const alive = useRef(true);
  useEffect(() => {
    alive.current = true;
    return () => {
      alive.current = false;
    };
  }, []);

  const preview = useMutation({
    mutationFn: async (source: File[] | GradingFiles): Promise<{ files: GradingFiles; result: ImportPreview }> => {
      const files = Array.isArray(source) ? await readGradingFiles(source) : source;
      return { files, result: await essayPackageApi.preview(examId, { files: files.markdown, imageNames: [...files.images.keys()] }) };
    },
    onMutate: () => {
      setSelected(new Set());
      setStates({});
    },
    // Bài đã có điểm không tích sẵn: giáo viên phải chủ động chọn ghi đè
    onSuccess: ({ result }) => setSelected(new Set(result.rows.filter((r) => r.status === "READY" && isSavable(r)).map((r) => r.code))),
  });

  const rows = preview.data?.result.rows ?? [];
  const files = preview.data?.files;
  const savable = rows.filter(isSavable);
  const imagesOf = (row: ImportRow): GradedImage[] =>
    row.gradedImages.flatMap(({ name, page }) => {
      const file = files?.images.get(name);
      return file ? [{ name, page, file }] : [];
    });

  const send = async (targets: SavableRow[]) => {
    const setState = (row: ImportRow, state: SendState) => setStates((all) => ({ ...all, [row.code]: state }));
    setSending(true);
    setSelected((codes) => new Set([...codes].filter((code) => !targets.some((r) => r.code === code))));
    setStates((all) => ({ ...all, ...Object.fromEntries(targets.map((r) => [r.code, { step: "waiting" } as const])) }));
    let saved = 0;
    const queue = [...targets];
    const worker = async () => {
      // Đóng trang giữa chừng: không gửi tiếp; nạp lại cùng file thì bài đã ghi hiện "đã có điểm"
      for (let row = queue.shift(); row && alive.current; row = queue.shift()) {
        setState(row, { step: "sending" });
        try {
          await essayPackageApi.gradeWithImages(row.item.attemptId, row.item.attemptQuestionId, {
            score: row.score,
            comment: row.comment,
            expectedGradedAt: row.item.currentGradedAt,
            images: await prepareImages(imagesOf(row)),
          });
          saved++;
          setState(row, { step: "done" });
        } catch (e) {
          setState(row, {
            step: "failed",
            message: e instanceof GradedImageError ? t("essayPackage.imageUnreadable", { name: e.message }) : describeError(e),
            changed: toApiError(e).code === "GRADE_CHANGED",
          });
        }
      }
    };
    await Promise.all(Array.from({ length: PARALLEL }, worker));
    setSending(false);
    if (saved > 0) {
      // Như GradeCard: danh sách bài, số đỏ trên menu và bảng kết quả
      for (const queryKey of [["manual-grading", examId], ["essay-grading"], ["results", examId], ["attempts", examId]]) {
        void queryClient.invalidateQueries({ queryKey });
      }
    }
  };

  const toggle = (codes: string[], on: boolean) =>
    setSelected((all) => {
      const next = new Set(all);
      for (const code of codes) {
        if (on) next.add(code);
        else next.delete(code);
      }
      return next;
    });

  const sent = Object.values(states);
  const failed = savable.filter((r) => states[r.code]?.step === "failed");
  const retryable = failed.filter((r) => !(states[r.code] as { changed?: boolean }).changed);
  const doneCount = sent.filter((s) => s.step === "done").length;
  const chosen = savable.filter((r) => selected.has(r.code));
  const graded = savable.filter((r) => r.status === "ALREADY_GRADED" && !states[r.code]).map((r) => r.code);
  const busy = sending || preview.isPending;

  return (
    <Modal show onHide={() => !sending && onHide()} size="xl" centered scrollable backdrop="static">
      <Modal.Header closeButton={!sending}>
        <Modal.Title as="h2" className="h5">{t("essayPackage.importTitle")}</Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <Form.Group controlId="grading-files" className="mb-3">
          <Form.Label>{t("essayPackage.chooseFiles")}</Form.Label>
          <Form.Control
            type="file"
            multiple
            accept=".zip,.md,.jpg,.jpeg,.png"
            disabled={busy}
            onChange={(e) => {
              const input = e.target as HTMLInputElement;
              const list = [...(input.files ?? [])];
              // Xóa để chọn lại đúng file đó sau khi sửa vẫn nhận
              input.value = "";
              if (list.length > 0) preview.mutate(list);
            }}
          />
          <Form.Text>{t("essayPackage.chooseHint")}</Form.Text>
        </Form.Group>

        {preview.isPending && <p role="status">{t("essayPackage.reading")}</p>}
        {preview.error && (
          <Alert variant="danger">
            {preview.error instanceof GradingFilesError
              ? t(`essayPackage.problem.${preview.error.problem}`, { name: preview.error.fileName })
              : describeError(preview.error)}
          </Alert>
        )}

        {files && (
          <>
            <Notices files={files} result={preview.data!.result} />
            <div className="d-flex flex-wrap align-items-center gap-2 mb-2">
              {STATUSES.map((s) => {
                const count = rows.filter((r) => r.status === s).length;
                return count > 0 && (
                  <Badge key={s} bg={STATUS_COLOR[s]} text={s === "EMPTY" ? "dark" : undefined}>
                    {t(`essayPackage.status.${s}`)}: {count}
                  </Badge>
                );
              })}
              {graded.length > 0 && (
                <Form.Check
                  id="overwrite-all"
                  className="ms-md-auto small mb-0"
                  label={t("essayPackage.overwriteAll", { value: graded.length })}
                  checked={graded.every((code) => selected.has(code))}
                  disabled={busy}
                  onChange={(e) => toggle(graded, e.target.checked)}
                />
              )}
            </div>
            {rows.length === 0 ? (
              <p className="text-secondary">{t("essayPackage.noRows")}</p>
            ) : (
              <Table responsive size="sm" className="align-middle small">
                <thead>
                  <tr>
                    <th><span className="visually-hidden">{t("essayPackage.choose")}</span></th>
                    <th>{t("essayGrading.student")}</th>
                    <th>{t("essayPackage.question")}</th>
                    <th className="text-end">{t("essayPackage.currentScore")}</th>
                    <th className="text-end">{t("essayPackage.newScore")}</th>
                    <th>{t("essayPackage.comment")}</th>
                    <th className="text-center">{t("essayPackage.images")}</th>
                    <th>{t("common.status")}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((row) => (
                    <PreviewRow
                      key={`${row.code}-${row.fileName}-${row.line}`}
                      row={row}
                      images={imagesOf(row)}
                      state={states[row.code]}
                      checked={selected.has(row.code)}
                      disabled={busy}
                      onCheck={(on) => toggle([row.code], on)}
                    />
                  ))}
                </tbody>
              </Table>
            )}
          </>
        )}
      </Modal.Body>
      <Modal.Footer>
        {sent.length > 0 && (
          <div className="flex-grow-1" role="status">
            <ProgressBar now={doneCount + failed.length} max={sent.length} variant={failed.length > 0 ? "warning" : "success"} style={{ height: 6 }} />
            <span className="small">{t("essayPackage.progress", { done: doneCount, total: sent.length, failed: failed.length })}</span>
          </div>
        )}
        {files && !sending && failed.length > 0 && (
          <Button variant="outline-secondary" disabled={busy} onClick={() => preview.mutate(files)}>{t("essayPackage.previewAgain")}</Button>
        )}
        {!sending && retryable.length > 0 && (
          <Button variant="outline-danger" disabled={busy} onClick={() => void send(retryable)}>{t("essayPackage.retryFailed", { value: retryable.length })}</Button>
        )}
        <Button variant="secondary" disabled={sending} onClick={onHide}>{t("common.close")}</Button>
        {files && (
          <Button disabled={busy || chosen.length === 0} onClick={() => void send(chosen)}>
            {sending ? t("essayPackage.saving") : t("essayPackage.confirm", { value: chosen.length })}
          </Button>
        )}
      </Modal.Footer>
    </Modal>
  );
}

function Notices({ files, result }: { files: GradingFiles; result: ImportPreview }) {
  const { t } = useTranslation();
  const unmatched = result.unmatchedImages;
  const ignored = [...result.ignoredFiles, ...files.ignored];
  return (
    <>
      {files.maybeOriginals && <Alert variant="warning" className="py-2 small">{t("essayPackage.maybeOriginals")}</Alert>}
      {unmatched.length > 0 && (
        <Alert variant="warning" className="py-2 small text-break">
          {t("essayPackage.unmatchedImages", { value: unmatched.length })} {unmatched.join(", ")}
        </Alert>
      )}
      {ignored.length > 0 && (
        <Alert variant="light" className="border py-2 small text-break">
          {t("essayPackage.ignoredFiles", { value: ignored.length })} {ignored.join(", ")}
        </Alert>
      )}
    </>
  );
}

function PreviewRow({ row, images, state, checked, disabled, onCheck }: {
  row: ImportRow;
  images: GradedImage[];
  state: SendState | undefined;
  checked: boolean;
  disabled: boolean;
  onCheck: (on: boolean) => void;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const { item } = row;
  const name = item?.fullName || item?.userName || row.code;
  return (
    <Fragment>
      <tr>
        <td>
          <Form.Check
            aria-label={t("essayPackage.chooseRow", { name, code: row.code })}
            checked={checked}
            disabled={disabled || !isSavable(row) || state !== undefined}
            onChange={(e) => onCheck(e.target.checked)}
          />
        </td>
        <td>
          <button type="button" className="btn btn-link btn-sm p-0 text-start" aria-expanded={open} onClick={() => setOpen(!open)}>
            <i className={`bi ${open ? "bi-chevron-down" : "bi-chevron-right"} me-1`} aria-hidden="true" />
            {name}
          </button>
          <div className="text-secondary">
            {item && <>{t("essayPackage.attempt", { value: item.attemptNumber })} · </>}
            <span className="font-monospace">{row.code}</span>
          </div>
        </td>
        <td>{item?.questionCode ?? "—"}</td>
        <td className="text-end">{formatNumber(item?.currentScore)}</td>
        <td className="text-end fw-semibold">
          {formatNumber(row.score)} / {formatNumber(item?.maxScore)}
        </td>
        <td style={{ maxWidth: 260 }}>
          <div className="text-truncate">{row.comment ?? "—"}</div>
        </td>
        <td className="text-center">{images.length}</td>
        <td>
          {state ? (
            <SendStatus state={state} />
          ) : (
            <Badge bg={STATUS_COLOR[row.status]} text={row.status === "EMPTY" ? "dark" : undefined}>{t(`essayPackage.status.${row.status}`)}</Badge>
          )}
          {row.errors.map((text) => <div key={text} className="text-danger">{text}</div>)}
          {row.warnings.map((text) => <div key={text} className="text-warning-emphasis">{text}</div>)}
        </td>
      </tr>
      {open && (
        <tr>
          <td colSpan={8} className="bg-body-tertiary">
            {row.comment && <p className="mb-2" style={{ whiteSpace: "pre-wrap" }}>{row.comment}</p>}
            <div className="row g-3">
              <div className="col-md-6">
                <strong>{t("essayPackage.studentWork")}</strong>
                {item?.answerText && <p className="mb-2" style={{ whiteSpace: "pre-wrap" }}>{item.answerText}</p>}
                {item && item.images.length > 0 ? <AnswerImageGallery images={item.images} /> : <p className="text-secondary mb-0">{t("essayPackage.noImages")}</p>}
              </div>
              <div className="col-md-6">
                <strong>{t("essayPackage.gradedImages")}</strong>
                {images.length > 0 ? <GradedImages images={images} /> : <p className="text-secondary mb-0">{t("essayPackage.noImages")}</p>}
              </div>
            </div>
          </td>
        </tr>
      )}
    </Fragment>
  );
}

function SendStatus({ state }: { state: SendState }) {
  const { t } = useTranslation();
  if (state.step === "failed") return <span className="text-danger">{state.message}</span>;
  return <Badge bg={state.step === "done" ? "success" : "info"}>{t(`essayPackage.step.${state.step}`)}</Badge>;
}

/** Ảnh trên máy, đọc thành data: vì CSP không cho img-src blob:. Chỉ đọc khi mở dòng. */
function GradedImages({ images }: { images: GradedImage[] }) {
  const { t } = useTranslation();
  const [loaded, setLoaded] = useState<AnswerImage[] | null>(null);
  // Danh sách tạo lại mỗi lần vẽ nhưng file bên trong giữ nguyên: đọc một lần lúc mở dòng
  const source = useRef(images);
  useEffect(() => {
    let active = true;
    void Promise.all(
      source.current.map(async ({ file, page, name }) => ({ id: name, url: await readAsDataUrl(file), sizeBytes: file.size, order: page })),
    ).then((list) => active && setLoaded(list));
    return () => {
      active = false;
    };
  }, []);
  return loaded ? <AnswerImageGallery images={loaded} /> : <p className="text-secondary mb-0">{t("common.loading")}</p>;
}

function readAsDataUrl(file: File): Promise<string> {
  return new Promise((resolve) => {
    const reader = new FileReader();
    reader.onloadend = () => resolve(typeof reader.result === "string" ? reader.result : "");
    reader.readAsDataURL(file);
  });
}

/** Thu nhỏ và xuất JPEG như ảnh học sinh; làm lần lượt để không giữ nhiều ảnh lớn trong bộ nhớ. */
async function prepareImages(images: GradedImage[]): Promise<{ page: number; file: File }[]> {
  const result: { page: number; file: File }[] = [];
  for (const { file, page, name } of images) {
    try {
      result.push({ page, file: (await prepareAnswerImage(file)).file });
    } catch (e) {
      throw e instanceof AnswerImageError ? new GradedImageError(name) : e;
    }
  }
  return result;
}
