import { useState } from "react";
import { Alert, Badge, Button, Card, Col, Form, Modal, Row, Table } from "react-bootstrap";
import { Link, useNavigate, useParams } from "react-router";
import { useBackState } from "../../components/common/BackLink";
import { Trans, useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { classesApi, groupsApi, rolesApi, usersApi } from "../../services/api";
import { toApiError } from "../../services/apiClient";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { describeError } from "../../utils/errors";
import { ActiveBadge, DataTable, PageHeader, SearchBox, type Column } from "../../components/common/DataTable";
import { useListQuery } from "../../hooks/useListQuery";
import { formatDateTime, formatDuration } from "../../utils/format";
import { Permissions } from "../../constants/permissions";
import { Features } from "../../constants/features";
import { NameCell } from "../../components/common/TableCells";
import { useAuth } from "../auth/useAuth";
import { UserImportDialog } from "./UserImportDialog";
import { UserBulkStatusBar } from "./UserBulkStatusBar";
import { UserContactCard } from "./UserContactCard";
import { SearchableSelect } from "../../components/common/SearchableSelect";
import { useAllClassrooms } from "../../hooks/useClassrooms";
import type { Group, GroupMember, UserListItem, UserWithPassword } from "../../types/api";

// ======================= Người dùng =======================

/** Nhãn vai trò ở danh sách người dùng: mã vai trò, riêng trợ giảng ghi tiếng Việt như bộ lọc. */
const roleLabel = (code: string) => (code === "TEACHING_ASSISTANT" ? "TRỢ GIẢNG" : code);

export function UsersPage() {
  const { t } = useTranslation();
  const { hasPermission, user: me } = useAuth();
  const list = useListQuery({ sortBy: "fullName", sortDir: "asc" });
  const query = useQuery({ queryKey: ["users", list.params], queryFn: () => usersApi.list(list.params) });
  // Khóa hàng loạt (D-40): id → tên các tài khoản đang được tích (giữ qua các trang / bộ lọc)
  const canBulk = hasPermission(Permissions.UserUpdate);
  const [selected, setSelected] = useState<Map<string, string>>(() => new Map());
  // Tích theo lớp: chỉ một lớp; tích lớp nào thì bảng lọc luôn học viên lớp đó (đúng danh sách đang tích)
  const [pickedClassId, setPickedClassId] = useState("");
  const pickClass = (classId: string, users: { id: string; name: string }[]) => {
    setPickedClassId(classId);
    setSelected(new Map(users.filter((u) => u.id !== me?.id).map((u) => [u.id, u.name])));
    list.setFilter({ classroomId: classId, roleCode: classId ? "STUDENT" : "" });
  };
  const addSelected = (users: { id: string; name: string }[]) =>
    setSelected((prev) => {
      const next = new Map(prev);
      users.filter((u) => u.id !== me?.id).forEach((u) => next.set(u.id, u.name));
      return next;
    });
  const removeSelected = (ids: string[]) =>
    setSelected((prev) => {
      const next = new Map(prev);
      ids.forEach((id) => next.delete(id));
      return next;
    });
  const pageUsers = (query.data?.items ?? []).filter((u) => u.id !== me?.id);
  const pageAllChecked = pageUsers.length > 0 && pageUsers.every((u) => selected.has(u.id));
  const pageSomeChecked = pageUsers.some((u) => selected.has(u.id));
  const [creating, setCreating] = useState(false);
  const [importing, setImporting] = useState(false);
  const toast = useToast();
  const template = useMutation({ mutationFn: usersApi.importTemplate, onError: (e) => toast.error(e) });
  const [created, setCreated] = useState<UserWithPassword | null>(null);
  const canViewClasses = hasPermission(Permissions.ClassView);
  const classrooms = useAllClassrooms(canViewClasses);

  const selectColumn: Column<UserListItem> = {
    key: "select",
    className: "text-center",
    header: (
      <Form.Check
        aria-label="Chọn tất cả trên trang"
        checked={pageAllChecked}
        ref={(el: HTMLInputElement | null) => {
          if (el) el.indeterminate = !pageAllChecked && pageSomeChecked;
        }}
        disabled={pageUsers.length === 0}
        onChange={() =>
          pageAllChecked
            ? removeSelected(pageUsers.map((u) => u.id))
            : addSelected(pageUsers.map((u) => ({ id: u.id, name: u.fullName || u.userName })))
        }
      />
    ),
    render: (u) => (
      <Form.Check
        aria-label={`Chọn ${u.fullName || u.userName}`}
        checked={selected.has(u.id)}
        disabled={u.id === me?.id}
        title={u.id === me?.id ? "Không thể khóa tài khoản của chính mình" : undefined}
        onChange={(e) => (e.target.checked ? addSelected([{ id: u.id, name: u.fullName || u.userName }]) : removeSelected([u.id]))}
      />
    ),
  };

  const columns: Column<UserListItem>[] = [
    ...(canBulk ? [selectColumn] : []),
    {
      // Họ tên (bấm để mở) + tên đăng nhập bên dưới
      key: "user",
      header: "Người dùng",
      sortKey: "fullName",
      render: (u) => <NameCell to={`/admin/users/${u.id}`} name={u.fullName || u.userName} code={u.userName} />,
    },
    { key: "email", header: t("auth.email"), sortKey: "email", render: (u) => u.email },
    {
      // Lớp học viên đang học / lớp giáo viên chủ nhiệm: ghi mã lớp, rê chuột thấy tên, bấm để mở lớp
      key: "classes",
      header: "Lớp học",
      className: "cell-min-10",
      render: (u) =>
        u.classes && u.classes.length > 0 ? (
          <div className="d-flex flex-wrap gap-1">
            {u.classes.map((c) =>
              canViewClasses ? (
                <Link key={c.id} to={`/admin/classes/${c.id}`} className="cell-tag text-decoration-none" title={c.name}>
                  {c.code}
                </Link>
              ) : (
                <span key={c.id} className="cell-tag" title={c.name}>
                  {c.code}
                </span>
              ),
            )}
          </div>
        ) : null,
    },
    {
      key: "roles",
      header: t("nav.roles"),
      render: (u) => (
        <div className="d-flex flex-wrap gap-1">
          {u.roles.map((r) => (
            <span key={r} className="cell-tag">{roleLabel(r)}</span>
          ))}
        </div>
      ),
    },
    {
      key: "status",
      header: t("common.status"),
      render: (u) => (
        <>
          <ActiveBadge active={u.isActive} /> {u.isLockedOut && <Badge bg="warning" text="dark">Tạm khóa</Badge>}
        </>
      ),
    },
    { key: "lastLogin", header: "Đăng nhập gần nhất", sortKey: "lastLoginAt", render: (u) => formatDateTime(u.lastLoginAt) },
  ];

  return (
    <>
      <PageHeader
        title={t("nav.users")}
        actions={
          hasPermission(Permissions.UserCreate) && (
            <>
              <Button variant="outline-success" disabled={template.isPending} onClick={() => template.mutate()}>
                <i className="bi bi-file-earmark-arrow-down me-1" aria-hidden="true" />
                Tải file Excel mẫu
              </Button>
              <Button variant="outline-primary" onClick={() => setImporting(true)}>
                <i className="bi bi-file-earmark-excel me-1" aria-hidden="true" />
                Import Excel
              </Button>
              <Button onClick={() => setCreating(true)}>{t("common.create")}</Button>
            </>
          )
        }
      />
      <UserImportDialog show={importing} onHide={() => setImporting(false)} />
      <RegistrationSettingCard />
      <Row className="g-2 mb-3">
        <Col md={4}>
          <SearchBox value={list.state.keyword ?? ""} onSearch={(keyword) => list.setFilter({ keyword })} placeholder="Tìm theo mã đăng nhập, họ tên, email..." />
        </Col>
        {canViewClasses && (
          <Col md={3}>
            <SearchableSelect
              id="users-classroom"
              size="sm"
              value={String(list.state.classroomId ?? "")}
              onChange={(val) => {
                list.setFilter({ classroomId: val });
                if (val !== pickedClassId) setPickedClassId("");
              }}
              options={(classrooms.data ?? []).map((c) => ({ value: c.id, label: c.name, code: c.code, sublabel: `${c.studentCount} học viên` }))}
              emptyLabel="Mọi lớp học"
              emptyValue=""
              placeholder="Mọi lớp học"
              searchPlaceholder="Tìm lớp theo mã hoặc tên..."
              loading={classrooms.isLoading}
              clearable
            />
          </Col>
        )}
        <Col md={canViewClasses ? 3 : 4}>
          <Form.Select size="sm" aria-label="Vai trò" value={String(list.state.roleCode ?? "")} onChange={(e) => list.setFilter({ roleCode: e.target.value })}>
            <option value="">Mọi vai trò</option>
            <option value="ADMIN">ADMIN</option>
            <option value="TEACHER">TEACHER</option>
            <option value="TEACHING_ASSISTANT">TRỢ GIẢNG</option>
            <option value="STUDENT">STUDENT</option>
          </Form.Select>
        </Col>
        <Col md={2}>
          <Form.Select size="sm" aria-label={t("common.status")} value={String(list.state.isActive ?? "")} onChange={(e) => list.setFilter({ isActive: e.target.value })}>
            <option value="">{t("common.all")}</option>
            <option value="true">{t("common.active")}</option>
            <option value="false">{t("common.inactive")}</option>
          </Form.Select>
        </Col>
      </Row>
      {canBulk && (
        <UserBulkStatusBar
          selected={selected}
          pickedClassId={pickedClassId}
          onPickClass={pickClass}
          onClear={() => {
            setSelected(new Map());
            setPickedClassId("");
          }}
          classrooms={classrooms.data ?? []}
          classroomsLoading={classrooms.isLoading}
        />
      )}
      <DataTable
        data={query.data}
        columns={columns}
        rowKey={(u) => u.id}
        isLoading={query.isLoading}
        error={query.error}
        sort={list.state}
        onSort={list.toggleSort}
        onPage={list.setPage}
        onRetry={() => void query.refetch()}
      />
      {creating && <CreateUserModal onHide={() => setCreating(false)} onCreated={setCreated} />}
      <TemporaryPasswordModal result={created} onHide={() => setCreated(null)} />
    </>
  );
}

function RegistrationSettingCard() {
  const toast = useToast();
  const { hasPermission } = useAuth();
  const queryClient = useQueryClient();
  const query = useQuery({
    queryKey: ["registrationSetting"],
    queryFn: () => usersApi.getRegistrationSetting(),
  });

  const toggle = useMutation({
    mutationFn: (allow: boolean) => usersApi.setRegistrationSetting(allow),
    onSuccess: (res) => {
      void queryClient.invalidateQueries({ queryKey: ["registrationSetting"] });
      // Trang đăng nhập / đăng ký đọc trạng thái công khai: làm mới để ẩn / hiện link "Đăng ký" ngay
      void queryClient.invalidateQueries({ queryKey: ["registrationStatus"] });
      if (res.allowSelfRegistration) {
        toast.success("Đã MỞ cho phép học sinh tự do đăng ký tài khoản trên web!");
      } else {
        toast.success("Đã KHÓA tính năng tự do đăng ký. Chỉ Quản trị viên mới có quyền tạo tài khoản.");
      }
    },
    onError: (e) => toast.error(e),
  });

  if (!hasPermission(Permissions.UserView)) {
    return null;
  }

  const isAllowed = query.data?.allowSelfRegistration ?? false;

  return (
    <Card className="mb-3 border-2 shadow-sm">
      <Card.Body>
        <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-2">
          <div className="d-flex align-items-center gap-2">
            <i className={`bi ${isAllowed ? "bi-person-check-fill text-success fs-5" : "bi-person-lock text-secondary fs-5"}`} />
            <div>
              <h2 className="h6 mb-0">Cấu hình Đăng ký tài khoản học sinh</h2>
              <span className="small text-muted">Kiểm soát việc cho phép hoặc chặn học sinh tự do tạo tài khoản</span>
            </div>
          </div>
          <div className="d-flex align-items-center gap-2">
            <Badge bg={isAllowed ? "success" : "secondary"} className="px-2 py-1 fs-7">
              <i className={`bi ${isAllowed ? "bi-unlock-fill" : "bi-lock-fill"} me-1`} />
              {isAllowed ? "Đang MỞ tự đăng ký" : "Đang KHÓA tự đăng ký"}
            </Badge>
            {hasPermission(Permissions.UserUpdate) && (
              <Button
                variant={isAllowed ? "outline-danger" : "outline-success"}
                size="sm"
                disabled={toggle.isPending || query.isLoading}
                onClick={() => toggle.mutate(!isAllowed)}
              >
                {toggle.isPending ? (
                  <>
                    <span className="spinner-border spinner-border-sm me-1" />
                    Đang xử lý...
                  </>
                ) : isAllowed ? (
                  <>
                    <i className="bi bi-lock-fill me-1" />
                    Khóa tự đăng ký
                  </>
                ) : (
                  <>
                    <i className="bi bi-unlock-fill me-1" />
                    Mở tự đăng ký
                  </>
                )}
              </Button>
            )}
          </div>
        </div>
        <p className="small text-secondary mb-0">
          {isAllowed ? (
            <span>
              <i className="bi bi-info-circle text-success me-1" />
              Học sinh có thể tự tạo tài khoản ở trang đăng nhập.
            </span>
          ) : (
            <span>
              <i className="bi bi-shield-lock text-warning me-1" />
              Chức năng tự đăng ký đang tắt để bảo mật kỳ thi. Thí sinh phải được Quản trị viên cấp tài khoản qua nút <strong>"+ Tạo mới"</strong> bên dưới.
            </span>
          )}
        </p>
      </Card.Body>
    </Card>
  );
}

const NEW_USER_FIELDS = [
  { name: "fullName", placeholder: "VD: Nguyễn Văn An" },
  { name: "userName", placeholder: "VD: 10.N.V.An" },
  { name: "email", placeholder: "VD: hocvien@example.com" },
] as const;

/**
 * Tạo tài khoản và (với học viên) xếp luôn vào lớp: hai lệnh API riêng. Tài khoản đã tạo mà xếp lớp lỗi thì hộp thoại giữ lại
 * tài khoản đó, bấm Lưu chỉ xếp lớp lại chứ không tạo thêm; đóng hộp thoại vẫn hiện mật khẩu tạm.
 */
function CreateUserModal({ onHide, onCreated }: { onHide: () => void; onCreated: (r: UserWithPassword) => void }) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const [form, setForm] = useState({ userName: "", email: "", fullName: "", password: "" });
  const [errors, setErrors] = useState<Record<string, string>>({});
  const roles = useQuery({ queryKey: ["roles"], queryFn: rolesApi.list });
  const [roleIds, setRoleIds] = useState<string[]>([]);
  const canAssignClass = hasPermission(Permissions.ClassManage);
  const classrooms = useAllClassrooms(canAssignClass);
  const [classId, setClassId] = useState("");
  const [account, setAccount] = useState<UserWithPassword | null>(null);
  // Không chọn vai trò = STUDENT (mặc định của API); chỉ học viên xếp được vào lớp
  const isStudent = roleIds.length === 0 || (roles.data ?? []).some((r) => r.code === "STUDENT" && roleIds.includes(r.id));
  const showClass = canAssignClass && isStudent;

  const close = (created: UserWithPassword | null) => {
    if (created) onCreated(created);
    onHide();
  };
  const mutation = useMutation({
    mutationFn: async () => {
      let created = account;
      if (!created) {
        created = await usersApi.create({ ...form, password: form.password || null, roleIds });
        setAccount(created);
        void queryClient.invalidateQueries({ queryKey: ["users"] });
      }
      if (showClass && classId) {
        await classesApi.addStudents(classId, [created.user.id]);
        void queryClient.invalidateQueries({ queryKey: ["users"] });
        void queryClient.invalidateQueries({ queryKey: ["classes"] });
      }
      return created;
    },
    onSuccess: close,
    onError: (e) => setErrors(toApiError(e).fieldErrors()),
  });

  return (
    <Modal show onHide={() => !mutation.isPending && close(account)} centered>
      <Form
        onSubmit={(e) => {
          e.preventDefault();
          setErrors({});
          mutation.mutate();
        }}
      >
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">{t("userForm.title")}</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          {mutation.error &&
            (account ? (
              <Alert variant="warning">
                <Trans
                  i18nKey="userForm.classFailed"
                  values={{ userName: account.user.userName, error: describeError(mutation.error) }}
                  components={{ strong: <strong /> }}
                />
              </Alert>
            ) : (
              <Alert variant="danger">{describeError(mutation.error)}</Alert>
            ))}
          {/* Tài khoản đã tạo thì chỉ còn sửa được lớp */}
          <fieldset disabled={!!account}>
            {NEW_USER_FIELDS.map(({ name, placeholder }) => (
              <Form.Group className="mb-3" controlId={`new-user-${name}`} key={name}>
                <Form.Label>{name === "userName" ? t("auth.userNameOnly") : name === "email" ? t("auth.email") : t("userForm.fullName")} *</Form.Label>
                <Form.Control
                  value={form[name]}
                  isInvalid={!!errors[name]}
                  placeholder={placeholder}
                  onChange={(e) => setForm({ ...form, [name]: e.target.value })}
                  required
                />
                <Form.Control.Feedback type="invalid">{errors[name]}</Form.Control.Feedback>
              </Form.Group>
            ))}
            <Form.Group className="mb-3" controlId="new-user-password">
              <Form.Label>{t("auth.password")}</Form.Label>
              <Form.Control type="password" autoComplete="new-password" value={form.password} isInvalid={!!errors.password} onChange={(e) => setForm({ ...form, password: e.target.value })} />
              <Form.Text>{t("userForm.passwordHint")}</Form.Text>
              <Form.Control.Feedback type="invalid">{errors.password}</Form.Control.Feedback>
            </Form.Group>
            <fieldset className="mb-3">
              <legend className="form-label fs-6">{t("userForm.roles")}</legend>
              {roles.data?.map((r) => (
                <Form.Check
                  key={r.id}
                  id={`new-user-role-${r.id}`}
                  label={`${roleLabel(r.code)} — ${r.name}`}
                  checked={roleIds.includes(r.id)}
                  onChange={(e) => setRoleIds(e.target.checked ? [...roleIds, r.id] : roleIds.filter((id) => id !== r.id))}
                />
              ))}
            </fieldset>
          </fieldset>
          {showClass && (
            <Form.Group controlId="new-user-class">
              <Form.Label>{t("userForm.classroom")}</Form.Label>
              <SearchableSelect
                id="new-user-class"
                value={classId}
                onChange={setClassId}
                options={(classrooms.data ?? []).filter((c) => c.isActive).map((c) => ({ value: c.id, label: c.name, code: c.code }))}
                placeholder={t("userForm.noClass")}
                searchPlaceholder={t("userForm.searchClass")}
                loading={classrooms.isLoading}
                clearable
              />
            </Form.Group>
          )}
        </Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" disabled={mutation.isPending} onClick={() => close(account)}>{account ? t("userForm.close") : t("common.cancel")}</Button>
          <Button type="submit" disabled={mutation.isPending}>{t("common.save")}</Button>
        </Modal.Footer>
      </Form>
    </Modal>
  );
}

