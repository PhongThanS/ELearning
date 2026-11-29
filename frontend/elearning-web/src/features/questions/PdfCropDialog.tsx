import { useEffect, useRef, useState, type PointerEvent } from "react";
import { Alert, Button, Form, InputGroup, ListGroup, Modal, Spinner } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { MAX_IMAGE_BYTES, readAsDataUrl } from "./pendingImages";
import {
  cleanImageName,
  cropPixels,
  fallbackImageName,
  isUsableCrop,
  nextMissing,
  outputSize,
  PAGE_RENDER_WIDTH,
  selectionFromPoints,
  type Point,
  type Selection,
} from "./pdfCrop";
import type { PDFDocumentProxy } from "./pdfDocument";

export type CropTarget = {
  /** Đích ghi trong file .md, ví dụ "hinh-p1-c5.png". */
  target: string;
  /** Câu chứa dòng ảnh, ví dụ "Câu 5 · PHẦN I". */
  label: string;
  /** Ảnh đang ghép với dòng này (nếu có). */
  previewUrl: string | null;
};

type Props = {
  file: File;
  targets: CropTarget[];
  /** Tên các ảnh đã có, để đặt tên không trùng. */
  imageNames: string[];
  onSave: (image: { name: string; file: File; previewUrl: string }) => void;
  onClose: () => void;
};

/** Cắt vùng đã chọn của trang đã dựng thành ảnh PNG; ảnh quá 2 MB thì chuyển JPEG. */
async function cropToFile(page: HTMLCanvasElement, selection: Selection, name: string): Promise<File | null> {
  const crop = cropPixels(selection, page.width, page.height);
  const size = outputSize(crop.width, crop.height);
  const canvas = document.createElement("canvas");
  canvas.width = size.width;
  canvas.height = size.height;
  const context = canvas.getContext("2d");
  if (!context) {
    return null;
  }
  context.fillStyle = "#fff";
  context.fillRect(0, 0, size.width, size.height);
  context.imageSmoothingQuality = "high";
  context.drawImage(page, crop.x, crop.y, crop.width, crop.height, 0, 0, size.width, size.height);
  const toBlob = (type: string) => new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, type, 0.9));
  let blob = await toBlob("image/png");
  if (blob && blob.size > MAX_IMAGE_BYTES) {
    blob = await toBlob("image/jpeg");
  }
  if (!blob || blob.size > MAX_IMAGE_BYTES) {
    return null;
  }
  // File .md ghép ảnh theo tên bỏ đuôi, nên đổi sang .jpg vẫn khớp
  return new File([blob], blob.type === "image/jpeg" ? name.replace(/\.png$/, ".jpg") : name, { type: blob.type });
}

