import { useState } from "react";
import { Card } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useQuery } from "@tanstack/react-query";
import { studentApi } from "../../services/api";
import { Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useAuth } from "../auth/useAuth";
import { vnDate } from "./attendanceLogic";
import { CategoryScoreCard } from "../attempts/CategoryScoreCard";
import { ExamScoreTable, MonthScoreSummary, StudyDiary } from "../student/StudentPortal";
import { monthLabel, recentMonths } from "../student/studentPortalLogic";
import { MyLiveRooms } from "../liveRoom/MyLiveRooms";

/** Số tháng chọn được ở đầu trang. */
const MONTHS = 24;

/** Trang mặc định của học sinh: điểm danh + điểm BTVN theo tháng của chính mình (giống cửa sổ lịch sử bên giáo viên). */
export function StudentAttendancePage() {
  const { t } = useTranslation();
  const { user } = useAuth();
  const classes = useQuery({
    queryKey: ["student-classes"],
    queryFn: studentApi.classes,
  });
  const [picked, setPicked] = useState("");
  const current = vnDate().slice(0, 7);
  const [month, setMonth] = useState(current);
  const items = classes.data ?? [];
  const classId = picked || items[0]?.id || "";

  const history = useQuery({
    queryKey: ["student-attendance", classId, month],
    queryFn: () => studentApi.attendance(classId, month),
    enabled: classId !== "",
  });

  return (
    <>
      {/* Tháng, lớp và học sinh ở đầu trang như file thiết kế (D-75): áp cho thẻ Điểm tháng, nhật ký và bảng điểm theo đề */}
      <div className="sp-ph">
        <h1>
          <i className="bi bi-people" aria-hidden="true" />
          {t("studentPortal.info")}
        </h1>
        <div className="sp-filters">
          <label className="sp-chip">
            <i className="bi bi-calendar3" aria-hidden="true" />
            <select aria-label={t("studentPortal.monthFilter")} value={month} onChange={(e) => setMonth(e.target.value)}>
              {recentMonths(current, MONTHS).map((m) => (
                <option key={m} value={m}>{monthLabel(m)}</option>
              ))}
            </select>
          </label>
          {items.length > 0 && (
            <label className="sp-chip">
              <i className="bi bi-tag" aria-hidden="true" />
              <span>{t("studentPortal.classLabel")}</span>
              {items.length > 1 ? (
                <select aria-label={t("studentPortal.classFilter")} value={classId} onChange={(e) => setPicked(e.target.value)}>
                  {items.map((c) => (
                    <option key={c.id} value={c.id}>{c.name}</option>
                  ))}
                </select>
              ) : (
                <b>{items[0]!.name}</b>
              )}
            </label>
          )}
          {user && (
            <div className="sp-chip">
              <span>{t("studentPortal.studentLabel")} <b>{user.fullName}</b> • {t("studentPortal.idLabel")} <b>{user.userName}</b></span>
            </div>
          )}
        </div>
      </div>
      <MyLiveRooms classId={classId} className={items.find((c) => c.id === classId)?.name ?? ""} />
      {classes.isLoading && <Loading />}
      {classes.error && <ErrorAlert error={classes.error} onRetry={() => void classes.refetch()} />}
      {classes.data && items.length === 0 && <Empty text="Bạn chưa được xếp vào lớp nào." />}
      {items.length > 0 && <MonthScoreSummary classId={classId} month={month} />}
      {items.length > 0 && (
        <>
          <h2 className="sp-sec">{t("studentPortal.activity")}</h2>
          <Card className="sp-panel">
            {history.isLoading && <Loading />}
            {history.error && <ErrorAlert error={history.error} onRetry={() => void history.refetch()} />}
            {history.data && <StudyDiary history={history.data} classId={classId} month={month} />}
          </Card>
        </>
      )}
      <ExamScoreTable month={month} />
      <CategoryScoreCard />
    </>
  );
}