function TemporaryPasswordModal({ result, onHide }: { result: UserWithPassword | null; onHide: () => void }) {
  return (
    <Modal show={!!result?.temporaryPassword} onHide={onHide} centered>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">Mật khẩu tạm</Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <p>
          Mật khẩu tạm của <strong>{result?.user.userName}</strong> (chỉ hiển thị một lần):
        </p>
        <p className="font-monospace fs-4 text-center user-select-all border rounded py-2">{result?.temporaryPassword}</p>
        <p className="small text-secondary mb-0">Người dùng phải đổi mật khẩu ở lần đăng nhập đầu tiên.</p>
      </Modal.Body>
    </Modal>
  );
}

export function UserDetailPage() {
  const { t } = useTranslation();
  const { id = "" } = useParams();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission, user: me } = useAuth();
  const query = useQuery({ queryKey: ["user", id], queryFn: () => usersApi.get(id) });
  const roles = useQuery({ queryKey: ["roles"], queryFn: rolesApi.list, enabled: hasPermission(Permissions.RoleAssign) });
  const [profile, setProfile] = useState<{ email: string; fullName: string } | null>(null);
  const [dialog, setDialog] = useState<"status" | "anonymize" | "reset" | null>(null);
  const [tempPassword, setTempPassword] = useState<UserWithPassword | null>(null);

  const refresh = (data?: unknown) => {
    if (data) {
      queryClient.setQueryData(["user", id], (data as UserWithPassword).user ?? data);
    }
    void queryClient.invalidateQueries({ queryKey: ["users"] });
  };
  const run = useMutation({
    mutationFn: async (action: () => Promise<unknown>) => action(),
    onSuccess: (data) => {
      refresh(data);
      toast.success(t("common.saved"));
      setDialog(null);
    },
    onError: (e) => toast.error(e),
  });

  if (query.error) {
    return <ErrorAlert error={query.error} />;
  }
  if (!query.data) {
    return <Loading />;
  }
  const u = query.data;
  const isSelf = me?.id === u.id;

  return (
    <>
      <Link to="/admin/users" className="small">← {t("nav.users")}</Link>
      <PageHeader title={`${u.fullName} (${u.userName})`}>
        <ActiveBadge active={u.isActive} /> {u.anonymizedAt && <Badge bg="dark">Đã ẩn danh hóa</Badge>}
      </PageHeader>
      <Row className="g-3">
        <Col lg={6}>
          <Card>
            <Card.Body>
              <h2 className="h6">Thông tin</h2>
              <Form
                onSubmit={(e) => {
                  e.preventDefault();
                  const values = profile ?? { email: u.email, fullName: u.fullName };
                  run.mutate(() => usersApi.update(id, { ...values, rowVersion: u.rowVersion }));
                  setProfile(null);
                }}
              >
                <Form.Group className="mb-2" controlId="user-email">
                  <Form.Label>{t("auth.email")}</Form.Label>
                  <Form.Control value={profile?.email ?? u.email} disabled={!hasPermission(Permissions.UserUpdate) || !!u.anonymizedAt} onChange={(e) => setProfile({ email: e.target.value, fullName: profile?.fullName ?? u.fullName })} />
                </Form.Group>
                <Form.Group className="mb-2" controlId="user-fullname">
                  <Form.Label>{t("auth.fullName")}</Form.Label>
                  <Form.Control value={profile?.fullName ?? u.fullName} disabled={!hasPermission(Permissions.UserUpdate) || !!u.anonymizedAt} onChange={(e) => setProfile({ fullName: e.target.value, email: profile?.email ?? u.email })} />
                </Form.Group>
                {hasPermission(Permissions.UserUpdate) && !u.anonymizedAt && (
                  <Button type="submit" size="sm" disabled={!profile || run.isPending}>{t("common.save")}</Button>
                )}
              </Form>
              <dl className="row small mt-3 mb-0">
                <dt className="col-5">Đăng nhập gần nhất</dt>
                <dd className="col-7">{formatDateTime(u.lastLoginAt)}</dd>
                <dt className="col-5">Tạm khóa đến</dt>
                <dd className="col-7">{formatDateTime(u.lockoutEnd)}</dd>
                {Features.userGroups && (
                  <>
                    <dt className="col-5">Nhóm</dt>
                    <dd className="col-7">{u.groups.map((g) => g.code).join(", ") || "—"}</dd>
                  </>
                )}
                <dt className="col-5">Phải đổi mật khẩu</dt>
                <dd className="col-7">{u.mustChangePassword ? t("common.yes") : t("common.no")}</dd>
              </dl>
            </Card.Body>
          </Card>
          <UserContactCard user={u} canEdit={hasPermission(Permissions.UserUpdate)} />
        </Col>
        <Col lg={6}>
          {hasPermission(Permissions.RoleAssign) && roles.data && (
            <Card className="mb-3">
              <Card.Body>
                <h2 className="h6">{t("nav.roles")}</h2>
                {roles.data.map((r) => {
                  const checked = u.roles.some((x) => x.id === r.id);
                  return (
                    <Form.Check
                      key={r.id}
                      id={`user-role-${r.id}`}
                      label={`${r.code} — ${r.name}`}
                      checked={checked}
                      disabled={run.isPending || !!u.anonymizedAt}
                      onChange={() =>
                        run.mutate(() => usersApi.setRoles(id, checked ? u.roles.filter((x) => x.id !== r.id).map((x) => x.id) : [...u.roles.map((x) => x.id), r.id]))
                      }
                    />
                  );
                })}
                <Form.Text>Đổi vai trò sẽ đăng xuất người dùng khỏi mọi thiết bị.</Form.Text>
              </Card.Body>
            </Card>
          )}
          <Card>
            <Card.Body className="d-flex flex-wrap gap-2">
              {hasPermission(Permissions.UserUpdate) && !isSelf && !u.anonymizedAt && (
                <Button variant={u.isActive ? "outline-warning" : "outline-success"} onClick={() => setDialog("status")}>
                  {u.isActive ? t("common.deactivate") : t("common.activate")}
                </Button>
              )}
              {hasPermission(Permissions.UserResetPassword) && !u.anonymizedAt && (
                <Button variant="outline-secondary" onClick={() => setDialog("reset")}>Đặt lại mật khẩu</Button>
              )}
              {hasPermission(Permissions.UserAnonymize) && !isSelf && !u.anonymizedAt && (
                <Button variant="outline-danger" onClick={() => setDialog("anonymize")}>Ẩn danh hóa</Button>
              )}
            </Card.Body>
          </Card>
        </Col>
      </Row>

      <UserExamsSection userId={id} userLabel={u.fullName || u.userName} />

      <ConfirmDialog
        show={dialog === "status"}
        title={u.isActive ? "Vô hiệu hóa tài khoản" : "Kích hoạt tài khoản"}
        body={
          u.isActive
            ? "Người dùng sẽ bị đăng xuất khỏi mọi thiết bị. Khóa quá 90 ngày sẽ bị XÓA VĨNH VIỄN cùng bài thi, điểm, điểm danh."
            : undefined
        }
        requireReason={u.isActive}
        busy={run.isPending}
        onCancel={() => setDialog(null)}
        onConfirm={(reason) => run.mutate(() => usersApi.setStatus(id, !u.isActive, reason))}
      />
      <ConfirmDialog
        show={dialog === "reset"}
        title="Đặt lại mật khẩu"
        body="Hệ thống sẽ sinh mật khẩu tạm và thu hồi mọi phiên đăng nhập."
        busy={run.isPending}
        onCancel={() => setDialog(null)}
        onConfirm={() =>
          run.mutate(async () => {
            const result = await usersApi.resetPassword(id);
            setTempPassword(result);
            return result;
          })
        }
      />
      <ConfirmDialog
        show={dialog === "anonymize"}
        title="Ẩn danh hóa người dùng"
        body="Xóa họ tên, email, IP của người dùng. Lượt thi và kết quả được giữ lại. Không thể hoàn tác."
        variant="danger"
        requireReason
        busy={run.isPending}
        onCancel={() => setDialog(null)}
        onConfirm={(reason) => run.mutate(() => usersApi.anonymize(id, reason))}
      />
      <TemporaryPasswordModal result={tempPassword} onHide={() => setTempPassword(null)} />
    </>
  );
}