/** Xem từng trang đề PDF, kéo chuột (hoặc ngón tay) khoanh hình rồi gán cho dòng ảnh của file .md (D-50). */
export function PdfCropDialog({ file, targets, imageNames, onSave, onClose }: Props) {
  const { t } = useTranslation();
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const dragStart = useRef<Point | null>(null);
  const listRef = useRef<HTMLDivElement>(null);
  const [pdf, setPdf] = useState<PDFDocumentProxy | null>(null);
  const [page, setPage] = useState(1);
  const [rendered, setRendered] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [selection, setSelection] = useState<Selection | null>(null);
  const [preview, setPreview] = useState<string | null>(null);
  // null = chưa chọn tay: lấy hình còn thiếu đầu tiên
  const [chosen, setChosen] = useState<string | null>(null);
  const [customName, setCustomName] = useState("");
  const [saving, setSaving] = useState(false);

  const names = targets.map((x) => x.target);
  const done = new Set(targets.filter((x) => x.previewUrl).map((x) => x.target));
  const current = chosen !== null && names.includes(chosen) ? chosen : nextMissing(names, done, null);
  const ready = pdf !== null && rendered === page;

  useEffect(() => {
    let cancelled = false;
    let opened: PDFDocumentProxy | null = null;
    void (async () => {
      try {
        const { openPdf } = await import("./pdfDocument");
        opened = await openPdf(file);
        if (cancelled) {
          void opened.loadingTask.destroy();
        } else {
          setPdf(opened);
        }
      } catch {
        if (!cancelled) {
          setError(t("pdfCrop.openError"));
        }
      }
    })();
    return () => {
      cancelled = true;
      void opened?.loadingTask.destroy();
    };
  }, [file, t]);

  useEffect(() => {
    if (!pdf) {
      return;
    }
    let cancelled = false;
    let task: { cancel: () => void } | null = null;
    void (async () => {
      try {
        const loaded = await pdf.getPage(page);
        const canvas = canvasRef.current;
        if (cancelled || !canvas) {
          return;
        }
        const scale = PAGE_RENDER_WIDTH / loaded.getViewport({ scale: 1 }).width;
        const viewport = loaded.getViewport({ scale });
        canvas.width = Math.round(viewport.width);
        canvas.height = Math.round(viewport.height);
        const render = loaded.render({ canvas, viewport });
        task = render;
        await render.promise;
        if (!cancelled) {
          setRendered(page);
        }
      } catch (e) {
        if (!cancelled && !(e instanceof Error && e.name === "RenderingCancelledException")) {
          setError(t("pdfCrop.renderError", { page }));
        }
      }
    })();
    return () => {
      cancelled = true;
      task?.cancel();
    };
  }, [pdf, page, t]);

  const clearSelection = () => {
    dragStart.current = null;
    setSelection(null);
    setPreview(null);
  };

  const goTo = (next: number) => {
    if (pdf && next >= 1 && next <= pdf.numPages && next !== page) {
      clearSelection();
      setError(null);
      setPage(next);
    }
  };

  const pointAt = (e: PointerEvent<HTMLDivElement>): Point => {
    const box = e.currentTarget.getBoundingClientRect();
    return { x: (e.clientX - box.left) / box.width, y: (e.clientY - box.top) / box.height };
  };

  const onPointerDown = (e: PointerEvent<HTMLDivElement>) => {
    if (!ready || e.button !== 0) {
      return;
    }
    e.currentTarget.setPointerCapture(e.pointerId);
    clearSelection();
    dragStart.current = pointAt(e);
  };

  const onPointerMove = (e: PointerEvent<HTMLDivElement>) => {
    if (dragStart.current) {
      setSelection(selectionFromPoints(dragStart.current, pointAt(e)));
    }
  };

  const onPointerUp = (e: PointerEvent<HTMLDivElement>) => {
    const start = dragStart.current;
    const canvas = canvasRef.current;
    if (!start || !canvas) {
      return;
    }
    dragStart.current = null;
    const area = selectionFromPoints(start, pointAt(e));
    if (!isUsableCrop(cropPixels(area, canvas.width, canvas.height))) {
      clearSelection();
      return;
    }
    setSelection(area);
    void cropToFile(canvas, area, "xem-truoc.png").then(async (f) => setPreview(f ? await readAsDataUrl(f) : null));
  };

  // Có danh sách hình thì chỉ lưu vào một dòng ảnh của file .md (đủ hình mà chưa chọn dòng nào thì không lưu)
  const name =
    targets.length > 0
      ? (current?.split(/[\\/]/).pop() ?? null)
      : cleanImageName(customName || fallbackImageName(page, imageNames));

  // Danh sách dài: giữ hình đang chọn trong tầm nhìn
  useEffect(() => {
    listRef.current?.querySelector('[aria-current="true"]')?.scrollIntoView?.({ block: "nearest" });
  }, [current]);

  const save = async () => {
    const canvas = canvasRef.current;
    if (!canvas || !selection || !name || saving) {
      return;
    }
    setSaving(true);
    try {
      const cropped = await cropToFile(canvas, selection, name);
      if (!cropped) {
        setError(t("pdfCrop.tooLarge"));
        return;
      }
      onSave({ name: cropped.name, file: cropped, previewUrl: await readAsDataUrl(cropped) });
      // Chuyển sang hình còn thiếu kế tiếp
      if (current !== null) {
        setChosen(nextMissing(names, new Set([...done, current]), current) ?? current);
      }
      setCustomName("");
      clearSelection();
    } finally {
      setSaving(false);
    }
  };

  const missing = targets.length - done.size;

  return (
    <Modal show fullscreen onHide={onClose} aria-labelledby="pdf-crop-title">
      <Modal.Header closeButton>
        <Modal.Title id="pdf-crop-title" className="h5 mb-0">
          {t("pdfCrop.title")} <span className="small text-secondary fw-normal">{file.name}</span>
        </Modal.Title>
      </Modal.Header>
      <Modal.Body className="pdf-crop">
        <div className="pdf-crop-main">
          <div className="d-flex align-items-center justify-content-center gap-2 mb-2">
            <Button size="sm" variant="outline-primary" disabled={!pdf || page <= 1} onClick={() => goTo(page - 1)} aria-label={t("pdfCrop.previousPage")}>
              <i className="bi bi-chevron-left" aria-hidden="true" />
            </Button>
            <Form.Select
              size="sm"
              className="w-auto"
              aria-label={t("pdfCrop.pageSelect")}
              value={page}
              disabled={!pdf}
              onChange={(e) => goTo(Number(e.target.value))}
            >
              {Array.from({ length: pdf?.numPages ?? 1 }, (_, i) => (
                <option key={i + 1} value={i + 1}>{t("pdfCrop.page", { page: i + 1, total: pdf?.numPages ?? 1 })}</option>
              ))}
            </Form.Select>
            <Button size="sm" variant="outline-primary" disabled={!pdf || page >= pdf.numPages} onClick={() => goTo(page + 1)} aria-label={t("pdfCrop.nextPage")}>
              <i className="bi bi-chevron-right" aria-hidden="true" />
            </Button>
          </div>
          {error && <Alert variant="danger" className="py-2 small">{error}</Alert>}
          {!ready && !error && (
            <div className="text-center text-secondary small my-3"><Spinner size="sm" className="me-2" />{t("pdfCrop.loading")}</div>
          )}
          <div className="pdf-crop-stage">
            <div
              className="pdf-crop-page"
              hidden={!ready}
              onPointerDown={onPointerDown}
              onPointerMove={onPointerMove}
              onPointerUp={onPointerUp}
              onPointerCancel={clearSelection}
              data-testid="pdf-crop-page"
            >
              <canvas ref={canvasRef} aria-label={t("pdfCrop.page", { page, total: pdf?.numPages ?? 1 })} />
              {selection && (
                <div
                  className="pdf-crop-selection"
                  style={{
                    left: `${selection.x * 100}%`,
                    top: `${selection.y * 100}%`,
                    width: `${selection.width * 100}%`,
                    height: `${selection.height * 100}%`,
                  }}
                />
              )}
            </div>
          </div>
        </div>

        <aside className="pdf-crop-side">
          <div className="small text-secondary mb-2">{t("pdfCrop.hint")}</div>
          <div className="border rounded p-2 mb-3">
            {/* Khung cao cố định để nút Lưu không nhảy chỗ theo hình vừa khoanh */}
            <div className="pdf-crop-preview">
              {preview ? (
                <img src={preview} alt={t("pdfCrop.previewAlt")} />
              ) : (
                <span className="text-secondary small">{t("pdfCrop.noSelection")}</span>
              )}
            </div>
            {targets.length === 0 && (
              <InputGroup size="sm" className="mt-2">
                <InputGroup.Text>{t("pdfCrop.fileName")}</InputGroup.Text>
                <Form.Control
                  aria-label={t("pdfCrop.fileName")}
                  value={customName}
                  placeholder={fallbackImageName(page, imageNames)}
                  onChange={(e) => setCustomName(e.target.value)}
                />
              </InputGroup>
            )}
            <Button className="w-100 mt-2" disabled={!preview || !name || saving} onClick={() => void save()}>
              <i className="bi bi-crop me-1" aria-hidden="true" />
              {name ? t("pdfCrop.saveAs", { name }) : t("pdfCrop.save")}
            </Button>
          </div>

          {targets.length > 0 ? (
            <>
              <div className="fw-semibold small mb-1" role="status">
                {missing === 0 ? t("pdfCrop.allDone") : t("pdfCrop.missing", { count: missing, total: targets.length })}
              </div>
              <div className="pdf-crop-list mb-2" ref={listRef}>
              <ListGroup>
                {targets.map((x) => (
                  <ListGroup.Item
                    key={x.target}
                    action
                    as="button"
                    type="button"
                    active={x.target === current}
                    aria-current={x.target === current}
                    onClick={() => setChosen(x.target)}
                    className="d-flex align-items-center gap-2"
                  >
                    {x.previewUrl ? (
                      <img src={x.previewUrl} alt="" className="pdf-crop-thumb" />
                    ) : (
                      <span className="pdf-crop-thumb d-flex align-items-center justify-content-center">
                        <i className="bi bi-image" aria-hidden="true" />
                      </span>
                    )}
                    <span className="small flex-grow-1 text-break">
                      <span className="fw-semibold d-block">{x.label}</span>
                      <code>{x.target}</code>
                    </span>
                    <i
                      className={`bi ${x.previewUrl ? "bi-check-circle-fill text-success" : "bi-exclamation-circle text-warning"}`}
                      aria-label={x.previewUrl ? t("pdfCrop.hasImage") : t("pdfCrop.noImage")}
                    />
                  </ListGroup.Item>
                ))}
              </ListGroup>
              </div>
            </>
          ) : (
            <Alert variant="info" className="small py-2">{t("pdfCrop.noTargets")}</Alert>
          )}
          <Button variant={missing === 0 && targets.length > 0 ? "success" : "outline-secondary"} className="w-100" onClick={onClose}>
            {t("pdfCrop.finish")}
          </Button>
        </aside>
      </Modal.Body>
    </Modal>
  );
}
