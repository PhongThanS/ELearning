import { useMemo, useState } from "react";
import { Alert, Button, Card, Col, Form, Modal, Nav, Row, Table } from "react-bootstrap";
import { Link, useNavigate, useParams, useSearchParams } from "react-router";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { attendanceApi, classesApi, usersApi, type ClassroomInput } from "../../services/api";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { describeError } from "../../utils/errors";
import { ActiveBadge, DataTable, PageHeader, SearchBox, type Column } from "../../components/common/DataTable";
import { NameCell, RowActions, StatusSwitch } from "../../components/common/TableCells";
import { SearchableSelect } from "../../components/common/SearchableSelect";
import { useListQuery } from "../../hooks/useListQuery";
import { formatDateRange, formatDateTime } from "../../utils/format";
import { Permissions, StudentRole } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import type { Classroom, ClassroomStudent } from "../../types/api";
import { StudentHistoryModal } from "../attendance/StudentHistoryModal";
import { StudentProgressPanel } from "./StudentProgressPanel";
import { ClassScoreReportModal } from "./ClassScoreReportModal";
import { HomeworkReportModal } from "./HomeworkReportModal";
import { ClassGradebook } from "./ClassGradebook";
import { ClassEditModal } from "./ClassEditModal";

interface ClassForm {
  code: string;
  name: string;
  schoolYear: string;
  startDate: string;
  endDate: string;
  description: string;
  homeroomTeacherId: string;
}

const emptyForm: ClassForm = { code: "", name: "", schoolYear: "", startDate: "", endDate: "", description: "", homeroomTeacherId: "" };

function toInput(form: ClassForm): ClassroomInput {
  const orNull = (v: string) => (v.trim() === "" ? null : v.trim());
  return {
    name: form.name,
    schoolYear: orNull(form.schoolYear),
    startDate: orNull(form.startDate),
    endDate: orNull(form.endDate),
    description: orNull(form.description),
    homeroomTeacherId: orNull(form.homeroomTeacherId),
  };
}

/** Form tạo / sửa lớp. Khi sửa, mã lớp không đổi được. */
function ClassFormModal({
  initial,
  editing,
  error,
  pending,
  onHide,
  onSubmit,
}: {
  initial: ClassForm | null;
  editing: boolean;
  error: unknown;
  pending: boolean;
  onHide: () => void;
  onSubmit: (form: ClassForm) => void;
}) {
  const { t } = useTranslation();
  const [form, setForm] = useState<ClassForm>(initial ?? emptyForm);
  const teachersQuery = useQuery({
    queryKey: ["users", "teachers-list"],
    queryFn: () => usersApi.list({ roleCode: "TEACHER", pageSize: 100, isActive: true }),
    staleTime: 5 * 60 * 1000,
  });

  const teacherOptions = useMemo(() => {
    return (
      teachersQuery.data?.items.map((u) => ({
        value: u.id,
        label: u.fullName,
        code: u.userName,
        sublabel: u.email ?? undefined,
      })) ?? []
    );
  }, [teachersQuery.data]);

  const field = (name: keyof ClassForm) => ({
    value: form[name],
    onChange: (e: React.ChangeEvent<HTMLInputElement | HTMLTextAreaElement>) => setForm({ ...form, [name]: e.target.value }),
  });

  return (
    <Modal show={!!initial} onHide={onHide} centered>
      <Form
        onSubmit={(e) => {
          e.preventDefault();
          onSubmit(form);
        }}
      >
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">{editing ? t("classes.edit") : t("classes.create")}</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          {error != null && <Alert variant="danger">{describeError(error)}</Alert>}
          <Row className="g-3">
            <Col sm={5}>
              <Form.Group controlId="class-code">
                <Form.Label>{t("common.code")} *</Form.Label>
                <Form.Control {...field("code")} required disabled={editing} maxLength={50} placeholder="10A1" />
              </Form.Group>
            </Col>
            <Col sm={7}>
              <Form.Group controlId="class-name">
                <Form.Label>{t("common.name")} *</Form.Label>
                <Form.Control {...field("name")} required maxLength={200} />
              </Form.Group>
            </Col>
            <Col sm={4}>
              <Form.Group controlId="class-year">
                <Form.Label>{t("classes.schoolYear")}</Form.Label>
                <Form.Control {...field("schoolYear")} maxLength={20} placeholder="2026-2027" />
              </Form.Group>
            </Col>
            <Col sm={4}>
              <Form.Group controlId="class-start">
                <Form.Label>{t("classes.startDate")}</Form.Label>
                <Form.Control type="date" {...field("startDate")} />
              </Form.Group>
            </Col>
            <Col sm={4}>
              <Form.Group controlId="class-end">
                <Form.Label>{t("classes.endDate")}</Form.Label>
                <Form.Control type="date" {...field("endDate")} min={form.startDate || undefined} />
              </Form.Group>
            </Col>
            <Col xs={12}>
              <Form.Group controlId="class-teacher">
                <Form.Label>Giáo viên chủ nhiệm</Form.Label>
                <SearchableSelect
                  id="class-teacher"
                  value={form.homeroomTeacherId}
                  onChange={(val) => setForm({ ...form, homeroomTeacherId: val })}
                  options={teacherOptions}
                  emptyLabel="-- Chưa phân công --"
                  emptyValue=""
                  placeholder="Chọn hoặc tìm theo mã, họ tên giáo viên..."
                  searchPlaceholder="Nhập mã GV hoặc họ tên..."
                />
              </Form.Group>
            </Col>
            <Col xs={12}>
              <Form.Group controlId="class-description">
                <Form.Label>{t("common.description")}</Form.Label>
                <Form.Control as="textarea" rows={3} {...field("description")} maxLength={1000} />
              </Form.Group>
            </Col>
          </Row>
        </Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" onClick={onHide}>{t("common.cancel")}</Button>
          <Button type="submit" disabled={pending}>{editing ? t("common.save") : t("common.create")}</Button>
        </Modal.Footer>
      </Form>
    </Modal>
  );
}