function UserExamsSection({ userId, userLabel }: { userId: string; userLabel: string }) {
  const back = useBackState(userLabel);
  // Mặc định mở lịch sử làm bài: bấm vào học sinh là thấy ngay các bài đã làm, bấm từng bài để xem lại và thời gian từng câu
  const [filter, setFilter] = useState<"all" | "completed" | "notStarted" | "history">("history");

  const examsQuery = useQuery({
    queryKey: ["user-exams", userId],
    queryFn: () => usersApi.exams(userId, { pageSize: 100 }),
  });
  const historyQuery = useQuery({
    queryKey: ["user-history", userId],
    queryFn: () => usersApi.history(userId, { pageSize: 100 }),
  });

  const exams = examsQuery.data?.items ?? [];
  const history = historyQuery.data?.items ?? [];

  const completedExams = exams.filter((e) => e.usedAttempts > 0);
  const notStartedExams = exams.filter((e) => e.usedAttempts === 0 && !e.inProgressAttemptId);

  const totalAssigned = exams.length;
  const completionPct = totalAssigned > 0 ? Math.round((completedExams.length / totalAssigned) * 100) : 0;

  const filteredExams = exams.filter((e) => {
    if (filter === "completed") return e.usedAttempts > 0;
    if (filter === "notStarted") return e.usedAttempts === 0 && !e.inProgressAttemptId;
    return true;
  });

  return (
    <Card className="mt-3">
      <Card.Header className="bg-light d-flex justify-content-between align-items-center flex-wrap gap-2">
        <div className="d-flex align-items-center gap-2">
          <i className="bi bi-journal-check text-primary fs-5" />
          <span className="fw-bold">Bài tập & Đề thi của học sinh</span>
        </div>
        <div className="btn-group btn-group-sm" role="group">
          <button
            type="button"
            className={`btn ${filter === "all" ? "btn-primary" : "btn-outline-secondary"}`}
            onClick={() => setFilter("all")}
          >
            Tất cả ({totalAssigned})
          </button>
          <button
            type="button"
            className={`btn ${filter === "completed" ? "btn-success" : "btn-outline-secondary"}`}
            onClick={() => setFilter("completed")}
          >
            Đã làm ({completedExams.length})
          </button>
          <button
            type="button"
            className={`btn ${filter === "notStarted" ? "btn-danger" : "btn-outline-secondary"}`}
            onClick={() => setFilter("notStarted")}
          >
            Chưa làm ({notStartedExams.length})
          </button>
          <button
            type="button"
            className={`btn ${filter === "history" ? "btn-info text-white" : "btn-outline-secondary"}`}
            onClick={() => setFilter("history")}
          >
            Lịch sử làm bài ({history.length})
          </button>
        </div>
      </Card.Header>
      <Card.Body>
        {examsQuery.isLoading && <Loading />}
        {examsQuery.error && <ErrorAlert error={examsQuery.error} />}
        {!examsQuery.isLoading && !examsQuery.error && (
          <>
            <Row className="g-2 mb-3 text-center">
              <Col xs={6} md={3}>
                <div className="p-2 border rounded bg-light">
                  <div className="text-secondary small">Được giao</div>
                  <div className="fs-5 fw-bold text-dark">{totalAssigned}</div>
                </div>
              </Col>
              <Col xs={6} md={3}>
                <div className="p-2 border rounded bg-light">
                  <div className="text-success small fw-semibold">Đã làm</div>
                  <div className="fs-5 fw-bold text-success">{completedExams.length}</div>
                </div>
              </Col>
              <Col xs={6} md={3}>
                <div className="p-2 border rounded bg-light">
                  <div className="text-danger small fw-semibold">Chưa làm</div>
                  <div className="fs-5 fw-bold text-danger">{notStartedExams.length}</div>
                </div>
              </Col>
              <Col xs={6} md={3}>
                <div className="p-2 border rounded bg-light">
                  <div className="text-primary small fw-semibold">Tỷ lệ hoàn thành</div>
                  <div className="fs-5 fw-bold text-primary">{completionPct}%</div>
                </div>
              </Col>
            </Row>

            {filter === "history" ? (
              history.length === 0 ? (
                <div className="text-muted text-center py-3">Học sinh chưa có lịch sử làm bài thi nào.</div>
              ) : (
                <div className="table-responsive border rounded">
                  <Table hover size="sm" className="mb-0 align-middle">
                    <thead className="table-light">
                      <tr>
                        <th>Tên bài thi</th>
                        <th className="text-center">Lượt thi</th>
                        <th className="text-center">Điểm số</th>
                        <th className="text-center">Trạng thái</th>
                        <th className="text-center">Thời gian làm</th>
                        <th className="text-end">Thời gian nộp</th>
                        <th className="text-center" style={{ width: 140 }}>Chi tiết</th>
                      </tr>
                    </thead>
                    <tbody>
                      {history.map((h) => (
                        <tr key={h.attemptId}>
                          <td>
                            <Link
                              to={`/admin/attempts/${h.attemptId}`}
                              state={back}
                              className="fw-semibold text-primary text-decoration-none"
                              title="Mở bài làm chi tiết"
                            >
                              {h.examName}
                            </Link>
                            <div className="text-muted small font-monospace">{h.examCode}</div>
                          </td>
                          <td className="text-center">Lần {h.attemptNumber}</td>
                          <td className="text-center">
                            {h.totalScore !== null ? (
                              <span className="fw-bold text-primary">
                                {h.totalScore} {h.maxScore ? `/ ${h.maxScore}` : ""}
                                {h.percentage !== null && <span className="small text-muted ms-1">({h.percentage}%)</span>}
                              </span>
                            ) : (
                              <span className="text-muted">—</span>
                            )}
                          </td>
                          <td className="text-center">
                            <Badge bg={h.passed === true ? "success" : h.passed === false ? "danger" : "secondary"}>
                              {h.passed === true ? "Đạt" : h.passed === false ? "Chưa đạt" : h.status}
                            </Badge>
                          </td>
                          <td className="text-center small">
                            {h.durationSeconds != null ? formatDuration(h.durationSeconds) : <span className="text-muted">—</span>}
                          </td>
                          <td className="text-end text-muted small">
                            {h.submittedAt ? formatDateTime(h.submittedAt) : formatDateTime(h.startedAt)}
                          </td>
                          <td className="text-center">
                            <Link
                              to={`/admin/attempts/${h.attemptId}`}
                              state={back}
                              className="btn btn-sm btn-outline-secondary d-inline-flex align-items-center gap-1"
                              title="Xem lại bài làm, đáp án và thời gian từng câu"
                            >
                              <span>Xem lại bài</span>
                            </Link>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </Table>
                </div>
              )
            ) : filteredExams.length === 0 ? (
              <div className="text-muted text-center py-3">Không có bài tập nào trong mục này.</div>
            ) : (
              <div className="table-responsive border rounded">
                <Table hover size="sm" className="mb-0 align-middle">
                  <thead className="table-light">
                    <tr>
                      <th>Tên bài tập / Đề thi</th>
                      <th className="text-center">Thời lượng</th>
                      <th className="text-center">Số câu</th>
                      <th className="text-center">Lượt làm</th>
                      <th className="text-center">Trạng thái</th>
                      <th className="text-center">Điểm số</th>
                      <th className="text-end" style={{ width: 160 }}>Hành động</th>
                    </tr>
                  </thead>
                  <tbody>
                    {filteredExams.map((e) => {
                      const isCompleted = e.usedAttempts > 0;
                      const isInProgress = Boolean(e.inProgressAttemptId);
                      const attemptId = e.latestAttemptId || history.find((h) => h.examId === e.examId)?.attemptId;

                      const targetUrl = isCompleted && attemptId
                        ? `/admin/attempts/${attemptId}`
                        : isInProgress && e.inProgressAttemptId
                        ? `/admin/attempts/${e.inProgressAttemptId}`
                        : `/admin/exams/${e.examId}/preview`;

                      return (
                        <tr key={e.examId}>
                          <td>
                            <Link
                              to={targetUrl}
                              state={back}
                              className="fw-semibold text-primary text-decoration-none"
                              title={
                                isCompleted
                                  ? "Mở xem bài làm và đáp án chi tiết"
                                  : isInProgress
                                  ? "Mở xem bài đang làm dở"
                                  : "Mở xem đề bài (chế độ chỉ đọc)"
                              }
                            >
                              {e.name}
                            </Link>
                            <div className="text-muted small font-monospace">{e.code}</div>
                          </td>
                          <td className="text-center small">
                            {e.durationMinutes === 0 ? (
                              <Badge bg="info" className="text-dark bg-opacity-25 border border-info">
                                Luyện tập tự do
                              </Badge>
                            ) : (
                              `${e.durationMinutes} phút`
                            )}
                          </td>
                          <td className="text-center small">{e.questionCount} câu</td>
                          <td className="text-center small">
                            <span className="badge bg-light text-dark border">
                              {e.usedAttempts} / {e.maxAttempts === 0 ? "∞" : e.maxAttempts}
                            </span>
                          </td>
                          <td className="text-center">
                            {isCompleted ? (
                              <Badge bg="success">Đã làm</Badge>
                            ) : isInProgress ? (
                              <Badge bg="warning" text="dark">Đang làm</Badge>
                            ) : (
                              <Badge bg="secondary">Chưa làm</Badge>
                            )}
                          </td>
                          <td className="text-center">
                            {e.officialScore !== null ? (
                              <span className="fw-bold text-primary">{e.officialScore}</span>
                            ) : (
                              <span className="text-muted">—</span>
                            )}
                          </td>
                          <td className="text-end">
                            {isCompleted && attemptId ? (
                              <Link
                                to={`/admin/attempts/${attemptId}`}
                                state={back}
                                className="btn btn-sm btn-success d-inline-flex align-items-center gap-1"
                                title="Xem đáp án và bài làm chi tiết"
                              >
                                <i className="bi bi-file-earmark-check" />
                                <span>Xem bài làm</span>
                              </Link>
                            ) : isInProgress && e.inProgressAttemptId ? (
                              <Link
                                to={`/admin/attempts/${e.inProgressAttemptId}`}
                                state={back}
                                className="btn btn-sm btn-warning d-inline-flex align-items-center gap-1"
                                title="Xem bài đang làm dở"
                              >
                                <i className="bi bi-hourglass-split" />
                                <span>Xem bài dở</span>
                              </Link>
                            ) : (
                              <Link
                                to={`/admin/exams/${e.examId}/preview`}
                                state={back}
                                className="btn btn-sm btn-outline-secondary d-inline-flex align-items-center gap-1"
                                title="Mở đề bài lên xem ở chế độ chỉ đọc"
                              >
                                <i className="bi bi-eye" />
                                <span>Xem đề bài</span>
                              </Link>
                            )}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </Table>
              </div>
            )}
          </>
        )}
      </Card.Body>
    </Card>
  );
}

// ======================= Nhóm =======================

export function GroupsPage() {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const toast = useToast();
  const queryClient = useQueryClient();
  const list = useListQuery({ sortBy: "code", sortDir: "asc" });
  const query = useQuery({ queryKey: ["groups", list.params], queryFn: () => groupsApi.list(list.params) });
  const [form, setForm] = useState<{ code: string; name: string; description: string } | null>(null);
  const [deleting, setDeleting] = useState<Group | null>(null);

  const create = useMutation({
    mutationFn: () => groupsApi.create(form!),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["groups"] });
      void queryClient.invalidateQueries({ queryKey: ["sidebar-groups"] });
      setForm(null);
    },
  });

  const remove = useMutation({
    mutationFn: (g: Group) => groupsApi.remove(g.id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["groups"] });
      void queryClient.invalidateQueries({ queryKey: ["sidebar-groups"] });
      setDeleting(null);
      toast.success("Đã xóa lớp học thành công.");
    },
    onError: (e) => toast.error(e),
  });

  const columns: Column<Group>[] = [
    { key: "code", header: t("common.code"), sortKey: "code", render: (g) => <Link to={`/admin/groups/${g.id}`}>{g.code}</Link> },
    { key: "name", header: t("common.name"), sortKey: "name", render: (g) => g.name },
    { key: "members", header: "Thành viên", render: (g) => g.memberCount },
    { key: "status", header: t("common.status"), render: (g) => <ActiveBadge active={g.isActive} /> },
    {
      key: "actions",
      header: "",
      className: "text-end",
      render: (g) =>
        hasPermission(Permissions.GroupManage) && (
          <div className="d-inline-flex gap-2">
            <Button size="sm" variant="link" className="p-0 text-danger" onClick={() => setDeleting(g)}>
              {t("common.delete")}
            </Button>
          </div>
        ),
    },
  ];

  return (
    <>
      <PageHeader
        title={t("nav.groups")}
        actions={hasPermission(Permissions.GroupManage) && <Button onClick={() => setForm({ code: "", name: "", description: "" })}>{t("common.create")}</Button>}
      />
      <div className="mb-3" style={{ maxWidth: 400 }}>
        <SearchBox value={list.state.keyword ?? ""} onSearch={(keyword) => list.setFilter({ keyword })} placeholder="Tìm theo mã hoặc tên nhóm..." />
      </div>
      <DataTable data={query.data} columns={columns} rowKey={(g) => g.id} isLoading={query.isLoading} error={query.error} sort={list.state} onSort={list.toggleSort} onPage={list.setPage} />
      
      {/* Modal Tạo nhóm */}
      <Modal show={!!form} onHide={() => setForm(null)} centered>
        <Form
          onSubmit={(e) => {
            e.preventDefault();
            create.mutate();
          }}
        >
          <Modal.Header closeButton>
            <Modal.Title as="h2" className="h5">Tạo nhóm lớp học</Modal.Title>
          </Modal.Header>
          <Modal.Body>
            {create.error && <Alert variant="danger">{describeError(create.error)}</Alert>}
            {form && (
              <>
                <Form.Group className="mb-3" controlId="group-code">
                  <Form.Label>{t("common.code")} *</Form.Label>
                  <Form.Control
                    value={form.code}
                    required
                    placeholder="VD: 12A1-2026, LOP-TOAN-01"
                    onChange={(e) => setForm({ ...form, code: e.target.value })}
                  />
                </Form.Group>
                <Form.Group className="mb-3" controlId="group-name">
                  <Form.Label>{t("common.name")} *</Form.Label>
                  <Form.Control
                    value={form.name}
                    required
                    placeholder="VD: Lớp 12A1 (Niên khóa 2025-2026)"
                    onChange={(e) => setForm({ ...form, name: e.target.value })}
                  />
                </Form.Group>
                <Form.Group className="mb-3" controlId="group-description">
                  <Form.Label>{t("common.description")}</Form.Label>
                  <Form.Control
                    as="textarea"
                    rows={2}
                    value={form.description}
                    placeholder="Mô tả nhóm / lớp học (tùy chọn)"
                    onChange={(e) => setForm({ ...form, description: e.target.value })}
                  />
                </Form.Group>
              </>
            )}
          </Modal.Body>
          <Modal.Footer>
            <Button variant="secondary" onClick={() => setForm(null)}>{t("common.cancel")}</Button>
            <Button type="submit" disabled={create.isPending}>{t("common.create")}</Button>
          </Modal.Footer>
        </Form>
      </Modal>

      {/* Modal Xác nhận xóa */}
      <Modal show={!!deleting} onHide={() => setDeleting(null)} centered>
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">Xác nhận xóa lớp học</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          {deleting && (
            <div>
              <p>
                Bạn có chắc chắn muốn xóa lớp học <strong>{deleting.name}</strong> (<code>{deleting.code}</code>)?
              </p>
              {deleting.memberCount > 0 ? (
                <Alert variant="warning" className="mb-0">
                  Lớp học này đang có <strong>{deleting.memberCount}</strong> thành viên. Thao tác xóa sẽ giải phóng danh sách học viên và đề thi đã gán cho lớp này.
                </Alert>
              ) : (
                <p className="text-secondary small mb-0">Hành động này không thể hoàn tác.</p>
              )}
            </div>
          )}
        </Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" onClick={() => setDeleting(null)} disabled={remove.isPending}>
            {t("common.cancel")}
          </Button>
          <Button
            variant="danger"
            onClick={() => deleting && remove.mutate(deleting)}
            disabled={remove.isPending}
          >
            {remove.isPending ? "Đang xóa..." : t("common.delete")}
          </Button>
        </Modal.Footer>
      </Modal>
    </>
  );
}

