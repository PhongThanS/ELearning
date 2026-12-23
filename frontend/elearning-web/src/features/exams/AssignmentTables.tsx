import { useRef, useState, type ReactNode } from "react";
import { Alert, Badge, Button, Card, Form, Table } from "react-bootstrap";
import { Link } from "react-router";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { classesApi, examsApi, usersApi } from "../../services/api";
import { toApiError } from "../../services/apiClient";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { SearchableSelect } from "../../components/common/SearchableSelect";
import { useToast } from "../../components/common/toast";
import { Permissions } from "../../constants/permissions";
import { describeError } from "../../utils/errors";
import { formatDateTime, utcIsoToVnLocal, vnLocalToUtcIso } from "../../utils/format";
import { useAuth } from "../auth/useAuth";
import type { AccessMode, AssignedClassroom, AssignedUser, Assignments, ExamDetail, ReviewPolicy } from "../../types/api";
import "./examPages.css";

const POLICIES: ReviewPolicy[] = ["NEVER", "AFTER_SUBMIT", "AFTER_EXAM_END", "AFTER_LAST_ATTEMPT"];
const NOTE_MAX = 500;
const SEARCH_SIZE = 20;

type ClassPatch = Partial<Pick<AssignedClassroom, "closeAt" | "reviewPolicy">>;
type UserPatch = Partial<Pick<AssignedUser, "closeAt" | "reviewPolicy" | "note">>;

/** Đáp án mức "Sau khi đề đóng" đang xem được: mọi giờ đóng đã qua và không còn ai đang làm (D-78). */
export function answersOpen(a: Assignments, now = Date.now()): boolean {
  return a.lastCloseAt !== null && Date.parse(a.lastCloseAt) <= now && a.inProgressCount === 0;
}

/** Giờ đóng này còn cho thi tiếp: để trống (không giới hạn) hoặc ở tương lai. */
const keepsOpen = (closeAt: string | null, now = Date.now()) => closeAt === null || Date.parse(closeAt) > now;

/**
 * "Lớp được gán" và "Người được gán" (D-78): mỗi dòng có giờ đóng và quyền xem lại riêng, gán / bỏ gán / sửa lưu ngay
 * từng dòng nên không đụng tới dòng khác và không làm mất nhóm đang gán (nhóm đang ẩn trên giao diện).
 */
