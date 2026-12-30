import { useState } from "react";
import { Alert, Button, Form, Modal, Spinner } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useToast } from "../../components/common/toast";
import { liveRoomsApi } from "../../services/api";
import { describeError } from "../../utils/errors";
import type { LiveRoom } from "../../types/api";

/** Đặt hoặc gỡ phòng Zoom cố định của lớp (D-109). */
export function ZoomRoomModal({ room, onHide }: { room: LiveRoom; onHide: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [link, setLink] = useState(room.joinUrl ?? "");
  const [passcode, setPasscode] = useState(room.passcode ?? "");
  const done = (saved: LiveRoom) => {
    queryClient.setQueryData(["live-room", room.classroomId], saved);
    toast.success(t("common.saved"));
    onHide();
  };
  const save = useMutation({ mutationFn: () => liveRoomsApi.set(room.classroomId, { link: link.trim(), passcode: linkHasPasscode ? "" : passcode.trim() }), onSuccess: done });
  const remove = useMutation({ mutationFn: () => liveRoomsApi.remove(room.classroomId), onSuccess: done });
  // Link mời đầy đủ đã kèm mật mã (pwd=…): không hỏi lại, tránh gõ sai hoặc trình duyệt tự điền
  const linkHasPasscode = /[?&]pwd=[^&\s]+/.test(link);
  const pending = save.isPending || remove.isPending;
  const error = save.error ?? remove.error;

  return (
    <Modal show onHide={() => !pending && onHide()} centered>
      <Form
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        <Modal.Header closeButton={!pending}>
          <Modal.Title as="h2" className="h5">{t("liveRoom.settingsTitle", { name: room.classroomName })}</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          {error && <Alert variant="danger">{describeError(error)}</Alert>}
          <Form.Group className="mb-3" controlId="zoom-link">
            <Form.Label>{t("liveRoom.link")}</Form.Label>
            <Form.Control value={link} onChange={(e) => setLink(e.target.value)} placeholder="https://zoom.us/j/12345678901?pwd=…" autoComplete="off" autoFocus />
            <Form.Text>{t("liveRoom.linkHint")}</Form.Text>
          </Form.Group>
          {linkHasPasscode ? (
            <div className="small text-success">
              <i className="bi bi-check-circle me-1" aria-hidden="true" />
              {t("liveRoom.passcodeInLink")}
            </div>
          ) : (
            <Form.Group controlId="zoom-passcode">
              <Form.Label>{t("liveRoom.passcode")}</Form.Label>
              <Form.Control value={passcode} onChange={(e) => setPasscode(e.target.value)} maxLength={32} autoComplete="off" />
              <Form.Text>{t("liveRoom.passcodeHint")}</Form.Text>
            </Form.Group>
          )}
        </Modal.Body>
        <Modal.Footer>
          {room.hasRoom && (
            <Button variant="outline-danger" className="me-auto" disabled={pending} onClick={() => remove.mutate()}>
              {t("liveRoom.remove")}
            </Button>
          )}
          <Button variant="outline-secondary" onClick={onHide} disabled={pending}>{t("common.cancel")}</Button>
          <Button type="submit" disabled={pending || link.trim() === ""}>
            {pending && <Spinner size="sm" animation="border" className="me-2" />}
            {t("common.save")}
          </Button>
        </Modal.Footer>
      </Form>
    </Modal>
  );
}