// ======================= Lớp học: bảng điểm theo tháng / danh sách lớp =======================

/**
 * Trang Lớp học (D-74, theo file thiết kế): người điểm danh được thấy bảng điểm theo tháng của lớp chọn ở thanh trên;
 * "Chỉnh sửa" mở popup đổi tên / tạo / xóa lớp (AC-118), từ đó sang danh sách lớp đầy đủ. Không có quyền điểm danh thì chỉ có danh sách lớp.
 */
export function ClassesPage() {
  const { hasPermission } = useAuth();
  const [params, setParams] = useSearchParams();
  const canGrade = hasPermission(Permissions.AttendanceTake);
  if (!canGrade || params.get("view") === "list") {
    return <ClassListView onGradebook={canGrade ? () => setParams({}) : undefined} />;
  }
  return (
    <GradebookView
      classId={params.get("class")}
      onSelect={(id) => setParams({ class: id }, { replace: true })}
      onManage={() => setParams({ view: "list" })}
    />
  );
}

function GradebookView({ classId, onSelect, onManage }: { classId: string | null; onSelect: (id: string) => void; onManage: () => void }) {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const [editing, setEditing] = useState(false);
  const classes = useQuery({ queryKey: ["attendance-classes"], queryFn: attendanceApi.classes });
  const active = (classes.data ?? []).filter((c) => c.isActive);
  const selected = active.find((c) => c.id === classId) ?? active[0];
  return (
    <>
      <div className="cl-top">
        <span className="lbl">Lớp</span>
        <div className="cls d-flex flex-wrap" role="group" aria-label="Chọn lớp">
          {active.map((c) => (
            <Button
              key={c.id}
              size="sm"
              variant={c.id === selected?.id ? "dark" : "light"}
              className="fw-bold"
              title={`${c.code} · ${c.studentCount} HS`}
              aria-pressed={c.id === selected?.id}
              onClick={() => onSelect(c.id)}
            >
              {c.name}
            </Button>
          ))}
        </div>
        {hasPermission(Permissions.ClassManage) ? (
          <Button size="sm" className="flex-shrink-0" onClick={() => setEditing(true)}>
            <i className="bi bi-pencil-square me-1" aria-hidden="true" />
            {t("classEdit.open")}
          </Button>
        ) : (
          hasPermission(Permissions.ClassView) && (
            <Button size="sm" variant="outline-secondary" className="flex-shrink-0" onClick={onManage}>
              {t("classEdit.allClasses")}
            </Button>
          )
        )}
      </div>
      {classes.error && <ErrorAlert error={classes.error} onRetry={() => void classes.refetch()} />}
      {classes.isLoading && <Loading />}
      {classes.data && !selected && <Alert variant="info">Chưa có lớp đang hoạt động nào bạn được điểm danh.</Alert>}
      {selected && <ClassGradebook key={selected.id} classId={selected.id} />}
      {editing && <ClassEditModal onHide={() => setEditing(false)} onAllClasses={onManage} />}
    </>
  );
}

