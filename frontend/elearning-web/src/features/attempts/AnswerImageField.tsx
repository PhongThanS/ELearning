import { useState, type ChangeEvent, type DragEvent } from "react";
import { Button, Spinner } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { AnswerImageZoom } from "../../components/common/AnswerImageGallery";
import type { AnswerImage } from "../../types/api";
import { MAX_IMAGES_PER_ANSWER } from "../../utils/answerImage";
import type { AnswerImages } from "./useAnswerImages";

/** Khối "Đính kèm ảnh bài làm" của câu tự luận khi làm bài (D-80), theo file thiết kế cổng học viên. */
export function AnswerImageField({ questionId, images, uploads }: { questionId: string; images: AnswerImage[]; uploads: AnswerImages }) {
  const { t } = useTranslation();
  const [dragging, setDragging] = useState(false);
  const [zoomed, setZoomed] = useState<{ url: string; order: number } | null>(null);
  const pending = uploads.pending.filter((p) => p.questionId === questionId);
  const total = images.length + pending.length;
  const full = total >= MAX_IMAGES_PER_ANSWER;

  const pick = (e: ChangeEvent<HTMLInputElement>) => {
    uploads.add(questionId, [...(e.target.files ?? [])], total);
    // Cho phép chọn lại đúng file vừa chọn
    e.target.value = "";
  };
  const drop = (e: DragEvent) => {
    e.preventDefault();
    setDragging(false);
    uploads.add(questionId, [...e.dataTransfer.files], total);
  };

  return (
    <section aria-label={t("answerImages.title")}>
      <div
        className={`answer-upload${dragging ? " is-dragging" : ""}`}
        onDragOver={(e) => {
          e.preventDefault();
          setDragging(true);
        }}
        onDragLeave={() => setDragging(false)}
        onDrop={drop}
      >
        <i className="bi bi-camera answer-upload-icon" aria-hidden="true" />
        <div className="answer-upload-title">{t("answerImages.title")}</div>
        <p className="answer-upload-text">{t("answerImages.hint")}</p>
        <div className="answer-upload-actions">
          <label className={`btn btn-primary${full ? " disabled" : ""}`}>
            <i className="bi bi-camera me-1" aria-hidden="true" />
            {t("answerImages.takePhoto")}
            <input type="file" className="visually-hidden" accept="image/*" capture="environment" disabled={full} onChange={pick} />
          </label>
          <label className={`btn btn-outline-primary${full ? " disabled" : ""}`}>
            <i className="bi bi-image me-1" aria-hidden="true" />
            {t("answerImages.chooseFiles")}
            <input type="file" className="visually-hidden" accept="image/jpeg,image/png,image/heic,image/heif,.heic,.heif" multiple disabled={full} onChange={pick} />
          </label>
        </div>
      </div>

      {uploads.notice?.questionId === questionId && (
        <div className="small text-danger mt-2" role="alert">
          {uploads.notice.text}
        </div>
      )}

      {total > 0 && (
        <div className="answer-images">
          {images.map((image, index) => (
            <figure key={image.id} className="answer-image">
              <button type="button" className="answer-image-open" aria-label={t("answerImages.zoom", { page: image.order })} onClick={() => setZoomed(image)}>
                <img src={image.url} alt={t("answerImages.page", { page: image.order })} onError={() => void uploads.refreshUrls()} />
              </button>
              <button type="button" className="answer-image-remove" aria-label={t("answerImages.remove", { page: image.order })} onClick={() => uploads.remove(questionId, image.id)}>
                <i className="bi bi-x-lg" aria-hidden="true" />
              </button>
              <figcaption>
                <span>
                  {t("answerImages.page", { page: image.order })} · {Math.max(1, Math.round(image.sizeBytes / 1024))} KB
                </span>
                <span className="answer-image-move text-nowrap">
                  <button type="button" title={t("answerImages.moveUp")} aria-label={`${t("answerImages.moveUp")}: ${t("answerImages.page", { page: image.order })}`} disabled={index === 0} onClick={() => uploads.move(questionId, images, index, -1)}>
                    ◀
                  </button>
                  <button type="button" title={t("answerImages.moveDown")} aria-label={`${t("answerImages.moveDown")}: ${t("answerImages.page", { page: image.order })}`} disabled={index === images.length - 1} onClick={() => uploads.move(questionId, images, index, 1)}>
                    ▶
                  </button>
                </span>
              </figcaption>
            </figure>
          ))}
          {pending.map((image) => (
            <figure key={image.key} className={`answer-image is-${image.status}`}>
              {image.previewUrl ? (
                <img src={image.previewUrl} alt="" />
              ) : (
                <div className="answer-image-blank" aria-hidden="true">
                  <i className="bi bi-image" />
                </div>
              )}
              {image.status === "failed" && (
                <button type="button" className="answer-image-remove" aria-label={t("answerImages.discard")} onClick={() => uploads.discard(image.key)}>
                  <i className="bi bi-x-lg" aria-hidden="true" />
                </button>
              )}
              <figcaption>
                {image.status === "uploading" ? (
                  <span role="status">
                    <Spinner size="sm" animation="border" className="me-1" />
                    {t("answerImages.uploading")}
                  </span>
                ) : (
                  <span className="text-danger">
                    <strong>{t("answerImages.notUploaded")}</strong>
                    <span className="d-block">{image.error}</span>
                    <Button size="sm" variant="outline-danger" className="mt-1 py-0" onClick={() => uploads.retry(image)}>
                      {t("answerImages.retry")}
                    </Button>
                  </span>
                )}
              </figcaption>
            </figure>
          ))}
        </div>
      )}

      <div className="answer-upload-info">
        <span>{t("answerImages.count", { count: images.length, max: MAX_IMAGES_PER_ANSWER })}</span>
        <span>{t("answerImages.tip")}</span>
      </div>
      <AnswerImageZoom image={zoomed} onHide={() => setZoomed(null)} />
    </section>
  );
}