export function GroupDetailPage() {
  const { t } = useTranslation();
  const { id = "" } = useParams();
  const navigate = useNavigate();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const canManage = hasPermission(Permissions.GroupManage);
  const group = useQuery({ queryKey: ["group", id], queryFn: () => groupsApi.get(id) });
  const list = useListQuery();
  const members = useQuery({ queryKey: ["group-members", id, list.params], queryFn: () => groupsApi.members(id, list.params) });
  const [search, setSearch] = useState("");
  const [deletingGroup, setDeletingGroup] = useState(false);

  const candidates = useQuery({
    queryKey: ["users", "candidates", search],
    queryFn: () => usersApi.list({ keyword: search, pageSize: 10, isActive: true }),
    enabled: canManage && search.length >= 2,
  });

  const change = useMutation({
    mutationFn: async (action: () => Promise<unknown>) => action(),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["group", id] });
      void queryClient.invalidateQueries({ queryKey: ["group-members", id] });
      toast.success(t("common.saved"));
    },
    onError: (e) => toast.error(e),
  });

  const removeGroup = useMutation({
    mutationFn: () => groupsApi.remove(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["groups"] });
      void queryClient.invalidateQueries({ queryKey: ["sidebar-groups"] });
      toast.success("Đã xóa lớp học thành công.");
      navigate("/admin/groups");
    },
    onError: (e) => toast.error(e),
  });

  const columns: Column<GroupMember>[] = [
    { key: "userName", header: t("auth.userNameOnly"), render: (m) => <Link to={`/admin/users/${m.userId}`}>{m.userName}</Link> },
    { key: "fullName", header: t("auth.fullName"), render: (m) => m.fullName },
    { key: "status", header: t("common.status"), render: (m) => <ActiveBadge active={m.isActive} /> },
    { key: "addedAt", header: "Ngày thêm", render: (m) => formatDateTime(m.addedAt) },
    {
      key: "actions",
      header: "",
      render: (m) =>
        canManage && (
          <Button size="sm" variant="outline-danger" onClick={() => change.mutate(() => groupsApi.removeMember(id, m.userId))}>
            {t("common.delete")}
          </Button>
        ),
    },
  ];

  if (group.error) {
    return <ErrorAlert error={group.error} />;
  }
  if (!group.data) {
    return <Loading />;
  }
  const g = group.data;

  return (
    <>
      <Link to="/admin/groups" className="small">← {t("nav.groups")}</Link>
      <PageHeader
        title={`${g.name} (${g.code})`}
        actions={
          canManage && (
            <div className="d-flex gap-2">
              <Button
                variant={g.isActive ? "outline-warning" : "outline-success"}
                onClick={() => change.mutate(() => groupsApi.update(id, { name: g.name, description: g.description, isActive: !g.isActive, rowVersion: g.rowVersion }))}
              >
                {g.isActive ? t("common.deactivate") : t("common.activate")}
              </Button>
              <Button variant="outline-danger" onClick={() => setDeletingGroup(true)}>
                {t("common.delete")}
              </Button>
            </div>
          )
        }
      >
        <ActiveBadge active={g.isActive} /> <span className="text-secondary small">{g.memberCount} thành viên</span>
      </PageHeader>

      {/* Modal Xác nhận xóa Group */}
      <Modal show={deletingGroup} onHide={() => setDeletingGroup(false)} centered>
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">Xác nhận xóa lớp học</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          <p>
            Bạn có chắc chắn muốn xóa lớp học <strong>{g.name}</strong> (<code>{g.code}</code>)?
          </p>
          <p className="text-secondary small mb-0">Hành động này sẽ giải phóng danh sách học viên và gán đề thi của lớp học này.</p>
        </Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" onClick={() => setDeletingGroup(false)} disabled={removeGroup.isPending}>
            {t("common.cancel")}
          </Button>
          <Button variant="danger" onClick={() => removeGroup.mutate()} disabled={removeGroup.isPending}>
            {removeGroup.isPending ? "Đang xóa..." : t("common.delete")}
          </Button>
        </Modal.Footer>
      </Modal>
      {canManage && (
        <Card className="mb-3">
          <Card.Body>
            <Form.Group controlId="member-search">
              <Form.Label>Thêm thành viên (nhập tên đăng nhập hoặc họ tên)</Form.Label>
              <Form.Control size="sm" value={search} onChange={(e) => setSearch(e.target.value)} />
            </Form.Group>
            {candidates.data && (
              <Table size="sm" responsive className="mt-2 mb-0">
                <tbody>
                  {candidates.data.items.map((u) => (
                    <tr key={u.id}>
                      <td>{u.userName}</td>
                      <td>{u.fullName}</td>
                      <td className="text-end">
                        <Button size="sm" onClick={() => change.mutate(() => groupsApi.addMembers(id, [u.id]))}>Thêm</Button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </Table>
            )}
          </Card.Body>
        </Card>
      )}
      <div className="d-flex justify-content-between align-items-center flex-wrap gap-2 mb-3">
        <h2 className="h6 mb-0">Danh sách thành viên</h2>
        <div style={{ maxWidth: 320 }}>
          <SearchBox value={list.state.keyword ?? ""} onSearch={(keyword) => list.setFilter({ keyword })} placeholder="Tìm thành viên theo mã, họ tên..." />
        </div>
      </div>
      <DataTable data={members.data} columns={columns} rowKey={(m) => m.userId} isLoading={members.isLoading} error={members.error} onPage={list.setPage} />
    </>
  );
}

// ======================= Vai trò & quyền =======================

export function RolesPage() {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const canManage = hasPermission(Permissions.RoleManage);
  const roles = useQuery({ queryKey: ["roles"], queryFn: rolesApi.list });
  const permissions = useQuery({ queryKey: ["permissions"], queryFn: rolesApi.permissions });
  // id có giá trị: sửa vai trò; không có: tạo mới
  const [editing, setEditing] = useState<{ id?: string; code: string; name: string; isActive: boolean } | null>(null);
  const change = useMutation({
    mutationFn: async (action: () => Promise<unknown>) => action(),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["roles"] });
      toast.success(t("common.saved"));
      setEditing(null);
    },
    onError: (e) => toast.error(e),
  });

  if (roles.error || permissions.error) {
    return <ErrorAlert error={roles.error ?? permissions.error} />;
  }
  if (!roles.data || !permissions.data) {
    return <Loading />;
  }

  return (
    <>
      <PageHeader title={t("nav.roles")} actions={canManage && <Button onClick={() => setEditing({ code: "", name: "", isActive: true })}>{t("common.create")}</Button>} />
      <div className="table-responsive">
        <Table size="sm" bordered className="align-middle">
          <thead>
            <tr>
              <th scope="col">Permission</th>
              {roles.data.map((r) => (
                <th key={r.id} scope="col" className="text-center">
                  <div>
                    {r.code}
                    {r.isSystem && <Badge bg="secondary" className="ms-1">hệ thống</Badge>}
                    {!r.isActive && <Badge bg="warning" text="dark" className="ms-1">{t("common.inactive")}</Badge>}
                  </div>
                  <div className="small fw-normal text-secondary">{r.name}</div>
                  {canManage && !r.isSystem && (
                    <Button size="sm" variant="link" className="p-0" aria-label={`${t("common.edit")} ${r.code}`}
                      onClick={() => setEditing({ id: r.id, code: r.code, name: r.name, isActive: r.isActive })}>
                      {t("common.edit")}
                    </Button>
                  )}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {permissions.data.map((p) => (
              <tr key={p.id}>
                <th scope="row" className="fw-normal">
                  <code>{p.code}</code> <span className="small text-secondary">{p.name}</span>
                </th>
                {roles.data.map((r) => {
                  const checked = r.permissions.includes(p.code);
                  return (
                    <td key={r.id} className="text-center">
                      <Form.Check
                        aria-label={`${r.code} — ${p.code}`}
                        checked={checked}
                        disabled={!canManage || r.code === "ADMIN" || change.isPending}
                        onChange={() => {
                          const ids = permissions.data.filter((x) => (x.code === p.code ? !checked : r.permissions.includes(x.code))).map((x) => x.id);
                          change.mutate(() => rolesApi.setPermissions(r.id, ids));
                        }}
                      />
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
        </Table>
      </div>
      <p className="small text-secondary">Vai trò ADMIN luôn có mọi quyền. Thay đổi có hiệu lực ngay với người dùng đang đăng nhập.</p>
      <Modal show={!!editing} onHide={() => setEditing(null)} centered>
        <Form
          onSubmit={(e) => {
            e.preventDefault();
            const role = editing!;
            change.mutate(() =>
              role.id
                ? rolesApi.update(role.id, { name: role.name, isActive: role.isActive })
                : rolesApi.create({ code: role.code, name: role.name, permissionIds: [] }),
            );
          }}
        >
          <Modal.Header closeButton>
            <Modal.Title as="h2" className="h5">{editing?.id ? `Sửa vai trò ${editing.code}` : "Tạo vai trò"}</Modal.Title>
          </Modal.Header>
          <Modal.Body>
            {editing && (
              <>
                <Form.Group className="mb-3" controlId="role-code">
                  <Form.Label>{t("roleForm.code")} *</Form.Label>
                  <Form.Control
                    value={editing.code}
                    required
                    disabled={!!editing.id}
                    placeholder="VD: KE_TOAN"
                    onChange={(e) => setEditing({ ...editing, code: e.target.value })}
                  />
                </Form.Group>
                <Form.Group className="mb-3" controlId="role-name">
                  <Form.Label>{t("roleForm.name")} *</Form.Label>
                  <Form.Control
                    value={editing.name}
                    required
                    onChange={(e) => setEditing({ ...editing, name: e.target.value })}
                  />
                </Form.Group>
                {editing.id && (
                  <Form.Check type="switch" id="role-active" label={t("common.active")} checked={editing.isActive}
                    onChange={(e) => setEditing({ ...editing, isActive: e.target.checked })} />
                )}
              </>
            )}
          </Modal.Body>
          <Modal.Footer>
            <Button variant="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</Button>
            <Button type="submit" disabled={change.isPending}>{t("common.save")}</Button>
          </Modal.Footer>
        </Form>
      </Modal>
    </>
  );
}
