import { useState } from "react";
import { Modal } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import type { AnswerImage } from "../../types/api";
import "./answerImages.css";

/** Ảnh bài làm câu tự luận (D-80), bấm để phóng to. URL có hạn 1–2 giờ: hết hạn thì báo tải lại trang. */
export function AnswerImageGallery({ images }: { images: AnswerImage[] | null | undefined }) {
  const { t } = useTranslation();
  const [zoomed, setZoomed] = useState<AnswerImage | null>(null);
  const [broken, setBroken] = useState(false);
  if (!images?.length) {
    return null;
  }
  return (
    <>
      <div className="answer-images">
        {images.map((image) => (
          <figure key={image.id} className="answer-image">
            <button type="button" className="answer-image-open" onClick={() => setZoomed(image)} aria-label={t("answerImages.zoom", { page: image.order })}>
              <img src={image.url} alt={t("answerImages.page", { page: image.order })} loading="lazy" onError={() => setBroken(true)} />
            </button>
            <figcaption>{t("answerImages.page", { page: image.order })}</figcaption>
          </figure>
        ))}
      </div>
      {broken && <p className="small text-danger mt-1 mb-0">{t("answerImages.linkExpired")}</p>}
      <AnswerImageZoom image={zoomed} onHide={() => setZoomed(null)} />
    </>
  );
}

export function AnswerImageZoom({ image, onHide }: { image: Pick<AnswerImage, "url" | "order"> | null; onHide: () => void }) {
  const { t } = useTranslation();
  return (
    <Modal show={image !== null} onHide={onHide} size="xl" centered>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h6">
          {image && t("answerImages.page", { page: image.order })}
        </Modal.Title>
      </Modal.Header>
      <Modal.Body className="answer-image-zoom">{image && <img src={image.url} alt={t("answerImages.page", { page: image.order })} />}</Modal.Body>
    </Modal>
  );
}
