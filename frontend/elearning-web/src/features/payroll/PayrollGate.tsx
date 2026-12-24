import { useEffect, useState, useSyncExternalStore, type FormEvent, type ReactNode } from "react";
import { Alert, Button, Card, Form, ListGroup, Modal, Spinner } from "react-bootstrap";
import { useMutation, useQuery, useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { payrollLockApi } from "../../services/api";
import { payrollLock } from "../../services/payrollLock";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useAuth } from "../auth/useAuth";
import { Permissions } from "../../constants/permissions";
import { useToast } from "../../components/common/toast";
import { cellSavesSettled } from "./useCellAutosave";
import type { PayrollLockUser, PayrollUnlock } from "../../types/api";

/** Khớp PayrollLockService.UnlockLifetime ở backend; hết hạn thì giấu số liệu dù chưa gọi API nào. */
const UNLOCK_MS = 30 * 60_000;
/** Chờ ô chấm công đang gõ tự lưu xong (PayrollPage tự lưu sau 700 ms) rồi mới bỏ token. */
const FLUSH_MS = 1000;
/** Còn lần lưu ô chấm công đang xếp hàng thì giữ token thêm, tối đa chừng này. */
const SAVE_WAIT_MS = 10_000;
/** Tăng mỗi lần vào / rời trang: vào lại trang thì lệnh khóa của lần rời trước hết hiệu lực. */
let visit = 0;

/** Chờ các lệnh lưu học phí / thu chi đang chạy hoặc đang xếp hàng ở trang Kế toán. */
async function mutationsSettled(queryClient: QueryClient) {
  while (queryClient.isMutating() > 0) await new Promise((resolve) => window.setTimeout(resolve, 100));
}

/** Khóa khi các ô đang sửa đã lưu xong. Đã khóa rồi mở lại (token mới) thì lệnh này hết hiệu lực. */
function lockAfterSaves(queryClient: QueryClient, stillWanted: () => boolean = () => true) {
  const token = payrollLock.token();
  const lock = () => {
    if (payrollLock.token() === token && stillWanted()) payrollLock.set(null);
  };
  window.setTimeout(() => void cellSavesSettled().then(() => mutationsSettled(queryClient)).then(lock), FLUSH_MS);
  window.setTimeout(lock, SAVE_WAIT_MS);
}

const open = (unlock: PayrollUnlock) => payrollLock.set(unlock.token);

/** Chặn trang lương / kế toán cho đến khi nhập mật khẩu cấp 2 (D-67, D-85). Server kiểm tra lại ở mọi endpoint. */
export function PayrollGate({ children }: { children: ReactNode }) {
  const unlocked = useSyncExternalStore(payrollLock.subscribe, payrollLock.isUnlocked);
  const queryClient = useQueryClient();

  // Rời trang được bảo vệ là khóa lại (chuyển thẳng giữa lương và kế toán thì không) (hoãn một nhịp để các ô đang chờ được lưu)
  useEffect(() => {
    visit++;
    return () => {
      const left = ++visit;
      lockAfterSaves(queryClient, () => visit === left);
    };
  }, [queryClient]);

  useEffect(() => {
    if (!unlocked) {
      // Bỏ số liệu lương và kế toán khỏi bộ nhớ khi khóa
      queryClient.removeQueries({ predicate: (q) => /^(payroll-|accounting|tuition)/.test(String(q.queryKey[0])) });
      return;
    }
    const timer = window.setTimeout(() => payrollLock.set(null), UNLOCK_MS);
    return () => window.clearTimeout(timer);
  }, [unlocked, queryClient]);

  if (!unlocked) {
    return <LockScreen />;
  }

  return (
    <>
      <UnlockedBar />
      {children}
    </>
  );
}

