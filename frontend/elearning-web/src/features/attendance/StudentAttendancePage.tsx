import { useState } from "react";
import { Card, Form } from "react-bootstrap";
import { useQuery } from "@tanstack/react-query";
import { studentApi } from "../../services/api";
import { Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { PageHeader } from "../../components/common/DataTable";
import { vnDate } from "./attendanceLogic";
import { CategoryScoreCard } from "../attempts/CategoryScoreCard";
import { ExamScoreTable, MonthScoreSummary, StudyDiary } from "../student/StudentPortal";

/** Trang mặc định của học sinh: điểm danh + điểm BTVN theo tháng của chính mình (giống cửa sổ lịch sử bên giáo viên). */
export function StudentAttendancePage() {
  const classes = useQuery({
    queryKey: ["student-classes"],
    queryFn: studentApi.classes,
  });
  const [picked, setPicked] = useState("");
  const [month, setMonth] = useState(() => vnDate().slice(0, 7));
  const items = classes.data ?? [];
  const classId = picked || items[0]?.id || "";
  const validMonth = /^\d{4}-\d{2}$/.test(month);

  const history = useQuery({
    queryKey: ["student-attendance", classId, month],
    queryFn: () => studentApi.attendance(classId, month),
    enabled: classId !== "" && validMonth,
  });

  return (
    <>
      {/* Tháng và lớp ở đầu trang như file thiết kế (D-75): áp cho cả thẻ Điểm tháng, nhật ký và bảng điểm theo đề */}
      <PageHeader
        title="Thông tin"
        actions={
          items.length > 0 && (
            <div className="d-flex flex-wrap gap-3 align-items-center">
              {items.length > 1 ? (
                <div className="d-flex gap-2 align-items-center">
                  <Form.Label htmlFor="my-attendance-class" className="mb-0 small fw-semibold">
                    Lớp
                  </Form.Label>
                  <Form.Select id="my-attendance-class" size="sm" value={classId} onChange={(e) => setPicked(e.target.value)} style={{ width: 240 }}>
                    {items.map((c) => (
                      <option key={c.id} value={c.id}>
                        {c.name} ({c.code})
                      </option>
                    ))}
                  </Form.Select>
                </div>
              ) : (
                <span className="small text-secondary">{items[0]!.name}</span>
              )}
              <div className="d-flex gap-2 align-items-center">
                <Form.Label htmlFor="my-attendance-month" className="mb-0 small fw-semibold">
                  Tháng
                </Form.Label>
                <Form.Control id="my-attendance-month" type="month" size="sm" value={month} onChange={(e) => setMonth(e.target.value)} style={{ width: 170 }} />
              </div>
            </div>
          )
        }
      />
      {classes.isLoading && <Loading />}
      {classes.error && <ErrorAlert error={classes.error} onRetry={() => void classes.refetch()} />}
      {classes.data && items.length === 0 && <Empty text="Bạn chưa được xếp vào lớp nào." />}
      {items.length > 0 && validMonth && <MonthScoreSummary classId={classId} month={month} />}
      {items.length > 0 && (
        <Card>
          <Card.Body>
            {history.isLoading && <Loading />}
            {history.error && <ErrorAlert error={history.error} onRetry={() => void history.refetch()} />}
            {history.data && <StudyDiary history={history.data} classId={classId} month={month} />}
          </Card.Body>
        </Card>
      )}
      {validMonth && <ExamScoreTable month={month} />}
      <CategoryScoreCard />
    </>
  );
}
