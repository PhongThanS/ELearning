import { useState } from "react";
import { Badge, Button, Col, Form, ListGroup, Modal, Row, Spinner } from "react-bootstrap";
import { useSearchParams } from "react-router";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { practiceRoomApi } from "../../services/api";
import { PageHeader } from "../../components/common/DataTable";
import { ConfirmDialog, Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import type { PracticeSection } from "../../types/api";
import { ExamPickerModal } from "./ExamPickerModal";
import { SectionExamList } from "./SectionExamList";
import { invalidatePracticeRoom, moveItem } from "./practiceRoomLogic";

const NAME_MAX = 100;
const DESCRIPTION_MAX = 500;

/** Quản lý Phòng luyện (D-49): các mục bên trái (điện thoại: ô chọn), đề của mục đang chọn bên phải. */
export function PracticeRoomAdminPage() {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [params, setParams] = useSearchParams();
  const [form, setForm] = useState<{ section: PracticeSection | null; parent?: PracticeSection } | null>(null);
  const [picking, setPicking] = useState(false);
  const [deleting, setDeleting] = useState<PracticeSection | null>(null);

  const query = useQuery({ queryKey: ["practice-sections"], queryFn: practiceRoomApi.sections });
  const sections = query.data ?? [];
  const roots = sections.filter((s) => s.parentId === null);
  const childrenOf = (id: string) => sections.filter((s) => s.parentId === id);
  // Thứ tự hiển thị: mỗi mục gốc kèm các mục con ngay bên dưới
  const tree = roots.flatMap((r) => [r, ...childrenOf(r.id)]);
  const selected = tree.find((s) => s.id === params.get("section")) ?? tree[0];
  const siblings = selected ? (selected.parentId === null ? roots : childrenOf(selected.parentId)) : [];
  const parentOfSelected = selected?.parentId ? sections.find((s) => s.id === selected.parentId) : undefined;
  const selectedChildren = selected ? childrenOf(selected.id) : [];
  const selectedIndex = selected ? siblings.indexOf(selected) : -1;
  const select = (id: string) => setParams({ section: id }, { replace: true });

  const reorder = useMutation({
    mutationFn: ({ ids, parentId }: { ids: string[]; parentId: string | null }) => practiceRoomApi.reorder(ids, parentId),
    onError: (error) => toast.error(error),
    onSettled: () => invalidatePracticeRoom(queryClient),
  });
  const toggle = useMutation({
    mutationFn: (section: PracticeSection) =>
      practiceRoomApi.update(section.id, {
        name: section.name,
        description: section.description,
        isActive: !section.isActive,
        rowVersion: section.rowVersion,
      }),
    onSuccess: () => toast.success(t("common.saved")),
    onError: (error) => toast.error(error),
    onSettled: () => invalidatePracticeRoom(queryClient),
  });
  const remove = useMutation({
    mutationFn: (id: string) => practiceRoomApi.remove(id),
    onSuccess: () => toast.success(t("practiceRoom.sectionDeleted")),
    onError: (error) => toast.error(error),
    onSettled: () => {
      setDeleting(null);
      invalidatePracticeRoom(queryClient);
    },
  });

  const shift = (delta: -1 | 1) =>
    selected && reorder.mutate({ ids: moveItem(siblings, selectedIndex, delta).map((s) => s.id), parentId: selected.parentId });

  return (
    <>
      <PageHeader
        title={t("practiceRoom.title")}
        actions={
          <Button variant="outline-primary" onClick={() => setForm({ section: null })}>
            <i className="bi bi-folder-plus me-1" aria-hidden="true" />
            {t("practiceRoom.addSection")}
          </Button>
        }
      >
        <p className="text-secondary small mb-0">{t("practiceRoom.intro")}</p>
        <p className="text-secondary small mb-0">{t("practiceRoom.accessNote")}</p>
      </PageHeader>

      {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
      {query.isLoading && <Loading />}
      {query.data && sections.length === 0 && <Empty text={t("practiceRoom.noSections")} />}

      {selected && (
        <Row className="g-3">
          <Col lg={3}>
            <Form.Select
              className="d-lg-none"
              aria-label={t("practiceRoom.selectSection")}
              value={selected.id}
              onChange={(e) => select(e.target.value)}
            >
              {tree.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.parentId ? "— " : ""}{s.name} ({s.examCount}){s.isActive ? "" : ` — ${t("practiceRoom.hiddenBadge")}`}
                </option>
              ))}
            </Form.Select>
            <ListGroup className="d-none d-lg-flex" aria-label={t("practiceRoom.sections")}>
              {tree.map((s) => (
                <ListGroup.Item
                  key={s.id}
                  action
                  as="button"
                  type="button"
                  active={s.id === selected.id}
                  aria-current={s.id === selected.id ? "true" : undefined}
                  className={`d-flex justify-content-between align-items-center gap-2${s.parentId ? " ps-4" : ""}`}
                  onClick={() => select(s.id)}
                >
                  <span className="text-break">
                    {s.name}
                    {!s.isActive && (
                      <i className="bi bi-eye-slash ms-2" title={t("practiceRoom.hiddenBadge")} aria-label={t("practiceRoom.hiddenBadge")} />
                    )}
                  </span>
                  <Badge pill bg="light" text="dark" className="border">
                    {s.examCount}
                  </Badge>
                </ListGroup.Item>
              ))}
            </ListGroup>
          </Col>

          <Col lg={9} className="min-w-0">
            <div className="d-flex flex-wrap justify-content-between align-items-start gap-2 mb-3">
              <div className="min-w-0">
                {parentOfSelected && <div className="small text-secondary">{t("practiceRoom.childOf", { name: parentOfSelected.name })}</div>}
                <h2 className="h5 mb-0">
                  {selected.name}
                  {!selected.isActive && (
                    <Badge bg="secondary" className="ms-2 align-middle">
                      {t("practiceRoom.hiddenBadge")}
                    </Badge>
                  )}
                </h2>
                {selected.description && <p className="small text-secondary mb-0">{selected.description}</p>}
              </div>
              <div className="d-flex flex-wrap gap-1">
                {selected.parentId === null && (
                  <Button size="sm" variant="outline-primary" onClick={() => setForm({ section: null, parent: selected })}>
                    <i className="bi bi-diagram-2 me-1" aria-hidden="true" />
                    {t("practiceRoom.addChild")}
                  </Button>
                )}
                <Button size="sm" onClick={() => setPicking(true)}>
                  <i className="bi bi-plus-lg me-1" aria-hidden="true" />
                  {t("practiceRoom.addExams")}
                </Button>
                <IconButton
                  icon="bi-arrow-up"
                  label={t("practiceRoom.moveSectionUp")}
                  disabled={reorder.isPending || selectedIndex <= 0}
                  onClick={() => shift(-1)}
                />
                <IconButton
                  icon="bi-arrow-down"
                  label={t("practiceRoom.moveSectionDown")}
                  disabled={reorder.isPending || selectedIndex >= siblings.length - 1}
                  onClick={() => shift(1)}
                />
                <IconButton
                  icon={selected.isActive ? "bi-eye-slash" : "bi-eye"}
                  label={t(selected.isActive ? "practiceRoom.hide" : "practiceRoom.show")}
                  disabled={toggle.isPending}
                  onClick={() => toggle.mutate(selected)}
                />
                <IconButton icon="bi-pencil" label={t("practiceRoom.editSection")} onClick={() => setForm({ section: selected, parent: parentOfSelected })} />
                <IconButton
                  icon="bi-trash"
                  variant="outline-danger"
                  label={t(selectedChildren.length > 0 ? "practiceRoom.deleteHasChildren" : "practiceRoom.deleteSection")}
                  disabled={selectedChildren.length > 0}
                  onClick={() => setDeleting(selected)}
                />
              </div>
            </div>
            <SectionExamList key={selected.id} section={selected} onAdd={() => setPicking(true)} />
          </Col>
        </Row>
      )}

      {form && (
        <SectionFormModal
          section={form.section}
          parent={form.parent}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            select(saved.id);
          }}
        />
      )}
      {picking && selected && <ExamPickerModal section={selected} onClose={() => setPicking(false)} />}
      <ConfirmDialog
        show={deleting !== null}
        title={t("practiceRoom.deleteSection")}
        body={t("practiceRoom.deleteSectionBody", { name: deleting?.name ?? "", count: deleting?.examCount ?? 0 })}
        confirmText={t("common.delete")}
        variant="danger"
        busy={remove.isPending}
        onCancel={() => setDeleting(null)}
        onConfirm={() => deleting && remove.mutate(deleting.id)}
      />
    </>
  );
}

