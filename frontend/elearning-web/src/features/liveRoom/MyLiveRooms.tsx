import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { useQuery } from "@tanstack/react-query";
import { liveRoomsApi } from "../../services/api";
import "./liveRoom.css";

/**
 * Nút vào phòng học Zoom ở trang Thông tin của học viên (D-109): chỉ của lớp đang chọn ở đầu trang, để không vào nhầm lớp
 * (người dùng yêu cầu ngày 30/12/2026). Không lớp nào của học viên có phòng thì không hiện gì.
 */
export function MyLiveRooms({ classId, className }: { classId: string; className: string }) {
  const { t } = useTranslation();
  const { data } = useQuery({ queryKey: ["my-live-rooms"], queryFn: liveRoomsApi.mine });
  if (!data || data.length === 0) {
    return null;
  }
  const current = data.find((room) => room.classroomId === classId);
  return (
    <div className="live-links">
      <span>
        <i className="bi bi-camera-video me-2" aria-hidden="true" />
        {t("liveRoom.name")}
      </span>
      {current ? (
        <Link to={`/student/live/${current.classroomId}`} className="btn btn-primary">
          {t("liveRoom.enterClass", { name: current.classroomName })}
        </Link>
      ) : (
        <em>{t("liveRoom.classHasNoRoom", { name: className })}</em>
      )}
    </div>
  );
}