function ClassListView({ onGradebook }: { onGradebook?: () => void }) {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const queryClient = useQueryClient();
  const list = useListQuery({ sortBy: "code", sortDir: "asc" });
  const query = useQuery({ queryKey: ["classes", list.params], queryFn: () => classesApi.list(list.params) });
  const [scoreClass, setScoreClass] = useState<Classroom | null>(null);
  const [homeworkClass, setHomeworkClass] = useState<Classroom | null>(null);
  const canTakeAttendance = hasPermission(Permissions.AttendanceTake);
  const [creating, setCreating] = useState(false);
  const create = useMutation({
    mutationFn: (form: ClassForm) => classesApi.create({ code: form.code.trim(), ...toInput(form) }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["classes"] });
      setCreating(false);
    },
  });

  const canManage = hasPermission(Permissions.ClassManage);
  const toast = useToast();
  const toggle = useMutation({
    mutationFn: (c: Classroom) => classesApi.setStatus(c.id, !c.isActive),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ["classes"] }),
    onError: (e) => toast.error(e),
  });

  const columns: Column<Classroom>[] = [
    {
      // Tên lớp (bấm để mở) + mã bên dưới; màn hẹp kèm năm học
      key: "name",
      header: "Lớp",
      sortKey: "code",
      className: "cell-min-10",
      render: (c) => (
        <NameCell
          to={`/admin/classes/${c.id}`}
          name={c.name}
          code={c.code}
          separator={false}
          meta={c.schoolYear && <span className="d-xxl-none"> · {c.schoolYear}</span>}
        />
      ),
    },
    {
      key: "teacher",
      header: <span title="Giáo viên chủ nhiệm">Chủ nhiệm</span>,
      className: "cell-min-8",
      render: (c) =>
        c.homeroomTeacherName ? (
          <div>
            {c.homeroomTeacherName}
            {c.homeroomTeacherEmail && <div className="small text-secondary">{c.homeroomTeacherEmail}</div>}
          </div>
        ) : (
          <span className="text-secondary small">Chưa phân công</span>
        ),
    },
    { key: "schoolYear", header: t("classes.schoolYear"), sortKey: "schoolYear", className: "text-nowrap d-none d-xxl-table-cell", render: (c) => c.schoolYear ?? "—" },
    { key: "period", header: t("classes.period"), className: "small", render: (c) => formatDateRange(c.startDate, c.endDate) },
    { key: "students", header: t("classes.students"), className: "text-center", render: (c) => c.studentCount },
    { key: "exams", header: t("classes.exams"), className: "text-center", render: (c) => c.examCount },
    {
      key: "status",
      header: t("common.status"),
      className: "text-nowrap",
      render: (c) => (
        <StatusSwitch
          active={c.isActive}
          label={`lớp ${c.name}`}
          disabled={toggle.isPending && toggle.variables?.id === c.id}
          onToggle={canManage ? () => toggle.mutate(c) : undefined}
        />
      ),
    },
    {
      key: "report",
      header: <span className="visually-hidden">Báo cáo</span>,
      className: "text-end text-nowrap",
      render: (c) => (
        <div className="d-inline-flex gap-1">
          <Button size="sm" variant="outline-primary" onClick={() => setScoreClass(c)} title={`Báo cáo điểm trung bình lớp ${c.name}`}>
            <i className="bi bi-bar-chart-line me-1" aria-hidden="true" />
            Điểm TB
          </Button>
          {canTakeAttendance && (
            <Button size="sm" variant="outline-success" onClick={() => setHomeworkClass(c)} title={`Báo cáo bài tập về nhà lớp ${c.name}`}>
              <i className="bi bi-journal-check me-1" aria-hidden="true" />
              BTVN
            </Button>
          )}
        </div>
      ),
    },
  ];

  return (
    <>
      <PageHeader
        title={t("nav.classes")}
        actions={
          <>
            {onGradebook && (
              <Button variant="outline-primary" onClick={onGradebook}>
                <i className="bi bi-table me-1" aria-hidden="true" />
                Bảng điểm
              </Button>
            )}
            {hasPermission(Permissions.ClassManage) && <Button onClick={() => { create.reset(); setCreating(true); }}>{t("common.create")}</Button>}
          </>
        }
      />
      <Row className="g-2 mb-3">
        <Col md={5}>
          <SearchBox value={list.state.keyword ?? ""} onSearch={(keyword) => list.setFilter({ keyword })} placeholder="Tìm theo mã hoặc tên lớp..." />
        </Col>
        <Col md={3}>
          <Form.Select
            aria-label={t("common.status")}
            value={list.state.isActive === undefined ? "" : String(list.state.isActive)}
            onChange={(e) => list.setFilter({ isActive: e.target.value === "" ? undefined : e.target.value === "true" })}
          >
            <option value="">{t("classes.allStatuses")}</option>
            <option value="true">{t("common.active")}</option>
            <option value="false">{t("common.inactive")}</option>
          </Form.Select>
        </Col>
      </Row>
      <DataTable data={query.data} columns={columns} rowKey={(c) => c.id} isLoading={query.isLoading} error={query.error} sort={list.state} onSort={list.toggleSort} onPage={list.setPage} />
      {creating && (
        <ClassFormModal initial={emptyForm} editing={false} error={create.error} pending={create.isPending} onHide={() => setCreating(false)} onSubmit={(f) => create.mutate(f)} />
      )}
      {scoreClass && <ClassScoreReportModal classroomId={scoreClass.id} classroomName={scoreClass.name} onHide={() => setScoreClass(null)} />}
      {homeworkClass && <HomeworkReportModal classroomId={homeworkClass.id} classroomName={homeworkClass.name} onHide={() => setHomeworkClass(null)} />}
    </>
  );
}