function LockScreen() {
  const { t } = useTranslation();
  const status = useQuery({ queryKey: ["payrollLockStatus"], queryFn: payrollLockApi.status, gcTime: 0 });

  if (status.isPending) return <Loading />;
  if (status.isError) return <ErrorAlert error={status.error} onRetry={() => void status.refetch()} />;

  const setup = !status.data.hasPassword;
  return (
    <Card className="mx-auto mt-4 shadow-sm" style={{ maxWidth: 420 }}>
      <Card.Body>
        <h1 className="h5 fw-bold">
          <i className="bi bi-shield-lock me-2" aria-hidden="true" />
          {t(setup ? "payrollLock.setupTitle" : "payrollLock.unlockTitle")}
        </h1>
        <p className="small text-secondary">{t(setup ? "payrollLock.setupHint" : "payrollLock.unlockHint")}</p>
        {setup ? <SetupForm /> : <UnlockForm />}
      </Card.Body>
    </Card>
  );
}

function PasswordField({
  id,
  label,
  value,
  onChange,
  hint,
}: {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  hint?: string;
}) {
  return (
    <Form.Group className="mb-3" controlId={id}>
      <Form.Label>{label}</Form.Label>
      {/* new-password: không để trình duyệt tự điền, vì tự điền thì lớp thứ hai mất tác dụng */}
      <Form.Control type="password" autoComplete="new-password" value={value} onChange={(e) => onChange(e.target.value)} required />
      {hint && <Form.Text>{hint}</Form.Text>}
    </Form.Group>
  );
}

function UnlockForm() {
  const { t } = useTranslation();
  const [password, setPassword] = useState("");
  const unlock = useMutation({ mutationFn: () => payrollLockApi.unlock(password), onSuccess: open });
  const submit = (e: FormEvent) => {
    e.preventDefault();
    unlock.mutate();
  };

  return (
    <Form onSubmit={submit}>
      {unlock.error && <Alert variant="danger">{unlock.error.message}</Alert>}
      <PasswordField id="payroll-password" label={t("payrollLock.password")} value={password} onChange={setPassword} />
      <Button type="submit" className="w-100" disabled={unlock.isPending}>
        {unlock.isPending && <Spinner size="sm" className="me-2" />}
        {t("payrollLock.unlockButton")}
      </Button>
      <p className="small text-secondary mt-3 mb-0">{t("payrollLock.forgot")}</p>
    </Form>
  );
}

function SetupForm() {
  const { t } = useTranslation();
  const [login, setLogin] = useState("");
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const setup = useMutation({ mutationFn: () => payrollLockApi.setup(login, password), onSuccess: open });
  const mismatch = confirm !== "" && confirm !== password;
  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (password === confirm) setup.mutate();
  };

  return (
    <Form onSubmit={submit}>
      {setup.error && <Alert variant="danger">{setup.error.message}</Alert>}
      <PasswordField id="payroll-login" label={t("payrollLock.loginPassword")} value={login} onChange={setLogin} />
      <PasswordField id="payroll-new" label={t("payrollLock.newPassword")} value={password} onChange={setPassword} hint={t("payrollLock.newPasswordHint")} />
      <PasswordField id="payroll-confirm" label={t("payrollLock.confirmPassword")} value={confirm} onChange={setConfirm} />
      {mismatch && <p className="small text-danger">{t("payrollLock.mismatch")}</p>}
      <Button type="submit" className="w-100" disabled={setup.isPending || mismatch}>
        {setup.isPending && <Spinner size="sm" className="me-2" />}
        {t("payrollLock.setupButton")}
      </Button>
    </Form>
  );
}

function UnlockedBar() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [manage, setManage] = useState(false);
  const [locking, setLocking] = useState(false);
  const lock = () => {
    setLocking(true);
    lockAfterSaves(queryClient);
  };

  return (
    <div className="d-flex flex-wrap align-items-center justify-content-end gap-2 mb-2">
      <span className="small text-secondary me-auto">
        <i className="bi bi-unlock me-1" aria-hidden="true" />
        {t("payrollLock.unlocked")}
      </span>
      <Button size="sm" variant="outline-secondary" onClick={() => setManage(true)} disabled={locking}>
        <i className="bi bi-key me-1" aria-hidden="true" />
        {t("payrollLock.manage")}
      </Button>
      <Button size="sm" variant="outline-primary" onClick={lock} disabled={locking}>
        <i className="bi bi-lock me-1" aria-hidden="true" />
        {t(locking ? "payrollLock.locking" : "payrollLock.lock")}
      </Button>
      <ManageModal show={manage} onHide={() => setManage(false)} />
    </div>
  );
}

