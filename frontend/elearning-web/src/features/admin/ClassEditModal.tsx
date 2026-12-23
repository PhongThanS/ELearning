import { useState } from "react";
import { Alert, Button, Form, Modal, Table } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { classesApi } from "../../services/api";
import { ApiError } from "../../services/apiClient";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { describeError } from "../../utils/errors";
import type { Classroom } from "../../types/api";
import { classCodeFromName } from "./classCode";
import "./classEdit.css";

const sameName = (a: string, b: string) => a.trim().toLocaleLowerCase("vi") === b.trim().toLocaleLowerCase("vi");

/**
 * Popup Chỉnh sửa lớp học (AC-118, theo file thiết kế): đổi tên, xóa có hỏi lại, tạo nhanh. Đổi tên không đổi mã lớp.
 * Lớp đang gán đề hoặc đã có buổi điểm danh thì server từ chối xóa và lý do hiện ngay trong popup.
 */
export function ClassEditModal({ onHide, onAllClasses }: { onHide: () => void; onAllClasses: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [error, setError] = useState<string | null>(null);
  const [newName, setNewName] = useState("");
  const query = useQuery({
    queryKey: ["classes", "edit-modal"],
    queryFn: () => classesApi.listAll({ isActive: true, sortBy: "code", sortDir: "asc" }),
  });
  const classes = query.data ?? [];

  // Tên, mã và số lớp hiện ở nhiều màn: bảng điểm, điểm danh, thanh bên, Tổng quan
  const refresh = () =>
    Promise.all(
      ["classes", "class", "attendance-classes", "attendance-session", "attendance-history", "gradebook", "dashboard-insights"].map((key) =>
        queryClient.invalidateQueries({ queryKey: [key] }),
      ),
    );

  /** Tên hợp lệ thì trả tên đã cắt khoảng trắng, không thì báo lỗi và trả null. */
  const validName = (value: string, ownId?: string): string | null => {
    const name = value.trim();
    const taken = classes.some((c) => c.id !== ownId && sameName(c.name, name));
    setError(!name ? t("classEdit.nameRequired") : taken ? t("classEdit.nameExists", { name }) : null);
    return name && !taken ? name : null;
  };

  const rename = useMutation({
    mutationFn: ({ c, name }: { c: Classroom; name: string }) =>
      classesApi.update(c.id, {
        name,
        schoolYear: c.schoolYear,
        startDate: c.startDate,
        endDate: c.endDate,
        description: c.description,
        homeroomTeacherId: c.homeroomTeacherId ?? null,
        isActive: c.isActive,
        rowVersion: c.rowVersion,
      }),
    onSuccess: (_, { c, name }) => {
      toast.success(t("classEdit.renamed", { from: c.name, to: name }));
      return refresh();
    },
    onError: (e) => {
      const conflict = e instanceof ApiError && e.code === "CONCURRENCY_CONFLICT";
      setError(conflict ? t("classEdit.conflict") : describeError(e));
      if (conflict) return refresh();
    },
  });
  const remove = useMutation({
    mutationFn: (c: Classroom) => classesApi.remove(c.id),
    onSuccess: (_, c) => {
      toast.success(t("classEdit.removed", { name: c.name }));
      return refresh();
    },
    onError: (e) => setError(describeError(e)),
  });
  const create = useMutation({
    mutationFn: ({ name, code }: { name: string; code: string }) =>
      classesApi.create({ code, name, schoolYear: null, startDate: null, endDate: null, description: null, homeroomTeacherId: null }),
    onSuccess: (_, { name }) => {
      setNewName("");
      toast.success(t("classEdit.created", { name }));
      return refresh();
    },
    onError: (e) => setError(describeError(e)),
  });
  const busy = rename.isPending || remove.isPending || create.isPending;

  const submitNew = () => {
    const name = validName(newName);
    if (!name) return;
    const code = classCodeFromName(name);
    if (code) create.mutate({ name, code });
    else setError(t("classEdit.nameNoCode"));
  };

  return (
    <Modal show onHide={onHide} size="lg" centered scrollable>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          {t("classEdit.title")}
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        {error && (
          <Alert variant="danger" dismissible onClose={() => setError(null)}>
            {error}
          </Alert>
        )}
        {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
        {query.isLoading && <Loading />}
        {query.data && (
          <Table size="sm" responsive className="align-middle ce-t mb-3">
            <thead>
              <tr>
                <th className="text-center" style={{ width: 56 }}>
                  {t("classEdit.colIndex")}
                </th>
                <th>{t("classEdit.colName")}</th>
                <th className="text-center" style={{ width: 80 }}>
                  {t("classEdit.colStudents")}
                </th>
                <th className="text-end" style={{ width: 230 }}>
                  {t("classEdit.colActions")}
                </th>
              </tr>
            </thead>
            <tbody>
              {classes.map((c, i) => (
                <ClassRow
                  // rowVersion mới (đổi tên xong, hoặc người khác vừa sửa) thì ô nhập lấy lại tên từ server
                  key={`${c.id}-${c.rowVersion}`}
                  index={i + 1}
                  classroom={c}
                  busy={busy}
                  onRename={(value) => {
                    const name = validName(value, c.id);
                    if (name && name !== c.name) rename.mutate({ c, name });
                  }}
                  onRemove={() => {
                    setError(null);
                    remove.mutate(c);
                  }}
                />
              ))}
            </tbody>
          </Table>
        )}
        <Form
          className="ce-new"
          onSubmit={(e) => {
            e.preventDefault();
            submitNew();
          }}
        >
          <Form.Label htmlFor="class-edit-new" className="fw-bold mb-0 me-2">
            {t("classEdit.newClass")}
          </Form.Label>
          <Form.Control
            id="class-edit-new"
            size="sm"
            maxLength={200}
            placeholder={t("classEdit.newPlaceholder")}
            value={newName}
            onChange={(e) => setNewName(e.target.value)}
          />
          <Button type="submit" size="sm" disabled={busy || !query.data}>
            <i className="bi bi-plus-lg me-1" aria-hidden="true" />
            {t("classEdit.create")}
          </Button>
        </Form>
      </Modal.Body>
      <Modal.Footer>
        <Button variant="link" className="me-auto" onClick={onAllClasses}>
          {t("classEdit.allClasses")}
        </Button>
        <Button variant="secondary" onClick={onHide}>
          {t("classEdit.done")}
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

function ClassRow({
  index,
  classroom,
  busy,
  onRename,
  onRemove,
}: {
  index: number;
  classroom: Classroom;
  busy: boolean;
  onRename: (name: string) => void;
  onRemove: () => void;
}) {
  const { t } = useTranslation();
  const [name, setName] = useState(classroom.name);
  const [confirming, setConfirming] = useState(false);
  return (
    <tr>
      <td className="text-center text-secondary">{index}</td>
      <td>
        <Form.Control
          size="sm"
          className="ce-in"
          maxLength={200}
          aria-label={`${t("classEdit.colName")} ${classroom.name}`}
          title={classroom.code}
          value={name}
          onChange={(e) => setName(e.target.value)}
          onKeyDown={(e) => e.key === "Enter" && !busy && onRename(name)}
        />
      </td>
      <td className="text-center">{classroom.studentCount}</td>
      <td className="text-end text-nowrap ce-actions">
        {confirming ? (
          <>
            <Button
              size="sm"
              variant="danger"
              className="me-1"
              disabled={busy}
              onClick={() => {
                setConfirming(false);
                onRemove();
              }}
            >
              {t("classEdit.confirmDelete")}
            </Button>
            <Button size="sm" variant="light" onClick={() => setConfirming(false)}>
              {t("common.cancel")}
            </Button>
          </>
        ) : (
          <>
            <Button size="sm" variant="outline-primary" className="me-1" disabled={busy} onClick={() => onRename(name)}>
              <i className="bi bi-check2 me-1" aria-hidden="true" />
              {t("classEdit.rename")}
            </Button>
            <Button size="sm" variant="outline-danger" disabled={busy} onClick={() => setConfirming(true)}>
              <i className="bi bi-trash me-1" aria-hidden="true" />
              {t("classEdit.delete")}
            </Button>
          </>
        )}
      </td>
    </tr>
  );
}
