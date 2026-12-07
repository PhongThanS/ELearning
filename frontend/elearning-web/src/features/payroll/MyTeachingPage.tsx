import { useState } from "react";
import { Alert, Card, Col, Nav, Row, Table } from "react-bootstrap";
import { useQuery } from "@tanstack/react-query";
import { payrollApi, timetableApi } from "../../services/api";
import { PageHeader } from "../../components/common/DataTable";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { toApiError } from "../../services/apiClient";
import { currentYearMonth, displayCell, formatShifts, formatVnd, mondayOf, weekdayShort, type YearMonth } from "./payrollShared";
import { MonthPicker, StatCard, TimetableGrid, WeekPicker } from "./PayrollWidgets";
import { PayslipBreakdown } from "./PayrollPage";

/** Giáo viên / trợ giảng xem phiếu lương tháng và lịch dạy của chính mình (D-57). */
export function MyTeachingPage() {
  const [tab, setTab] = useState<"payslip" | "timetable">("payslip");
  return (
    <>
      <PageHeader title="Lịch dạy & lương của tôi" />
      <Nav variant="tabs" activeKey={tab} onSelect={(k) => setTab(k === "timetable" ? "timetable" : "payslip")} className="mb-3">
        <Nav.Item>
          <Nav.Link eventKey="payslip">
            <i className="bi bi-receipt me-1" aria-hidden="true" />
            Phiếu lương
          </Nav.Link>
        </Nav.Item>
        <Nav.Item>
          <Nav.Link eventKey="timetable">
            <i className="bi bi-calendar3-week me-1" aria-hidden="true" />
            Lịch dạy
          </Nav.Link>
        </Nav.Item>
      </Nav>
      {tab === "payslip" ? <MyPayslip /> : <MyTimetable />}
    </>
  );
}

function MyPayslip() {
  const [ym, setYm] = useState<YearMonth>(currentYearMonth);
  const query = useQuery({ queryKey: ["my-payslip", ym.year, ym.month], queryFn: () => payrollApi.mine(ym.year, ym.month), retry: false });

  if (query.error && toApiError(query.error).status === 403) {
    return <Alert variant="info">Tài khoản của bạn chưa có vai trò Giáo viên / Trợ giảng nên chưa có bảng lương.</Alert>;
  }

  const p = query.data?.payslip;
  return (
    <>
      <div className="d-flex justify-content-end mb-3">
        <MonthPicker value={ym} onChange={setYm} />
      </div>
      {query.error ? (
        <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />
      ) : !query.data || !p ? (
        <Loading />
      ) : (
        <>
          <Row xs={1} sm={3} className="g-3 mb-3">
            <Col>
              <StatCard icon="bi-journal-check" label="Ca chính (THCS + THPT)" value={formatShifts(p.thcsShifts + p.thptShifts)} sub={`Dạy thay: ${formatShifts(p.substituteShifts)}`} />
            </Col>
            <Col>
              <StatCard icon="bi-graph-up-arrow" label="Ca tăng cường" value={formatShifts(p.tcShifts)} sub={`Nghỉ phép: ${p.leaveDays} ngày`} />
            </Col>
            <Col>
              <StatCard icon="bi-cash-stack" highlight label="Thực lĩnh dự kiến" value={formatVnd(p.total)} />
            </Col>
          </Row>
          <Row className="g-3">
            <Col lg={6}>
              <Card className="border-0 shadow-sm h-100">
                <Card.Body>
                  <h2 className="h6 mb-3">Bảng lương tháng {ym.month}/{ym.year}</h2>
                  <PayslipBreakdown p={p} />
                  {p.note && <div className="small text-secondary mt-2">Ghi chú: {p.note}</div>}
                </Card.Body>
              </Card>
            </Col>
            <Col lg={6}>
              <Card className="border-0 shadow-sm h-100">
                <Card.Body>
                  <h2 className="h6 mb-3">Các ngày có ca dạy</h2>
                  {query.data.days.length === 0 ? (
                    <div className="text-secondary small">Tháng này chưa có ngày nào được chấm công.</div>
                  ) : (
                    <Table size="sm" bordered className="mb-0 small">
                      <thead className="table-light">
                        <tr>
                          <th>Ngày</th>
                          <th className="text-center">THCS</th>
                          <th className="text-center">THPT</th>
                          <th className="text-center">Tăng cường</th>
                        </tr>
                      </thead>
                      <tbody>
                        {query.data.days.map((d) => (
                          <tr key={d.date}>
                            <td>
                              {weekdayShort(d.date)}, {d.date.slice(8)}/{d.date.slice(5, 7)}
                            </td>
                            <td className="text-center">{d.thcs ? displayCell(d.thcs) : ""}</td>
                            <td className="text-center">{d.thpt ? displayCell(d.thpt) : ""}</td>
                            <td className="text-center">{d.tc ? displayCell(d.tc) : ""}</td>
                          </tr>
                        ))}
                      </tbody>
                    </Table>
                  )}
                </Card.Body>
              </Card>
            </Col>
          </Row>
        </>
      )}
    </>
  );
}

function MyTimetable() {
  const [week, setWeek] = useState(() => mondayOf(new Date()));
  const query = useQuery({ queryKey: ["my-timetable", week], queryFn: () => timetableApi.mine(week), placeholderData: (prev) => prev });
  if (query.error) return <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />;
  if (!query.data) return <Loading />;
  return (
    <>
      <div className="d-flex flex-wrap align-items-center gap-2 mb-2">
        <WeekPicker value={week} onChange={setWeek} />
        <span className="small text-secondary">Các ca bạn đứng lớp hoặc trợ giảng trong tuần.</span>
      </div>
      <TimetableGrid
        shifts={query.data.shifts}
        slots={query.data.slots}
        level={null}
        viewBy="shift"
        weekStart={week}
        days={[...new Set([...query.data.layout.days, ...query.data.slots.map((s) => s.dayOfWeek)])]}
      />
    </>
  );
}
