import { useTranslation } from "react-i18next";
import { Link } from "react-router";
import { useQuery } from "@tanstack/react-query";
import { liveRoomsApi } from "../../services/api";
import "./liveRoom.css";

/** Nút vào phòng học Zoom của từng lớp ở trang Thông tin của học viên (D-109). Không có phòng nào thì không hiện gì. */
export function MyLiveRooms() {
  const { t } = useTranslation();
  const { data } = useQuery({ queryKey: ["my-live-rooms"], queryFn: liveRoomsApi.mine });
  if (!data || data.length === 0) {
    return null;
  }
  return (
    <div className="live-links">
      <span>
        <i className="bi bi-camera-video me-2" aria-hidden="true" />
        {t("liveRoom.name")}
      </span>
      {data.map((room) => (
        <Link key={room.classroomId} to={`/student/live/${room.classroomId}`} className="btn btn-primary">
          {t("liveRoom.enterClass", { name: room.classroomName })}
        </Link>
      ))}
    </div>
  );
}