// ======================= Chi tiết lớp =======================

export function ClassDetailPage() {
  const { t } = useTranslation();
  const { id = "" } = useParams();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const canManage = hasPermission(Permissions.ClassManage);
  const classroom = useQuery({ queryKey: ["class", id], queryFn: () => classesApi.get(id) });
  const list = useListQuery();
  const students = useQuery({ queryKey: ["class-students", id, list.params], queryFn: () => classesApi.students(id, list.params) });
  const [search, setSearch] = useState("");
  const candidates = useQuery({
    queryKey: ["users", "class-candidates", search],
    queryFn: () => usersApi.list({ keyword: search, pageSize: 10, isActive: true, roleCode: StudentRole }),
    enabled: canManage && search.length >= 2,
  });
  const [showScoreReport, setShowScoreReport] = useState(false);
  const [showHomeworkReport, setShowHomeworkReport] = useState(false);
  const [editing, setEditing] = useState(false);
  const [confirmDelete, setConfirmDelete] = useState(false);
  const navigate = useNavigate();
  const remove = useMutation({
    mutationFn: () => classesApi.remove(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["classes"] });
      toast.success(t("classes.deleted"));
      navigate("/admin/classes", { replace: true });
    },
    onError: (e) => {
      setConfirmDelete(false);
      toast.error(e);
    },
  });
  const refresh = () => {
    void queryClient.invalidateQueries({ queryKey: ["class", id] });
    void queryClient.invalidateQueries({ queryKey: ["class-students", id] });
    void queryClient.invalidateQueries({ queryKey: ["classes"] });
  };
  const change = useMutation({
    mutationFn: async (action: () => Promise<unknown>) => action(),
    onSuccess: () => {
      refresh();
      toast.success(t("common.saved"));
    },
    onError: (e) => toast.error(e),
  });
  const update = useMutation({
    mutationFn: (form: ClassForm) => {
      const c = classroom.data!;
      return classesApi.update(id, { ...toInput(form), isActive: c.isActive, rowVersion: c.rowVersion });
    },
    onSuccess: () => {
      refresh();
      setEditing(false);
      toast.success(t("common.saved"));
    },
  });

  const [inspectingStudent, setInspectingStudent] = useState<ClassroomStudent | null>(null);
  // Bấm tên học sinh: xem điểm danh + điểm BTVN theo tháng (cần quyền điểm danh); không có quyền thì xem bài tập như cũ
  const canViewAttendance = hasPermission(Permissions.AttendanceTake);
  const [historyStudent, setHistoryStudent] = useState<ClassroomStudent | null>(null);
  const openStudent = (s: ClassroomStudent) => (canViewAttendance ? setHistoryStudent(s) : setInspectingStudent(s));
  const [tab, setTab] = useState<"grades" | "info">(canViewAttendance ? "grades" : "info");
  const nameTitle = canViewAttendance ? "Bấm để xem điểm danh & điểm BTVN theo tháng" : "Bấm để xem bài tập đã làm & chưa làm";

  const columns: Column<ClassroomStudent>[] = [
    {
      // Họ tên (bấm để xem điểm danh / bài tập) + tên đăng nhập bên dưới; màn hẹp kèm email
      key: "student",
      header: "Học viên",
      render: (s) => (
        <NameCell
          name={
            <button type="button" className="name-cell__btn" onClick={() => openStudent(s)} title={nameTitle}>
              {s.fullName}
            </button>
          }
          code={s.userName}
          separator={false}
          meta={s.email && <span className="d-xxl-none"> · {s.email}</span>}
        />
      ),
    },
    // Màn hẹp hơn 1400px: email hiện dưới tên thay cho cột riêng
    { key: "email", header: t("auth.email"), className: "d-none d-xxl-table-cell", render: (s) => s.email },
    { key: "status", header: t("common.status"), render: (s) => <ActiveBadge active={s.isActive} /> },
    { key: "joinedAt", header: t("classes.joinedAt"), render: (s) => formatDateTime(s.joinedAt) },
    {
      key: "actions",
      header: "",
      className: "text-end text-nowrap",
      render: (s) => (
        <RowActions
          label={s.fullName}
          actions={[
            { label: "Điểm danh & điểm BTVN", icon: "bi-calendar-check", onClick: () => setHistoryStudent(s), show: canViewAttendance },
            { label: "Bài tập đã làm / chưa làm", icon: "bi-journal-check", onClick: () => setInspectingStudent(s) },
            { label: "Hồ sơ tài khoản", icon: "bi-person", to: `/admin/users/${s.userId}` },
            {
              label: t("classes.removeStudent"),
              icon: "bi-person-dash",
              danger: true,
              show: canManage,
              onClick: () => change.mutate(() => classesApi.removeStudent(id, s.userId)),
            },
          ]}
        />
      ),
    },
  ];

  if (classroom.error) {
    return <ErrorAlert error={classroom.error} />;
  }
  if (!classroom.data) {
    return <Loading />;
  }
  const c = classroom.data;
  const memberIds = new Set(students.data?.items.map((s) => s.userId));

  return (
    <>
      <Link to="/admin/classes" className="small">← {t("nav.classes")}</Link>
      <PageHeader
        title={`${c.name} (${c.code})`}
        actions={
          <>
            <Button variant="primary" onClick={() => setShowScoreReport(true)}>
              <i className="bi bi-bar-chart-line me-1" aria-hidden="true" />
              Báo cáo điểm TB
            </Button>
            {(canManage || canViewAttendance) && (
              <Link to={`/admin/live/${id}`} className="btn btn-primary">
                <i className="bi bi-camera-video me-1" aria-hidden="true" />
                {t("liveRoom.name")}
              </Link>
            )}
            {hasPermission(Permissions.AttendanceTake) && (
              <Button variant="success" onClick={() => setShowHomeworkReport(true)}>
                <i className="bi bi-journal-check me-1" aria-hidden="true" />
                Báo cáo BTVN
              </Button>
            )}
            {canManage && (
            <>
              <Button variant="outline-primary" onClick={() => { update.reset(); setEditing(true); }}>
                <i className="bi bi-pencil me-1" aria-hidden="true" />
                {t("common.edit")}
              </Button>
              <Button variant={c.isActive ? "outline-warning" : "outline-success"} onClick={() => change.mutate(() => classesApi.setStatus(id, !c.isActive))}>
                {c.isActive ? t("common.deactivate") : t("common.activate")}
              </Button>
              <Button variant="outline-danger" onClick={() => setConfirmDelete(true)}>
                <i className="bi bi-trash me-1" aria-hidden="true" />
                {t("common.delete")}
              </Button>
            </>
            )}
          </>
        }
      >
        <ActiveBadge active={c.isActive} />
      </PageHeader>
      {canViewAttendance && (
        <Nav variant="tabs" activeKey={tab} onSelect={(k) => setTab(k === "grades" ? "grades" : "info")} className="mb-3">
          <Nav.Item>
            <Nav.Link eventKey="grades">
              <i className="bi bi-table me-1" aria-hidden="true" />
              Bảng điểm
            </Nav.Link>
          </Nav.Item>
          <Nav.Item>
            <Nav.Link eventKey="info">
              <i className="bi bi-people me-1" aria-hidden="true" />
              Học viên &amp; thông tin lớp
            </Nav.Link>
          </Nav.Item>
        </Nav>
      )}
      {tab === "grades" && <ClassGradebook classId={id} />}
      {tab === "info" && (
        <>
      <Row xs={2} md={4} className="g-3 mb-3">
        {(
          [
            [t("classes.students"), c.studentCount, "bi-people-fill", "green"],
            [t("classes.exams"), c.examCount, "bi-journal-check", "violet"],
            [t("classes.schoolYear"), c.schoolYear ?? "—", "bi-calendar2-range", "sky"],
            [t("classes.period"), formatDateRange(c.startDate, c.endDate), "bi-calendar-week", "amber"],
          ] as const
        ).map(([label, value, icon, accent]) => (
          <Col key={label}>
            <Card className={`h-100 stat-card accent-${accent}`}>
              <Card.Body className="d-flex align-items-center gap-3">
                <span className="stat-icon" aria-hidden="true">
                  <i className={`bi ${icon}`} />
                </span>
                <div className="min-w-0">
                  <div className="small text-secondary text-truncate">{label}</div>
                  <div className="fw-bold lh-sm">{value}</div>
                </div>
              </Card.Body>
            </Card>
          </Col>
        ))}
      </Row>
      {c.homeroomTeacherName && (
        <Card className="mb-3 border-primary-subtle shadow-sm">
          <Card.Body className="d-flex align-items-center gap-3 py-2">
            <span className="fs-3 text-primary"><i className="bi bi-person-badge" /></span>
            <div>
              <div className="small text-secondary fw-semibold text-uppercase">Giáo viên chủ nhiệm</div>
              <div className="fw-bold">{c.homeroomTeacherName}</div>
              {c.homeroomTeacherEmail && <div className="small text-muted">{c.homeroomTeacherEmail}</div>}
            </div>
          </Card.Body>
        </Card>
      )}
      {c.description && <p className="text-secondary">{c.description}</p>}
      {!c.isActive && <Alert variant="warning" className="py-2 small">{t("classes.inactiveHint")}</Alert>}
      {canManage && (
        <Card className="mb-3">
          <Card.Body>
            <Form.Group controlId="class-student-search">
              <Form.Label>{t("classes.addStudentLabel")}</Form.Label>
              <Form.Control size="sm" value={search} onChange={(e) => setSearch(e.target.value)} placeholder={t("classes.addStudentPlaceholder")} />
            </Form.Group>
            {candidates.data && (
              <Table size="sm" responsive className="mt-2 mb-0">
                <tbody>
                  {candidates.data.items.length === 0 && (
                    <tr>
                      <td className="text-secondary small">{t("common.noData")}</td>
                    </tr>
                  )}
                  {candidates.data.items.map((u) => (
                    <tr key={u.id}>
                      <td>{u.userName}</td>
                      <td>{u.fullName}</td>
                      <td className="text-end">
                        {memberIds.has(u.id) ? (
                          <span className="small text-success">{t("classes.alreadyMember")}</span>
                        ) : (
                          <Button size="sm" onClick={() => change.mutate(() => classesApi.addStudents(id, [u.id]))}>
                            <i className="bi bi-person-plus me-1" aria-hidden="true" />
                            {t("classes.addStudent")}
                          </Button>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </Table>
            )}
          </Card.Body>
        </Card>
      )}
      <div className="d-flex justify-content-between align-items-center flex-wrap gap-2 mb-2">
        <h2 className="h6 mb-0">{t("classes.studentList")}</h2>
        <div style={{ maxWidth: 320 }}>
          <SearchBox value={list.state.keyword ?? ""} onSearch={(keyword) => list.setFilter({ keyword })} placeholder="Tìm học viên theo mã, họ tên..." />
        </div>
      </div>
      <DataTable data={students.data} columns={columns} rowKey={(s) => s.userId} isLoading={students.isLoading} error={students.error} onPage={list.setPage} />
        </>
      )}
      {showScoreReport && <ClassScoreReportModal classroomId={id} classroomName={c.name} onHide={() => setShowScoreReport(false)} />}
      {showHomeworkReport && <HomeworkReportModal classroomId={id} classroomName={c.name} onHide={() => setShowHomeworkReport(false)} />}
      <ConfirmDialog
        show={confirmDelete}
        title={t("classes.deleteTitle", { code: c.code })}
        body={t("classes.deleteBody", { count: c.studentCount })}
        confirmText={t("common.delete")}
        variant="danger"
        busy={remove.isPending}
        onConfirm={() => remove.mutate()}
        onCancel={() => setConfirmDelete(false)}
      />
      {editing && (
        <ClassFormModal
          initial={{
            code: c.code,
            name: c.name,
            schoolYear: c.schoolYear ?? "",
            startDate: c.startDate ?? "",
            endDate: c.endDate ?? "",
            description: c.description ?? "",
            homeroomTeacherId: c.homeroomTeacherId ?? "",
          }}
          editing
          error={update.error}
          pending={update.isPending}
          onHide={() => setEditing(false)}
          onSubmit={(f) => update.mutate(f)}
        />
      )}
      <StudentHistoryModal classId={id} student={historyStudent} onHide={() => setHistoryStudent(null)} />
      <StudentProgressModal
        classroomId={id}
        student={inspectingStudent}
        onHide={() => setInspectingStudent(null)}
      />
    </>
  );
}

// ======================= Modal bài tập đã làm / chưa làm của học sinh =======================
// Dùng khi không có quyền điểm danh (không mở được cửa sổ điểm BTVN có tab bài tập).

function StudentProgressModal({
  classroomId,
  student,
  onHide,
}: {
  classroomId: string;
  student: ClassroomStudent | null;
  onHide: () => void;
}) {
  return (
    <Modal show={Boolean(student)} onHide={onHide} size="xl" centered scrollable>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          {student?.fullName} <span className="text-secondary fs-6 fw-normal">· bài tập đã làm / chưa làm</span>
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>{student && <StudentProgressPanel classroomId={classroomId} userId={student.userId} />}</Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>
          Đóng
        </Button>
      </Modal.Footer>
    </Modal>
  );
}