export function AssignmentTables({
  exam,
  pendingAccessMode = null,
  onAccessSaved,
}: {
  exam: ExamDetail;
  /** Đã chọn "Chỉ người được gán" nhưng chờ gán người đầu tiên mới lưu. */
  pendingAccessMode?: AccessMode | null;
  onAccessSaved?: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const canAssign = hasPermission(Permissions.ExamAssign);
  const canUpdate = hasPermission(Permissions.ExamUpdate);
  const isPublic = (pendingAccessMode ?? exam.accessMode) === "PUBLIC";
  const key = ["assignments", exam.id];
  const query = useQuery({ queryKey: key, queryFn: () => examsApi.assignments(exam.id) });
  const [asking, setAsking] = useState<{ answer: (ok: boolean) => void } | null>(null);

  // scope: chạy lần lượt, để lần lưu sau dùng rowVersion mới mà lần trước vừa nhận
  const change = useMutation({
    scope: { id: `assignments-${exam.id}` },
    mutationFn: async (run: () => Promise<Assignments>) => {
      const data = await run();
      await queryClient.cancelQueries({ queryKey: key });
      queryClient.setQueryData(key, data);
    },
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: ["exam", exam.id] }),
    onError: (e) => {
      toast.error(e);
      // Người khác vừa sửa hoặc bỏ dòng này: lấy lại dữ liệu mới
      if (["CONCURRENCY_CONFLICT", "CLASSROOM_NOT_FOUND", "USER_NOT_FOUND"].includes(toApiError(e).code)) {
        void queryClient.invalidateQueries({ queryKey: key });
      }
    },
  });
  const apply = (run: () => Promise<Assignments>) => change.mutateAsync(run).then(() => true, () => false);
  const latest = () => queryClient.getQueryData<Assignments>(key);

  /** Đáp án đang mở mà sắp cho thêm người thi: hỏi trước, vì học viên khác có thể đã xem đáp án. */
  const confirmReopen = async (closeAt: string | null) => {
    const current = latest();
    if (isPublic || !current || !answersOpen(current) || !keepsOpen(closeAt)) return true;
    return new Promise<boolean>((resolve) =>
      setAsking({
        answer: (ok) => {
          setAsking(null);
          resolve(ok);
        },
      }),
    );
  };

  const patchClass = async (row: AssignedClassroom, patch: ClassPatch) => {
    if (patch.closeAt !== undefined && !(await confirmReopen(patch.closeAt ?? exam.endAt))) return false;
    const ok = await apply(() => {
      const { closeAt, reviewPolicy, rowVersion } = latest()?.classrooms.find((c) => c.id === row.id) ?? row;
      return examsApi.updateAssignedClassroom(exam.id, row.id, { closeAt, reviewPolicy, rowVersion, ...patch });
    });
    if (ok) toast.success(t("common.saved"));
    return ok;
  };
  const patchUser = async (row: AssignedUser, patch: UserPatch) => {
    if (patch.closeAt !== undefined && !(await confirmReopen(patch.closeAt ?? exam.endAt))) return false;
    const ok = await apply(() => {
      const { closeAt, reviewPolicy, note, rowVersion } = latest()?.users.find((u) => u.id === row.id) ?? row;
      return examsApi.updateAssignedUser(exam.id, row.id, { closeAt, reviewPolicy, note, rowVersion, ...patch });
    });
    if (ok) toast.success(t("common.saved"));
    return ok;
  };
  const assign = async (label: string, run: () => Promise<Assignments>) => {
    if (!(await confirmReopen(exam.endAt))) return false;
    const ok = await apply(run);
    if (!ok) return false;
    toast.success(t("examAssign.assigned", { name: label }));
    if (pendingAccessMode && pendingAccessMode !== exam.accessMode && (await apply(() => examsApi.setAccessMode(exam.id, pendingAccessMode)))) {
      void queryClient.invalidateQueries({ queryKey: ["exams"] });
      onAccessSaved?.();
      toast.success(t("examAssign.assignedOnlySaved"));
    }
    return true;
  };

  if (query.error && !query.data) {
    return <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />;
  }
  if (!query.data) {
    return <Loading />;
  }
  const data = query.data;
  const nobody = data.classrooms.length + data.users.length + data.groups.length === 0;
  const closeLock = isPublic ? t("examAssign.closePublic") : canUpdate ? null : t("examAssign.needUpdate");
  const inherit = exam.publishedReviewPolicy
    ? t("classReview.inheritNamed", { policy: t(`enums.reviewPolicy.${exam.publishedReviewPolicy}`) })
    : t("classReview.inherit");

  return (
    <section className="mt-3" aria-label={t("examAssign.sectionLabel")}>
      {pendingAccessMode === "ASSIGNED" && <Alert variant="warning" className="py-2 small">{t("examAssign.pendingHint")}</Alert>}
      {isPublic && <Alert variant="info" className="py-2 small">{t("examAssign.publicHint")}</Alert>}
      {!isPublic && nobody && <Alert variant="warning" className="py-2 small">{t("examAssign.nobody")}</Alert>}
      {data.groups.length > 0 && (
        <Alert variant="info" className="py-2 small">{t("examAssign.groupsHint", { groups: data.groups.map((g) => g.code).join(", ") })}</Alert>
      )}
      {!nobody && !isPublic && <AnswersOpenLine exam={exam} assignments={data} />}

      <Card className="asg-card mb-3">
        <AssignHeader title={t("examAssign.classesTitle")} count={t("examAssign.classCount", { count: data.classrooms.length })} hint={t("examAssign.classesHint")} />
        <div className="table-responsive table-stack table-card">
          <Table size="sm" hover>
            <thead>
              <tr>
                <th className="ps-3">{t("examAssign.class")}</th>
                <th className="text-center">{t("examAssign.students")}</th>
                <th>{t("examAssign.closeAt")}</th>
                <th>{t("examAssign.review")}</th>
                {canAssign && <th aria-label={t("examAssign.unassign")} />}
              </tr>
            </thead>
            <tbody>
              {data.classrooms.length === 0 && (
                <tr><td colSpan={5} className="text-center text-secondary py-3">{t("examAssign.noClasses")}</td></tr>
              )}
              {data.classrooms.map((c) => (
                <tr key={c.id}>
                  <td className="ps-3" data-label={t("examAssign.class")}>
                    <span><b>{c.code}</b><span className="d-block small text-secondary">{c.name}</span></span>
                  </td>
                  <td className="text-center" data-label={t("examAssign.students")}>{c.studentCount}</td>
                  <td data-label={t("examAssign.closeAt")}>
                    <CloseAtInput label={t("examAssign.closeOf", { name: c.code })} value={c.closeAt} locked={closeLock} placeholder={closeHint(exam.endAt, t("examAssign.unlimited"), t("classReview.inherit"))}
                      onSave={(closeAt) => patchClass(c, { closeAt })} />
                  </td>
                  <td data-label={t("examAssign.review")}>
                    <PolicySelect label={t("classReview.select", { code: c.code })} value={c.reviewPolicy} inherit={inherit} locked={!canUpdate} onSave={(reviewPolicy) => patchClass(c, { reviewPolicy })} />
                    <PolicyWarning exam={exam} policy={c.reviewPolicy} closeAt={c.closeAt} />
                  </td>
                  {canAssign && (
                    <td className="text-center">
                      <UnassignButton label={c.code} onClick={() => apply(() => examsApi.unassignClassroom(exam.id, c.id))} />
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </Table>
        </div>
        <p className="asg-note px-3 my-2">{t("examAssign.rulesHint")}</p>
        {canAssign && (
          <AddClass
            assigned={data.classrooms.map((c) => c.id)}
            onAdd={(id, code) => assign(code, () => examsApi.assignClassroom(exam.id, id))}
          />
        )}
      </Card>

      <Card className="asg-card mb-3">
        <AssignHeader title={t("examAssign.usersTitle")} count={t("examAssign.userCount", { count: data.users.length })} hint={t("examAssign.usersHint")} />
        <div className="table-responsive table-stack table-card">
          <Table size="sm" hover>
            <thead>
              <tr>
                <th className="ps-3 text-center">{t("examAssign.index")}</th>
                <th>{t("examAssign.user")}</th>
                <th className="text-center">{t("examAssign.class")}</th>
                <th>{t("examAssign.closeAt")}</th>
                <th>{t("examAssign.review")}</th>
                <th>{t("examAssign.note")}</th>
                {canAssign && <th aria-label={t("examAssign.unassign")} />}
              </tr>
            </thead>
            <tbody>
              {data.users.length === 0 && (
                <tr><td colSpan={7} className="text-center text-secondary py-3">{t("examAssign.noUsers")}</td></tr>
              )}
              {data.users.map((u, i) => (
                <tr key={u.id}>
                  <td className="ps-3 text-center text-secondary" data-label={t("examAssign.index")}>{i + 1}</td>
                  <td data-label={t("examAssign.user")}>
                    <span><span className="fw-semibold">{u.fullName || u.userName}</span><code className="d-block small text-secondary">{u.userName}</code></span>
                  </td>
                  <td className="text-center" data-label={t("examAssign.class")}>{u.classCodes.join(", ") || "—"}</td>
                  <td data-label={t("examAssign.closeAt")}>
                    <CloseAtInput label={t("examAssign.closeOf", { name: u.userName })} value={u.closeAt} locked={closeLock}
                      placeholder={u.classCodes.length > 0 ? t("examAssign.inheritClass") : closeHint(exam.endAt, t("examAssign.unlimited"), t("classReview.inherit"))}
                      onSave={(closeAt) => patchUser(u, { closeAt })} />
                  </td>
                  <td data-label={t("examAssign.review")}>
                    <PolicySelect label={t("examAssign.reviewOf", { name: u.userName })} value={u.reviewPolicy} inherit={u.classCodes.length > 0 ? t("examAssign.inheritClass") : inherit} locked={!canUpdate}
                      onSave={(reviewPolicy) => patchUser(u, { reviewPolicy })} />
                    <PolicyWarning exam={exam} policy={u.reviewPolicy} closeAt={u.closeAt} />
                  </td>
                  <td data-label={t("examAssign.note")}>
                    <NoteInput key={u.note ?? ""} label={t("examAssign.noteOf", { name: u.userName })} value={u.note} locked={!canUpdate} onSave={(note) => patchUser(u, { note })} />
                  </td>
                  {canAssign && (
                    <td className="text-center">
                      <UnassignButton label={u.userName} onClick={() => apply(() => examsApi.unassignUser(exam.id, u.id))} />
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </Table>
        </div>
        {canAssign && (
          <AddUser assigned={data.users.map((u) => u.id)} onAdd={(id, name) => assign(name, () => examsApi.assignUser(exam.id, id))} />
        )}
      </Card>

      <ConfirmDialog show={asking !== null} title={t("examAssign.reopenTitle")} body={t("examAssign.reopenBody")} variant="warning"
        onCancel={() => asking?.answer(false)} onConfirm={() => asking?.answer(true)} />
    </section>
  );
}

const closeHint = (endAt: string | null, unlimited: string, inherit: string) => `${inherit}: ${endAt ? formatDateTime(endAt) : unlimited}`;

function AssignHeader({ title, count, hint }: { title: string; count: string; hint: string }) {
  return (
    <Card.Body className="pb-2 flex-grow-0">
      <div className="d-flex align-items-center gap-2 flex-wrap">
        <h2 className="h6 mb-0">
          {title}
          <Badge bg="primary-subtle" text="primary-emphasis" className="ms-1">{count}</Badge>
        </h2>
        <span className="asg-note ms-auto">{hint}</span>
      </div>
    </Card.Body>
  );
}

/** Lúc nào học viên chọn mức "Sau khi đề đóng" xem được đáp án (AC-223). */
function AnswersOpenLine({ exam, assignments }: { exam: ExamDetail; assignments: Assignments }) {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const { lastCloseAt, inProgressCount } = assignments;
  let text: ReactNode;
  if (lastCloseAt === null) {
    text = t("examAssign.answersNoClose");
  } else if (!keepsOpen(lastCloseAt) && inProgressCount > 0) {
    text = (
      <>
        {t("examAssign.answersWaiting", { count: inProgressCount })}
        {hasPermission(Permissions.AttemptView) && (
          <>{" "}<Link to={`/admin/exams/${exam.id}/results?tab=attempts`}>{t("examAssign.openAttempts")}</Link></>
        )}
      </>
    );
  } else {
    text = t("examAssign.answersFrom", { time: formatDateTime(lastCloseAt) });
  }
  return (
    <p className="small text-secondary mb-2" role="status">
      <i className="bi bi-info-circle me-1" aria-hidden="true" />
      {text}
    </p>
  );
}

function PolicyWarning({ exam, policy, closeAt }: { exam: ExamDetail; policy: ReviewPolicy | null; closeAt: string | null }) {
  const { t } = useTranslation();
  const text =
    policy === "AFTER_SUBMIT" && exam.maxAttempts > 1 && exam.kind !== "PRACTICE"
      ? t("classReview.retakeWarning")
      : policy === "AFTER_LAST_ATTEMPT" && exam.kind !== "PRACTICE"
        ? t("examAssign.lastAttemptWarning")
        : policy === "AFTER_EXAM_END" && !exam.endAt && !closeAt
          ? t("classReview.noEndWarning")
          : null;
  return text && <div className="small text-warning-emphasis text-wrap">{text}</div>;
}

function PolicySelect({
  label,
  value,
  inherit,
  locked,
  onSave,
}: {
  label: string;
  value: ReviewPolicy | null;
  inherit: string;
  locked: boolean;
  onSave: (value: ReviewPolicy | null) => Promise<boolean>;
}) {
  const { t } = useTranslation();
  // Hiện ngay lựa chọn mới trong lúc lưu; lưu hỏng thì bỏ, ô trở về giá trị cũ
  const [saving, setSaving] = useState<{ value: ReviewPolicy | null } | null>(null);
  const shown = saving ? saving.value : value;
  return (
    <Form.Select
      size="sm"
      className={`asg-rv ${shown === "AFTER_SUBMIT" ? "on" : shown === "NEVER" ? "off" : ""}`}
      aria-label={label}
      disabled={locked}
      value={shown ?? ""}
      onChange={(e) => {
        const next = { value: (e.target.value || null) as ReviewPolicy | null };
        setSaving(next);
        void onSave(next.value).finally(() => setSaving((current) => (current === next ? null : current)));
      }}
    >
      <option value="">{inherit}</option>
      {POLICIES.map((p) => (
        <option key={p} value={p}>{t(`enums.reviewPolicy.${p}`)}</option>
      ))}
    </Form.Select>
  );
}

/** Lưu khi rời ô hoặc Enter: ô ngày giờ báo thay đổi sau từng chữ số nên không lưu theo từng lần đổi. */
function CloseAtInput({
  label,
  value,
  locked,
  placeholder,
  onSave,
}: {
  label: string;
  value: string | null;
  /** Lý do khóa ô; null = sửa được. */
  locked: string | null;
  placeholder: string;
  onSave: (value: string | null) => Promise<boolean>;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const initial = utcIsoToVnLocal(value);
  const saving = useRef(false);
  const commit = async (input: HTMLInputElement) => {
    if (saving.current) return;
    // Nhập dở (vd. chưa đủ giờ phút) thì value cũng rỗng: không được hiểu là xóa giờ
    if (input.validity.badInput) {
      toast.error(t("examAssign.closeInvalid"));
      input.value = initial;
      return;
    }
    if (input.value === initial) return;
    saving.current = true;
    if (!(await onSave(vnLocalToUtcIso(input.value)))) input.value = initial;
    saving.current = false;
  };
  return (
    <span className="d-block" title={locked ?? undefined}>
      <Form.Control
        key={initial}
        type="datetime-local"
        size="sm"
        className="asg-dt"
        aria-label={label}
        disabled={locked !== null}
        defaultValue={initial}
        onBlur={(e) => void commit(e.currentTarget as HTMLInputElement)}
        onKeyDown={(e) => {
          if (e.key === "Enter") {
            e.preventDefault();
            void commit(e.currentTarget as HTMLInputElement);
          }
        }}
      />
      {!value && <span className="asg-note d-block">{placeholder}</span>}
    </span>
  );
}

function NoteInput({ label, value, locked, onSave }: { label: string; value: string | null; locked: boolean; onSave: (value: string | null) => Promise<boolean> }) {
  const { t } = useTranslation();
  const [text, setText] = useState(value ?? "");
  const commit = async () => {
    const next = text.trim() || null;
    if (next === value) {
      setText(value ?? "");
      return;
    }
    if (!(await onSave(next))) setText(value ?? "");
  };
  return (
    <Form.Control size="sm" className="asg-user-note" maxLength={NOTE_MAX} aria-label={label} placeholder={t("examAssign.notePlaceholder")} disabled={locked} value={text}
      onChange={(e) => setText(e.target.value)}
      onBlur={() => void commit()}
      onKeyDown={(e) => {
        if (e.key === "Enter") e.currentTarget.blur();
      }} />
  );
}

function UnassignButton({ label, onClick }: { label: string; onClick: () => Promise<boolean> }) {
  const { t } = useTranslation();
  const [busy, setBusy] = useState(false);
  return (
    <Button size="sm" variant="outline-danger" className="asg-unassign py-0" title={t("examAssign.unassign")} aria-label={t("examAssign.unassignOf", { name: label })} disabled={busy}
      onClick={() => {
        setBusy(true);
        void onClick().finally(() => setBusy(false));
      }}>
      <i className="bi bi-x-lg" aria-hidden="true" />
    </Button>
  );
}

function AddClass({ assigned, onAdd }: { assigned: string[]; onAdd: (id: string, code: string) => Promise<boolean> }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [keyword, setKeyword] = useState("");
  const [picked, setPicked] = useState<{ value: string; label: string; code: string } | null>(null);
  const classes = useQuery({
    queryKey: ["classes", "picker", keyword],
    queryFn: () => classesApi.list({ keyword, pageSize: 100, isActive: true }),
  });
  const found = (classes.data?.items ?? []).filter((c) => !assigned.includes(c.id)).map((c) => ({ value: c.id, label: c.name, code: c.code }));
  // Lớp đang chọn vẫn hiện tên dù từ khóa đã đổi
  const options = picked && !found.some((o) => o.value === picked.value) ? [picked, ...found] : found;
  const add = () => {
    if (!picked) return;
    if (assigned.includes(picked.value)) {
      toast.info(t("examAssign.classExists"));
      setPicked(null);
      return;
    }
    const target = picked;
    // Bỏ chọn ngay để gán tiếp lớp khác khi mạng chậm; gán hỏng thì chọn lại
    setPicked(null);
    void onAdd(target.value, target.code).then((ok) => !ok && setPicked((current) => current ?? target));
  };
  return (
    <div className="asg-add">
      <div className="asg-pick">
        <SearchableSelect id="assign-class" size="sm" value={picked?.value ?? ""} options={options} loading={classes.isFetching} placeholder={t("examAssign.pickClass")} onSearch={setKeyword}
          onChange={(value) => setPicked(options.find((o) => o.value === value) ?? null)} />
      </div>
      <Button size="sm" disabled={!picked} onClick={add}>
        <i className="bi bi-plus-lg me-1" aria-hidden="true" />
        {t("examAssign.assignClass")}
      </Button>
      {classes.error && <span className="small text-danger" role="alert">{describeError(classes.error)}</span>}
    </div>
  );
}

const same = (a: string, b: string) => a.normalize("NFC").trim().toLowerCase() === b.normalize("NFC").trim().toLowerCase();

/** Gán khi khớp đúng tên đăng nhập, hoặc khớp họ tên của đúng một người; còn lại phải bấm chọn trong danh sách. */
function AddUser({ assigned, onAdd }: { assigned: string[]; onAdd: (id: string, name: string) => Promise<boolean> }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [text, setText] = useState("");
  const [message, setMessage] = useState("");
  const keyword = text.trim();
  const [listed, setListed] = useState<{ id: string; userName: string; fullName: string }[] | null>(null);

  const add = async (u: { id: string; userName: string; fullName: string }) => {
    if (assigned.includes(u.id)) {
      toast.info(t("examAssign.userExists"));
      return;
    }
    if (await onAdd(u.id, u.fullName || u.userName)) {
      setText("");
      setListed(null);
      setMessage("");
    }
  };
  const find = useMutation({
    mutationFn: (q: string) => usersApi.list({ keyword: q, pageSize: SEARCH_SIZE, roleCode: "STUDENT", isActive: true }),
    onSuccess: (page, q) => {
      setMessage("");
      setListed(null);
      const byUserName = page.items.find((u) => same(u.userName, q));
      const byName = page.items.filter((u) => same(u.fullName, q));
      const complete = page.totalCount <= page.items.length;
      if (byUserName) {
        void add(byUserName);
      } else if (byName.length === 1 && complete) {
        void add(byName[0]!);
      } else if (page.items.length === 0) {
        setMessage(t("examAssign.userNotFound"));
      } else {
        setListed(page.items);
        setMessage(t(complete ? "examAssign.pickUser" : "examAssign.pickUserMore"));
      }
    },
    onError: (e) => toast.error(e),
  });

  return (
    <div className="asg-add">
      <Form.Control
        size="sm"
        className="asg-pick"
        aria-label={t("examAssign.userPlaceholder")}
        placeholder={t("examAssign.userPlaceholder")}
        value={text}
        onChange={(e) => {
          setText(e.target.value);
          setListed(null);
          setMessage("");
        }}
        onKeyDown={(e) => {
          if (e.key === "Enter" && !e.nativeEvent.isComposing) {
            e.preventDefault();
            if (keyword && !find.isPending) find.mutate(keyword);
          }
        }}
      />
      <Button size="sm" disabled={!keyword || find.isPending} onClick={() => find.mutate(keyword)}>
        <i className="bi bi-person-plus me-1" aria-hidden="true" />
        {t("examAssign.assignUser")}
      </Button>
      <span className="asg-note ms-auto">
        <i className="bi bi-info-circle me-1" aria-hidden="true" />
        {t("examAssign.studentHint")}
      </span>
      {message && <div className="w-100 small text-danger-emphasis" role="status">{message}</div>}
      {listed && (
        <ul className="list-unstyled w-100 mb-0">
          {listed.map((u) => (
            <li key={u.id}>
              <Button size="sm" variant="link" className="px-0 text-start" onClick={() => void add(u)}>
                + {u.fullName} <code>{u.userName}</code>
              </Button>
              {assigned.includes(u.id) && <span className="small text-secondary ms-2">{t("examAssign.alreadyAssigned")}</span>}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