function IconButton({
  icon,
  label,
  variant = "outline-secondary",
  disabled,
  onClick,
}: {
  icon: string;
  label: string;
  variant?: string;
  disabled?: boolean;
  onClick: () => void;
}) {
  return (
    <Button size="sm" variant={variant} aria-label={label} title={label} disabled={disabled} onClick={onClick}>
      <i className={`bi ${icon}`} aria-hidden="true" />
    </Button>
  );
}

function SectionFormModal({
  parent,
  section,
  onClose,
  onSaved,
}: {
  section: PracticeSection | null;
  parent?: PracticeSection;
  onClose: () => void;
  onSaved: (section: PracticeSection) => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [name, setName] = useState(section?.name ?? "");
  const [description, setDescription] = useState(section?.description ?? "");
  const [isActive, setIsActive] = useState(section?.isActive ?? true);

  const save = useMutation({
    mutationFn: () => {
      const body = { name: name.trim(), description: description.trim() || null, isActive, parentId: parent?.id ?? null };
      return section
        ? practiceRoomApi.update(section.id, { name: body.name, description: body.description, isActive, rowVersion: section.rowVersion })
        : practiceRoomApi.create(body);
    },
    onSuccess: (saved) => {
      toast.success(t(section ? "common.saved" : "practiceRoom.sectionCreated"));
      invalidatePracticeRoom(queryClient);
      onSaved(saved);
    },
    onError: () => invalidatePracticeRoom(queryClient),
  });

  return (
    <Modal show onHide={onClose} centered>
      <Form
        onSubmit={(e) => {
          e.preventDefault();
          if (name.trim()) {
            save.mutate();
          }
        }}
      >
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">
            {t(section ? "practiceRoom.editSection" : "practiceRoom.addSection")}
          </Modal.Title>
        </Modal.Header>
        <Modal.Body>
          <ErrorAlert error={save.error} />
          {parent && (
            <p className="small text-secondary">{t("practiceRoom.childOf", { name: parent.name })}</p>
          )}
          <Form.Group className="mb-3" controlId="section-name">
            <Form.Label>{t("practiceRoom.sectionName")} *</Form.Label>
            <Form.Control autoFocus required maxLength={NAME_MAX} value={name} onChange={(e) => setName(e.target.value)} />
          </Form.Group>
          <Form.Group className="mb-3" controlId="section-description">
            <Form.Label>{t("practiceRoom.sectionDescription")}</Form.Label>
            <Form.Control
              as="textarea"
              rows={2}
              maxLength={DESCRIPTION_MAX}
              value={description}
              onChange={(e) => setDescription(e.target.value)}
            />
          </Form.Group>
          <Form.Check
            type="switch"
            id="section-active"
            label={t("practiceRoom.visible")}
            checked={isActive}
            onChange={(e) => setIsActive(e.target.checked)}
          />
        </Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" onClick={onClose}>
            {t("common.cancel")}
          </Button>
          <Button type="submit" disabled={!name.trim() || save.isPending}>
            {save.isPending && <Spinner animation="border" size="sm" className="me-2" />}
            {t("common.save")}
          </Button>
        </Modal.Footer>
      </Form>
    </Modal>
  );
}
