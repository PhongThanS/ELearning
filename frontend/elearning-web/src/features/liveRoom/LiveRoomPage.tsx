import { useState } from "react";
import { Alert, Button, Card, Spinner } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { Link, useLocation, useParams } from "react-router";
import { useMutation, useQuery } from "@tanstack/react-query";
import type { TFunction } from "i18next";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import { liveRoomsApi } from "../../services/api";
import { describeError } from "../../utils/errors";
import type { LiveRoom } from "../../types/api";
import { ZoomFrame } from "./ZoomFrame";
import { ZoomRoomModal } from "./ZoomRoomModal";
import "./liveRoom.css";

/** Mã lỗi của Zoom hay gặp → câu tiếng Việt (https://developers.zoom.us/docs/meeting-sdk/web/error-codes/). */
const ZOOM_ERRORS: Record<string, string> = {
  LOAD: "liveRoom.errorLoad",
  3001: "liveRoom.errorNotExist",
  3004: "liveRoom.errorPasscode",
  3008: "liveRoom.errorNotStarted",
  3610: "liveRoom.errorNotExist",
  3704: "liveRoom.errorApp",
  3705: "liveRoom.errorExpired",
  // Không có trong tài liệu của Zoom; nguyên văn Zoom trả về là "Số cuộc họp không được tìm thấy"
  3707: "liveRoom.errorNotExist",
  3710: "liveRoom.errorApp",
  3712: "liveRoom.errorApp",
  4004: "liveRoom.errorEnded",
  4005: "liveRoom.errorFull",
  4006: "liveRoom.errorLocked",
  4011: "liveRoom.errorOtherAccount",
  4012: "liveRoom.errorOtherAccount",
  10000: "liveRoom.errorVersion",
};

export function zoomErrorText(t: TFunction, code: string | null): string {
  const known = code === null ? undefined : ZOOM_ERRORS[code];
  return known ? t(known) : t("liveRoom.errorOther", { code: code ?? "?" });
}

/** Phòng học Zoom của lớp, dùng chung cho học viên và giáo viên (D-109). */
export function LiveRoomPage() {
  const { t } = useTranslation();
  const { classId = "" } = useParams();
  const isAdmin = useLocation().pathname.startsWith("/admin");
  const [editing, setEditing] = useState(false);
  const [notice, setNotice] = useState<{ variant: "info" | "danger"; text: string } | null>(null);
  const query = useQuery({ queryKey: ["live-room", classId], queryFn: () => liveRoomsApi.get(classId) });
  const join = useMutation({ mutationFn: () => liveRoomsApi.join(classId), onMutate: () => setNotice(null), gcTime: 0 });
  const room = query.data;

  const close = (next: { variant: "info" | "danger"; text: string }) => {
    join.reset();
    setNotice(next);
  };

  return (
    <div className="live-page">
      <header className="live-head">
        <Link to={isAdmin ? "/admin/attendance" : "/student/attendance"} className="btn btn-sm btn-outline-light">
          <i className="bi bi-arrow-left me-1" aria-hidden="true" />
          {t("liveRoom.back")}
        </Link>
        <h1>{room ? t("liveRoom.title", { name: room.classroomName }) : t("liveRoom.name")}</h1>
        {room?.canManage && !join.data && (
          <Button size="sm" variant="outline-light" onClick={() => setEditing(true)}>
            <i className="bi bi-gear me-1" aria-hidden="true" />
            {t("liveRoom.settings")}
          </Button>
        )}
      </header>
      {join.data ? (
        <ZoomFrame
          room={join.data}
          onLeft={() => close({ variant: "info", text: t("liveRoom.left") })}
          onError={(code) => close({ variant: "danger", text: zoomErrorText(t, code) })}
        />
      ) : (
        <div className="live-lobby">
          {query.isLoading && <Loading />}
          {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
          {notice && <Alert variant={notice.variant}>{notice.text}</Alert>}
          {join.error && <Alert variant="danger">{describeError(join.error)}</Alert>}
          {room && <Lobby room={room} joining={join.isPending} onJoin={() => join.mutate()} onEdit={() => setEditing(true)} />}
        </div>
      )}
      {editing && room && <ZoomRoomModal room={room} onHide={() => setEditing(false)} />}
    </div>
  );
}

function Lobby({ room, joining, onJoin, onEdit }: { room: LiveRoom; joining: boolean; onJoin: () => void; onEdit: () => void }) {
  const { t } = useTranslation();
  const canConnect = useAuth().hasPermission(Permissions.RoleManage);
  if (!room.hasRoom || !room.joinUrl) {
    return (
      <Card body className="text-center">
        <p className="mb-3">{t(room.canManage ? "liveRoom.noRoomTeacher" : "liveRoom.noRoom")}</p>
        {room.canManage && <Button onClick={onEdit}>{t("liveRoom.addRoom")}</Button>}
      </Card>
    );
  }
  return (
    <Card body>
      {room.embedded ? (
        <>
          <p>{t("liveRoom.joinHint")}</p>
          <Button size="lg" className="w-100" onClick={onJoin} disabled={joining}>
            {joining ? <Spinner size="sm" animation="border" className="me-2" /> : <i className="bi bi-camera-video me-2" aria-hidden="true" />}
            {t("liveRoom.join")}
          </Button>
        </>
      ) : (
        <Alert variant={room.canManage ? "warning" : "info"}>
          {t(room.canManage ? "liveRoom.notConfiguredTeacher" : "liveRoom.notConfigured")}
          {canConnect && (
            <Link to="/admin/zoom-settings" className="alert-link d-block mt-2">
              {t("liveRoom.connect")}
            </Link>
          )}
        </Alert>
      )}
      <a className={`btn w-100 mt-2 ${room.embedded ? "btn-outline-secondary" : "btn-primary btn-lg"}`} href={room.joinUrl} target="_blank" rel="noopener noreferrer">
        <i className="bi bi-box-arrow-up-right me-2" aria-hidden="true" />
        {t("liveRoom.openApp")}
      </a>
      {room.canManage && (
        <div className="border-top mt-3 pt-3">
          <a className="btn btn-success w-100" href={`https://zoom.us/s/${room.meetingNumber}`} target="_blank" rel="noopener noreferrer">
            <i className="bi bi-play-circle me-2" aria-hidden="true" />
            {t("liveRoom.start")}
          </a>
          <div className="small text-secondary mt-2">{t("liveRoom.startHint")}</div>
        </div>
      )}
    </Card>
  );
}