function ManageModal({ show, onHide }: { show: boolean; onHide: () => void }) {
  const { t } = useTranslation();
  return (
    <Modal show={show} onHide={onHide} centered>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">{t("payrollLock.manage")}</Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <ChangeForm />
        <ResetSection />
      </Modal.Body>
    </Modal>
  );
}

/** Đặt lại cho người khác vẫn cần quyền lương. Chỉ dựng khi hộp thoại mở. */
function ResetSection() {
  const { hasPermission } = useAuth();
  if (!hasPermission(Permissions.PayrollManage)) return null;
  return (
    <>
      <hr />
      <OtherAdmins />
    </>
  );
}

function ChangeForm() {
  const { t } = useTranslation();
  const toast = useToast();
  const [current, setCurrent] = useState("");
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const change = useMutation({
    mutationFn: () => payrollLockApi.changePassword(current, password),
    onSuccess: (unlock) => {
      open(unlock);
      setCurrent("");
      setPassword("");
      setConfirm("");
      toast.success(t("payrollLock.changed"));
    },
  });
  const mismatch = confirm !== "" && confirm !== password;
  const submit = (e: FormEvent) => {
    e.preventDefault();
    if (password === confirm) change.mutate();
  };

  return (
    <Form onSubmit={submit}>
      <h3 className="h6 fw-bold">{t("payrollLock.changeTitle")}</h3>
      {change.error && <Alert variant="danger">{change.error.message}</Alert>}
      <PasswordField id="payroll-change-current" label={t("payrollLock.currentPassword")} value={current} onChange={setCurrent} />
      <PasswordField id="payroll-change-new" label={t("payrollLock.newPassword")} value={password} onChange={setPassword} hint={t("payrollLock.newPasswordHint")} />
      <PasswordField id="payroll-change-confirm" label={t("payrollLock.confirmPassword")} value={confirm} onChange={setConfirm} />
      {mismatch && <p className="small text-danger">{t("payrollLock.mismatch")}</p>}
      <Button type="submit" size="sm" disabled={change.isPending || mismatch}>
        {t("payrollLock.changeButton")}
      </Button>
    </Form>
  );
}

function OtherAdmins() {
  const { t } = useTranslation();
  const toast = useToast();
  const [target, setTarget] = useState<PayrollLockUser | null>(null);
  const users = useQuery({ queryKey: ["payroll-lock-users"], queryFn: payrollLockApi.users });
  const reset = useMutation({
    mutationFn: (user: PayrollLockUser) => payrollLockApi.reset(user.userId),
    onSuccess: (_, user) => {
      toast.success(t("payrollLock.resetDone", { name: user.fullName }));
      setTarget(null);
      void users.refetch();
    },
    onError: (e) => toast.error(e),
  });

  return (
    <>
      <h3 className="h6 fw-bold">{t("payrollLock.othersTitle")}</h3>
      <p className="small text-secondary">{t("payrollLock.othersHint")}</p>
      {users.data?.length === 0 && <p className="small mb-0">{t("payrollLock.othersEmpty")}</p>}
      <ListGroup>
        {users.data?.map((u) => (
          <ListGroup.Item key={u.userId} className="d-flex align-items-center justify-content-between gap-2">
            <span>
              {u.fullName} <span className="text-secondary small">({u.userName})</span>
            </span>
            <Button size="sm" variant="outline-danger" onClick={() => setTarget(u)}>
              {t("payrollLock.reset")}
            </Button>
          </ListGroup.Item>
        ))}
      </ListGroup>
      <ConfirmDialog
        show={target !== null}
        title={t("payrollLock.reset")}
        confirmText={t("payrollLock.reset")}
        busy={reset.isPending}
        onCancel={() => setTarget(null)}
        onConfirm={() => target && reset.mutate(target)}
      >
        {target && t("payrollLock.resetConfirm", { name: target.fullName })}
      </ConfirmDialog>
    </>
  );
}
