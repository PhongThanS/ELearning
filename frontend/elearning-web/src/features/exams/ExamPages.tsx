import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { Alert, Badge, Button, Card, Col, Form, ListGroup, Modal, Row, Table, Tab, Tabs } from "react-bootstrap";
import { Link, useNavigate, useParams } from "react-router";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { examsApi, classesApi, groupsApi, questionsApi, usersApi, type ExamDetailsBody } from "../../services/api";
import { toApiError } from "../../services/apiClient";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { examStatusVariant } from "../../constants/ui";
import { useToast } from "../../components/common/toast";
import { describeError } from "../../utils/errors";
import { DataTable, PageHeader, Pager, SearchBox, type Column } from "../../components/common/DataTable";
import { SearchableSelect } from "../../components/common/SearchableSelect";
import { useListQuery } from "../../hooks/useListQuery";
import { useActiveCategories } from "../../hooks/useCategories";
import { formatDateTime, formatNumber, markdownExcerpt, utcIsoToVnLocal, vnLocalToUtcIso } from "../../utils/format";
import { Permissions } from "../../constants/permissions";
import { Features } from "../../constants/features";
import { NameCell } from "../../components/common/TableCells";
import { useAuth } from "../auth/useAuth";
import { BulkDeleteExamsModal } from "./BulkDeleteExamsModal";
import { AudiencePicker, type AudienceClass } from "./AudiencePicker";
import { ClassReviewPolicies } from "./ClassReviewPolicies";
import type { AccessMode, ExamDetail, ExamKind, ExamListItem, RetakeScoringPolicy, ReviewPolicy, ScoreVisibility } from "../../types/api";

export function ExamsPage() {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const list = useListQuery();
  const query = useQuery({ queryKey: ["exams", list.params], queryFn: () => examsApi.list(list.params) });
  const categories = useActiveCategories();
  const [creating, setCreating] = useState(false);
  // Chọn nhiều đề để xóa (D-54); giữ lựa chọn khi chuyển trang
  const canDelete = hasPermission(Permissions.ExamDelete);
  const [selected, setSelected] = useState<Set<string>>(() => new Set());
  const [bulkDeleting, setBulkDeleting] = useState(false);
  const pageIds = (query.data?.items ?? []).map((e) => e.id);
  const pageAllChecked = pageIds.length > 0 && pageIds.every((id) => selected.has(id));
  const pageSomeChecked = pageIds.some((id) => selected.has(id));
  const toggle = (ids: string[], on: boolean) =>
    setSelected((prev) => {
      const next = new Set(prev);
      ids.forEach((id) => (on ? next.add(id) : next.delete(id)));
      return next;
    });

  const selectColumn: Column<ExamListItem> = {
    key: "select",
    className: "text-center",
    header: (
      <Form.Check
        aria-label="Chọn tất cả đề trên trang"
        checked={pageAllChecked}
        ref={(el: HTMLInputElement | null) => {
          if (el) el.indeterminate = !pageAllChecked && pageSomeChecked;
        }}
        disabled={pageIds.length === 0}
        onChange={() => toggle(pageIds, !pageAllChecked)}
      />
    ),
    render: (e) => <Form.Check aria-label={`Chọn đề ${e.code}`} checked={selected.has(e.id)} onChange={(ev) => toggle([e.id], ev.target.checked)} />,
  };

  const columns: Column<ExamListItem>[] = [
    ...(canDelete ? [selectColumn] : []),
    {
      // Tên đề (bấm để mở) + mã bên dưới; đề luyện ghi chữ; màn hẹp kèm chuyên đề và người thi
      key: "name",
      header: "Đề thi",
      sortKey: "name",
      className: "cell-content",
      render: (e) => (
        <NameCell
          to={`/admin/exams/${e.id}`}
          title={e.name}
          name={<span className="cell-clamp-2">{e.name}</span>}
          code={e.code}
          separator={false}
          meta={
            <>
              {e.kind === "PRACTICE" && <> · Đề luyện</>}
              <span className="d-xxl-none">
                {e.categoryName && <> · {e.categoryName}</>} · {t(`enums.accessMode.${e.accessMode}`)}
              </span>
            </>
          }
        />
      ),
    },
    { key: "category", header: t("nav.categories"), className: "cell-min-8 d-none d-xxl-table-cell", render: (e) => e.categoryName ?? <span className="text-secondary">—</span> },
    { key: "status", header: t("common.status"), render: (e) => <Badge bg={examStatusVariant[e.status]}>{t(`enums.examStatus.${e.status}`)}</Badge> },
    {
      key: "window",
      header: "Khung giờ",
      sortKey: "startAt",
      className: "small text-nowrap",
      render: (e) =>
        e.startAt || e.endAt ? (
          <>
            <div>Từ {formatDateTime(e.startAt)}</div>
            <div>Đến {formatDateTime(e.endAt)}</div>
          </>
        ) : (
          <span className="text-secondary">Không giới hạn</span>
        ),
    },
    {
      key: "version",
      header: "Phiên bản",
      className: "text-nowrap",
      render: (e) => (
        <>
          {e.publishedVersionNumber ? `v${e.publishedVersionNumber}` : <span className="text-secondary">—</span>}
          {e.hasDraftVersion && <span className="cell-tag ms-1">nháp</span>}
        </>
      ),
    },
    { key: "access", header: "Người thi", className: "text-nowrap d-none d-xxl-table-cell", render: (e) => t(`enums.accessMode.${e.accessMode}`) },
    { key: "attempts", header: "Lượt thi", className: "text-center", render: (e) => e.attemptCount },
  ];

  return (
    <>
      <PageHeader title={t("nav.exams")} actions={hasPermission(Permissions.ExamCreate) && <Button onClick={() => setCreating(true)}>{t("common.create")}</Button>} />
      <Row className="g-2 mb-3">
        <Col md={5}>
          <SearchBox value={list.state.keyword ?? ""} onSearch={(keyword) => list.setFilter({ keyword })} placeholder="Tìm theo mã hoặc tên đề thi..." />
        </Col>
        <Col md={4}>
          <SearchableSelect
            size="sm"
            value={String(list.state.categoryId ?? "")}
            onChange={(val) => list.setFilter({ categoryId: val })}
            options={(categories.data?.items ?? []).map((c) => ({ value: c.id, label: c.name, code: c.code }))}
            placeholder="Tất cả chuyên đề"
            searchPlaceholder="Tìm theo mã hoặc tên chuyên đề..."
            clearable={true}
          />
        </Col>
        <Col md={3}>
          <Form.Select size="sm" aria-label={t("common.status")} value={String(list.state.status ?? "")} onChange={(e) => list.setFilter({ status: e.target.value })}>
            <option value="">{t("common.all")}</option>
            {(["DRAFT", "PUBLISHED", "CLOSED"] as const).map((s) => (
              <option key={s} value={s}>{t(`enums.examStatus.${s}`)}</option>
            ))}
          </Form.Select>
        </Col>
      </Row>
      {canDelete && selected.size > 0 && (
        <Alert variant="secondary" className="d-flex flex-wrap align-items-center gap-2 py-2">
          <span>
            Đã chọn <strong>{selected.size}</strong> đề thi
          </span>
          <Button size="sm" variant="danger" onClick={() => setBulkDeleting(true)}>
            <i className="bi bi-trash me-1" aria-hidden="true" />
            Xóa {selected.size} đề đã chọn
          </Button>
          <Button size="sm" variant="link" className="p-0" onClick={() => setSelected(new Set())}>
            Bỏ chọn
          </Button>
        </Alert>
      )}
      <DataTable data={query.data} columns={columns} rowKey={(e) => e.id} isLoading={query.isLoading} error={query.error} sort={list.state} onSort={list.toggleSort} onPage={list.setPage} />
      <CreateExamModal show={creating} onHide={() => setCreating(false)} />
      <BulkDeleteExamsModal
        examIds={[...selected]}
        show={bulkDeleting}
        onHide={() => setBulkDeleting(false)}
        onDeleted={() => {
          setBulkDeleting(false);
          setSelected(new Set());
        }}
      />
    </>
  );
}

interface ExamForm {
  code: string;
  name: string;
  description: string;
  instructions: string;
  startAt: string;
  endAt: string;
  maxAttempts: number;
  accessMode: AccessMode;
  retakeScoringPolicy: RetakeScoringPolicy;
  /** "" = không gắn chuyên đề. */
  categoryId: string;
  kind: ExamKind;
}

const toBody = (f: ExamForm): ExamDetailsBody => ({
  code: f.code,
  name: f.name,
  description: f.description || null,
  instructions: f.instructions || null,
  startAt: vnLocalToUtcIso(f.startAt),
  endAt: vnLocalToUtcIso(f.endAt),
  maxAttempts: f.maxAttempts,
  accessMode: f.accessMode,
  retakeScoringPolicy: f.retakeScoringPolicy,
  categoryId: f.categoryId || null,
  kind: f.kind,
});

function ExamFields({
  form,
  set,
  errors,
  codeEditable,
  kindLocked = false,
  onAccessModeChange,
  accessField,
}: {
  form: ExamForm;
  set: (p: Partial<ExamForm>) => void;
  errors: Record<string, string>;
  codeEditable: boolean;
  /** Đề đã mở (D-33): không đổi loại đề. */
  kindLocked?: boolean;
  /** Có thì đổi "Người được thi" được lưu ngay (trang chi tiết đề), không chờ bấm Lưu. */
  onAccessModeChange?: (mode: AccessMode) => void;
  /** Thay ô "Người được thi" mặc định (popup tạo đề chọn luôn lớp). */
  accessField?: ReactNode;
}) {
  const { t } = useTranslation();
  const categories = useActiveCategories();
  const practice = form.kind === "PRACTICE";
  return (
    <Row className="g-2">
      <Col md={12}>
        <Form.Label className="mb-1">Loại đề *</Form.Label>
        <div className="d-flex flex-wrap gap-2">
          {(
            [
              ["GRADED", "Đề tính điểm", "Giới hạn số lượt và thời gian làm bài như hiện tại."],
              ["PRACTICE", "Đề luyện", "Làm đi làm lại không giới hạn, không tính giờ."],
            ] as const
          ).map(([value, title, detail]) => (
            <label
              key={value}
              htmlFor={`exam-kind-${value}`}
              className={`choice-card border rounded p-2 flex-grow-1 ${form.kind === value ? "bg-primary-subtle" : ""} ${kindLocked && form.kind !== value ? "opacity-50" : ""}`}
              style={{ cursor: kindLocked ? "not-allowed" : "pointer", minWidth: 220 }}
            >
              <Form.Check
                type="radio"
                id={`exam-kind-${value}`}
                name="exam-kind"
                disabled={kindLocked}
                checked={form.kind === value}
                onChange={() => set({ kind: value })}
                label={<span className="fw-semibold">{title}</span>}
              />
              <div className="small text-secondary ms-4">{detail}</div>
            </label>
          ))}
        </div>
        {kindLocked && (
          <Form.Text className="text-secondary">
            <i className="bi bi-lock me-1" aria-hidden="true" />
            Đề đã mở nên không đổi được loại đề.
          </Form.Text>
        )}
      </Col>
      <Col md={4}>
        <Form.Group controlId="exam-code">
          <Form.Label>{t("common.code")} *</Form.Label>
          <Form.Control
            value={form.code}
            disabled={!codeEditable}
            isInvalid={!!errors.code}
            placeholder="VD: TOAN-12-HK1, DE-THI-01"
            onChange={(e) => set({ code: e.target.value })}
          />
          <Form.Control.Feedback type="invalid">{errors.code}</Form.Control.Feedback>
        </Form.Group>
      </Col>
      <Col md={8}>
        <Form.Group controlId="exam-name">
          <Form.Label>{t("common.name")} *</Form.Label>
          <Form.Control
            value={form.name}
            isInvalid={!!errors.name}
            placeholder="VD: Kiểm tra giữa kỳ môn Toán 12"
            onChange={(e) => set({ name: e.target.value })}
          />
          <Form.Control.Feedback type="invalid">{errors.name}</Form.Control.Feedback>
        </Form.Group>
      </Col>
      <Col md={12}>
        <Form.Group controlId="exam-category">
          <Form.Label>Chuyên đề của đề</Form.Label>
          <SearchableSelect
            id="exam-category"
            value={form.categoryId}
            onChange={(val) => set({ categoryId: val })}
            options={(categories.data?.items ?? []).map((c) => ({ value: c.id, label: `${c.name} (${c.totalQuestionCount ?? c.questionCount} câu)`, code: c.code }))}
            placeholder="-- Không gắn chuyên đề (lấy câu từ mọi chuyên đề) --"
            searchPlaceholder="Tìm theo mã hoặc tên chuyên đề..."
            clearable={true}
          />
          {errors.categoryId && <div className="invalid-feedback d-block">{errors.categoryId}</div>}
          <Form.Text>Chọn chuyên đề thì mọi câu hỏi trong đề phải thuộc chuyên đề này. Có thể để trống.</Form.Text>
        </Form.Group>
      </Col>
      <Col md={12}>
        <Form.Group controlId="exam-description">
          <Form.Label>{t("common.description")}</Form.Label>
          <Form.Control as="textarea" rows={2} value={form.description} onChange={(e) => set({ description: e.target.value })} />
        </Form.Group>
      </Col>
      <Col md={12}>
        <Form.Group controlId="exam-instructions">
          <Form.Label>Hướng dẫn làm bài (Markdown)</Form.Label>
          <Form.Control as="textarea" rows={3} value={form.instructions} onChange={(e) => set({ instructions: e.target.value })} />
        </Form.Group>
      </Col>
      <Col md={6}>
        <Form.Group controlId="exam-start">
          <Form.Label>Mở lúc (giờ Việt Nam)</Form.Label>
          <Form.Control type="datetime-local" value={form.startAt} onChange={(e) => set({ startAt: e.target.value })} />
        </Form.Group>
      </Col>
      <Col md={6}>
        <Form.Group controlId="exam-end">
          <Form.Label>Đóng lúc (giờ Việt Nam)</Form.Label>
          <Form.Control type="datetime-local" value={form.endAt} isInvalid={!!errors.endAt} onChange={(e) => set({ endAt: e.target.value })} />
          <Form.Control.Feedback type="invalid">{errors.endAt}</Form.Control.Feedback>
        </Form.Group>
      </Col>
      <Col md={4}>
        <Form.Group controlId="exam-attempts">
          <Form.Label>Số lượt thi</Form.Label>
          {practice ? (
            <Form.Control value="Không giới hạn" disabled readOnly />
          ) : (
            <Form.Control type="number" min={1} max={50} value={form.maxAttempts} isInvalid={!!errors.maxAttempts} onChange={(e) => set({ maxAttempts: Number(e.target.value) })} />
          )}
          <Form.Control.Feedback type="invalid">{errors.maxAttempts}</Form.Control.Feedback>
        </Form.Group>
      </Col>
      <Col md={4}>
        {accessField ?? (
          <Form.Group controlId="exam-access">
            <Form.Label>Người được thi</Form.Label>
            <Form.Select
              value={form.accessMode}
              onChange={(e) => (onAccessModeChange ? onAccessModeChange(e.target.value as AccessMode) : set({ accessMode: e.target.value as AccessMode }))}
            >
              {(["ASSIGNED", "PUBLIC"] as const).map((m) => (
                <option key={m} value={m}>{t(`enums.accessMode.${m}`)}</option>
              ))}
            </Form.Select>
          </Form.Group>
        )}
      </Col>
      <Col md={4}>
        <Form.Group controlId="exam-retake">
          <Form.Label>Điểm khi thi nhiều lượt</Form.Label>
          <Form.Select value={form.retakeScoringPolicy} onChange={(e) => set({ retakeScoringPolicy: e.target.value as RetakeScoringPolicy })}>
            {(["LATEST", "HIGHEST"] as const).map((m) => (
              <option key={m} value={m}>{t(`enums.retakeScoringPolicy.${m}`)}</option>
            ))}
          </Form.Select>
        </Form.Group>
      </Col>
    </Row>
  );
}

export interface VersionSettingsValue {
  durationMinutes: number;
  passPercentage: number | null;
  scoreVisibility: ScoreVisibility;
  reviewPolicy: ReviewPolicy;
  shuffleQuestions: boolean;
  shuffleOptions: boolean;
  hintsEnabled: boolean;
  maxHints: number | null;
}

export function VersionSettingsFields({
  value,
  onChange,
  disabled,
  practice,
}: {
  value: VersionSettingsValue;
  onChange: (v: typeof value) => void;
  disabled?: boolean;
  /** Đề luyện (D-33): không tính giờ, thời lượng không áp dụng. */
  practice?: boolean;
}) {
  const { t } = useTranslation();
  return (
    <Row className="g-2">
      <Col md={3}>
        <Form.Group controlId="v-duration">
          <Form.Label>Thời lượng (phút)</Form.Label>
          {practice ? (
            <>
              <Form.Control value="Không tính giờ" disabled readOnly />
              <Form.Text>Đề luyện không giới hạn thời gian làm bài.</Form.Text>
            </>
          ) : (
            <>
          <Form.Control
            type="number"
            min={0}
            max={600}
            disabled={disabled || value.durationMinutes === 0}
            value={value.durationMinutes === 0 ? 0 : value.durationMinutes}
            onChange={(e) => onChange({ ...value, durationMinutes: Math.max(0, Number(e.target.value)) })}
          />
          <Form.Check
            type="checkbox"
            id="v-untimed"
            className="small mt-1 text-primary fw-semibold"
            label="Đề không tính thời gian (Luyện tập)"
            checked={value.durationMinutes === 0}
            disabled={disabled}
            onChange={(e) => onChange({ ...value, durationMinutes: e.target.checked ? 0 : 60 })}
          />
            </>
          )}
        </Form.Group>
      </Col>
      <Col md={3}>
        <Form.Group controlId="v-pass">
          <Form.Label>Tỉ lệ đạt (%)</Form.Label>
          <Form.Control
            type="number"
            min={0}
            max={100}
            disabled={disabled}
            value={value.passPercentage ?? ""}
            placeholder="Không xét"
            onChange={(e) => onChange({ ...value, passPercentage: e.target.value === "" ? null : Number(e.target.value) })}
          />
        </Form.Group>
      </Col>
      <Col md={3}>
        <Form.Group controlId="v-score">
          <Form.Label>Hiển thị điểm</Form.Label>
          <Form.Select disabled={disabled} value={value.scoreVisibility} onChange={(e) => onChange({ ...value, scoreVisibility: e.target.value as ScoreVisibility })}>
            {(["IMMEDIATE", "AFTER_EXAM_END", "HIDDEN"] as const).map((m) => (
              <option key={m} value={m}>{t(`enums.scoreVisibility.${m}`)}</option>
            ))}
          </Form.Select>
        </Form.Group>
      </Col>
      <Col md={3}>
        <Form.Group controlId="v-review">
          <Form.Label>Xem lại bài & đáp án</Form.Label>
          <Form.Select disabled={disabled} value={value.reviewPolicy} onChange={(e) => onChange({ ...value, reviewPolicy: e.target.value as ReviewPolicy })}>
            {(["NEVER", "AFTER_SUBMIT", "AFTER_EXAM_END", "AFTER_LAST_ATTEMPT"] as const).map((m) => (
              <option key={m} value={m}>{t(`enums.reviewPolicy.${m}`)}</option>
            ))}
          </Form.Select>
        </Form.Group>
      </Col>
      <Col md={12}>
        <Form.Check inline type="switch" id="v-shuffle-questions" label="Xáo thứ tự câu hỏi (trong từng phần)" disabled={disabled}
          checked={value.shuffleQuestions} onChange={(e) => onChange({ ...value, shuffleQuestions: e.target.checked })} />
        <Form.Check inline type="switch" id="v-shuffle-options" label="Xáo thứ tự đáp án (câu chọn một / chọn nhiều)" disabled={disabled}
          checked={value.shuffleOptions} onChange={(e) => onChange({ ...value, shuffleOptions: e.target.checked })} />
        <Form.Text className="d-block">Mỗi lượt thi có thứ tự riêng, cố định từ lúc bắt đầu; điểm không phụ thuộc thứ tự.</Form.Text>
      </Col>
      {practice && (
        <>
          <Col md={12}>
            <Form.Check type="switch" id="v-hints" label="Cho học sinh dùng gợi ý" disabled={disabled}
              checked={value.hintsEnabled} onChange={(e) => onChange({ ...value, hintsEnabled: e.target.checked, maxHints: null })} />
          </Col>
          {value.hintsEnabled && (
            <Col md={4}>
              <Form.Group controlId="v-max-hints">
                <Form.Label>Số gợi ý được dùng khi đang làm bài</Form.Label>
                <Form.Control type="number" min={1} max={500} disabled={disabled} placeholder="Không giới hạn"
                  value={value.maxHints ?? ""}
                  onChange={(e) => onChange({ ...value, maxHints: e.target.value === "" ? null : Number(e.target.value) })} />
                <Form.Text>Để trống: không giới hạn. Xem lại sau khi nộp thì hiện hết gợi ý.</Form.Text>
              </Form.Group>
            </Col>
          )}
        </>
      )}
    </Row>
  );
}

export function CreateExamModal({ show, onHide }: { show: boolean; onHide: () => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const toast = useToast();
  const { hasPermission } = useAuth();
  const canAssign = hasPermission(Permissions.ExamAssign);
  const [activeTab, setActiveTab] = useState<string>("info");
  const [audience, setAudience] = useState<AudienceClass[]>([]);
  const [form, setForm] = useState<ExamForm>({
    code: "",
    name: "",
    description: "",
    instructions: "",
    startAt: "",
    endAt: "",
    maxAttempts: 1,
    accessMode: "ASSIGNED",
    retakeScoringPolicy: "LATEST",
    categoryId: "",
    kind: "GRADED",
  });
  const [settings, setSettings] = useState<VersionSettingsValue>({
    durationMinutes: 60, passPercentage: 50, scoreVisibility: "IMMEDIATE", reviewPolicy: "NEVER", shuffleQuestions: false, shuffleOptions: false,
    hintsEnabled: true, maxHints: null,
  });
  const [errors, setErrors] = useState<Record<string, string>>({});

  // Ngân hàng câu hỏi để chọn khi tạo đề thi
  const [selectedQuestionIds, setSelectedQuestionIds] = useState<string[]>([]);
  const [customScore, setCustomScore] = useState<string>("");
  const qList = useListQuery({ isActive: "true", pageSize: 10 });
  const categoriesQuery = useActiveCategories();
  const questionsQuery = useQuery({
    queryKey: ["questions", "create-modal", qList.params],
    queryFn: () => questionsApi.list(qList.params),
    enabled: show,
  });

  const create = useMutation({
    mutationFn: async () => {
      const exam = await examsApi.create({ ...toBody(form), ...settings });
      if (selectedQuestionIds.length > 0 && exam.draftVersionId) {
        await examsApi.addQuestions(
          exam.id,
          exam.draftVersionId,
          selectedQuestionIds,
          customScore ? Number(customScore) : null
        );
      }
      // Đề đã tạo xong: gán lớp lỗi thì chỉ báo, không để bấm lại rồi sinh đề trùng
      if (canAssign && form.accessMode === "ASSIGNED" && audience.length > 0) {
        try {
          await examsApi.setAssignments(exam.id, { groupIds: [], userIds: [], classroomIds: audience.map((c) => c.id) });
        } catch (e) {
          toast.error(e);
        }
      }
      return exam;
    },
    onSuccess: (exam) => {
      toast.success(
        selectedQuestionIds.length > 0
          ? `Đã tạo đề thi và thêm ${selectedQuestionIds.length} câu hỏi từ ngân hàng câu hỏi!`
          : t("common.saved")
      );
      navigate(`/admin/exams/${exam.id}/versions/${exam.draftVersionId}`);
    },
    onError: (e) => setErrors(toApiError(e).fieldErrors()),
  });

  return (
    <Modal show={show} onHide={onHide} size="xl" centered>
      <Form
        onSubmit={(e) => {
          e.preventDefault();
          setErrors({});
          create.mutate();
        }}
      >
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">Tạo đề thi mới</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          {create.error && <Alert variant="danger">{describeError(create.error)}</Alert>}

          <Tabs activeKey={activeTab} onSelect={(k) => setActiveTab(k ?? "info")} className="mb-3">
            <Tab eventKey="info" title="1. Thông tin chung & Cấu hình">
              <ExamFields
                form={form}
                set={(p) => {
                  // Đổi chuyên đề của đề: lọc ngân hàng theo chuyên đề mới và bỏ các câu đã chọn (có thể khác chuyên đề)
                  if (p.categoryId !== undefined && p.categoryId !== form.categoryId) {
                    qList.setFilter({ categoryId: p.categoryId });
                    setSelectedQuestionIds([]);
                  }
                  setForm({ ...form, ...p });
                }}
                errors={errors}
                codeEditable
                accessField={
                  canAssign ? (
                    <AudiencePicker
                      accessMode={form.accessMode}
                      classes={audience}
                      onChange={(accessMode, classes) => {
                        setForm((f) => ({ ...f, accessMode }));
                        setAudience(classes);
                      }}
                    />
                  ) : undefined
                }
              />
              <hr />
              <VersionSettingsFields value={settings} onChange={setSettings} practice={form.kind === "PRACTICE"} />
            </Tab>

            <Tab
              eventKey="questions"
              title={
                <span>
                  2. Lấy câu hỏi từ Ngân hàng{" "}
                  {selectedQuestionIds.length > 0 && (
                    <Badge bg="primary" pill className="ms-1">
                      {selectedQuestionIds.length}
                    </Badge>
                  )}
                </span>
              }
            >
              {/* Bộ lọc ngân hàng câu hỏi */}
              <div className="bg-light p-3 rounded mb-3 border">
                <Row className="g-2 align-items-center">
                  <Col md={4}>
                    <Form.Label className="small fw-bold mb-1">Lọc theo chuyên đề</Form.Label>
                    <SearchableSelect
                      size="sm"
                      disabled={!!form.categoryId}
                      value={String(qList.state.categoryId ?? "")}
                      onChange={(val) => qList.setFilter({ categoryId: val })}
                      options={(categoriesQuery.data?.items ?? []).map((c) => ({
                        value: c.id,
                        label: `${c.name} (${c.totalQuestionCount ?? c.questionCount} câu)`,
                        code: c.code,
                      }))}
                      placeholder="-- Tất cả chuyên đề --"
                      searchPlaceholder="Tìm theo mã hoặc tên chuyên đề..."
                      clearable={true}
                    />
                  </Col>
                  <Col md={4}>
                    <Form.Label className="small fw-bold mb-1">Tìm kiếm nội dung / mã</Form.Label>
                    <SearchBox
                      value={qList.state.keyword ?? ""}
                      onSearch={(keyword) => qList.setFilter({ keyword })}
                      placeholder="Nhập mã hoặc từ khóa nội dung..."
                    />
                  </Col>
                  <Col md={2}>
                    <Form.Label className="small fw-bold mb-1">Loại câu</Form.Label>
                    <Form.Select
                      size="sm"
                      value={String(qList.state.questionType ?? "")}
                      onChange={(e) => qList.setFilter({ questionType: e.target.value })}
                    >
                      <option value="">Tất cả loại</option>
                      <option value="SINGLE_CHOICE">Trắc nghiệm 1 đáp án</option>
                      <option value="MULTIPLE_CHOICE">Nhiều đáp án</option>
                      <option value="TRUE_FALSE">Đúng / Sai đa mệnh đề</option>
                      <option value="FILL_IN">Điền khuyết (ô vuông)</option>
                    </Form.Select>
                  </Col>
                  <Col md={2}>
                    <Form.Label className="small fw-bold mb-1">Độ khó</Form.Label>
                    <Form.Select
                      size="sm"
                      value={String(qList.state.difficulty ?? "")}
                      onChange={(e) => qList.setFilter({ difficulty: e.target.value })}
                    >
                      <option value="">Tất cả độ khó</option>
                      <option value="LEVEL1">Mức 1</option>
                      <option value="LEVEL2">Mức 2</option>
                      <option value="LEVEL3">Mức 3</option>
                      <option value="LEVEL4">Mức 4</option>
                      <option value="LEVEL5">Mức 5</option>
                      <option value="LEVEL6">Mức 6</option>
                      <option value="LEVEL7">Mức 7</option>
                      <option value="LEVEL8">Mức 8</option>
                      <option value="LEVEL9">Mức 9</option>
                      <option value="LEVEL10">Mức 10</option>
                    </Form.Select>
                  </Col>
                </Row>
              </div>

              {/* Thanh thao tác chọn nhanh */}
              <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-2 p-2 bg-primary-subtle rounded border border-primary-subtle">
                <div className="d-flex align-items-center gap-2">
                  <Button
                    size="sm"
                    variant="outline-primary"
                    onClick={() => {
                      const pageIds = questionsQuery.data?.items.map((q) => q.id) ?? [];
                      const next = Array.from(new Set([...selectedQuestionIds, ...pageIds]));
                      setSelectedQuestionIds(next);
                    }}
                  >
                    ✓ Chọn tất cả trên trang
                  </Button>
                  <Button
                    size="sm"
                    variant="outline-secondary"
                    disabled={selectedQuestionIds.length === 0}
                    onClick={() => setSelectedQuestionIds([])}
                  >
                    Bỏ chọn tất cả
                  </Button>
                  <span className="small fw-bold text-primary">
                    Đã chọn: {selectedQuestionIds.length} câu hỏi
                  </span>
                </div>
                <div className="d-flex align-items-center gap-2">
                  <span className="small text-secondary">Điểm mỗi câu:</span>
                  <Form.Control
                    size="sm"
                    type="number"
                    min={0.25}
                    max={100}
                    step={0.25}
                    style={{ width: 110 }}
                    placeholder="Mặc định"
                    value={customScore}
                    onChange={(e) => setCustomScore(e.target.value)}
                  />
                </div>
              </div>

              {/* Danh sách câu hỏi */}
              {questionsQuery.isLoading && <Loading />}
              <div style={{ maxHeight: 380, overflowY: "auto" }}>
                <ListGroup className="mb-2">
                  {questionsQuery.data?.items.map((q) => {
                    const isSelected = selectedQuestionIds.includes(q.id);
                    return (
                      <ListGroup.Item
                        key={q.id}
                        action
                        onClick={() =>
                          setSelectedQuestionIds(
                            isSelected
                              ? selectedQuestionIds.filter((x) => x !== q.id)
                              : [...selectedQuestionIds, q.id]
                          )
                        }
                        className={`d-flex gap-3 align-items-start ${isSelected ? "border-primary bg-light" : ""}`}
                      >
                        <Form.Check
                          className="mt-1"
                          checked={isSelected}
                          onChange={() => {}}
                        />
                        <div className="flex-grow-1 min-w-0">
                          <div className="d-flex flex-wrap align-items-center gap-2 mb-1">
                            <code>{q.code}</code>
                            <Badge bg="secondary" className="fw-normal">{q.categoryName || "Chưa phân loại"}</Badge>
                            <Badge bg="info" text="dark" className="fw-normal">{t(`enums.questionType.${q.questionType}`)}</Badge>
                            {q.difficulty && (
                              <Badge bg="light" text="dark" className="border fw-normal">{t(`enums.difficulty.${q.difficulty}`)}</Badge>
                            )}
                            <span className="small text-secondary ms-auto">
                              Điểm mặc định: <strong>{q.defaultScore}</strong>
                            </span>
                          </div>
                          <div className="small text-dark" style={{ lineHeight: 1.4 }}>
                            {markdownExcerpt(q.contentPreview)}
                          </div>
                        </div>
                      </ListGroup.Item>
                    );
                  })}
                  {questionsQuery.data?.items.length === 0 && (
                    <div className="text-center py-4 text-secondary">
                      Không tìm thấy câu hỏi phù hợp trong ngân hàng câu hỏi.
                    </div>
                  )}
                </ListGroup>
              </div>
              {questionsQuery.data && <Pager data={questionsQuery.data} onPage={qList.setPage} />}
            </Tab>
          </Tabs>
        </Modal.Body>
        <Modal.Footer className="d-flex justify-content-between">
          <div>
            {activeTab === "info" ? (
              <Button variant="outline-primary" onClick={() => setActiveTab("questions")}>
                Tiếp tục: Chọn câu hỏi ({selectedQuestionIds.length}) →
              </Button>
            ) : (
              <Button variant="outline-secondary" onClick={() => setActiveTab("info")}>
                ← Quay lại thông tin đề
              </Button>
            )}
          </div>
          <div className="d-flex gap-2">
            <Button variant="secondary" onClick={onHide}>{t("common.cancel")}</Button>
            <Button type="submit" disabled={create.isPending} variant="primary">
              {create.isPending
                ? "Đang tạo..."
                : selectedQuestionIds.length > 0
                ? `Tạo đề thi & Thêm ${selectedQuestionIds.length} câu hỏi`
                : "Tạo đề thi"}
            </Button>
          </div>
        </Modal.Footer>
      </Form>
    </Modal>
  );
}

export function ExamDetailPage() {
  const { t } = useTranslation();
  const { id = "" } = useParams();
  const navigate = useNavigate();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const query = useQuery({ queryKey: ["exam", id], queryFn: () => examsApi.get(id) });
  const [dialog, setDialog] = useState<"close" | "delete" | "deleteForce" | "deleteBlocked" | "clone" | null>(null);
  const [deleteMsg, setDeleteMsg] = useState("");
  // Xóa đề: đề đã có học sinh làm → hỏi lại (xóa luôn kết quả); đang có người thi → bắt nộp bài trước
  const removeExam = useMutation({
    mutationFn: (force: boolean) => examsApi.remove(id, force),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["exams"] });
      navigate("/admin/exams", { replace: true });
    },
    onError: (e) => {
      const err = toApiError(e);
      if (err.code === "EXAM_HAS_ATTEMPTS") {
        setDeleteMsg(err.message);
        setDialog("deleteForce");
      } else if (err.code === "EXAM_HAS_ACTIVE_ATTEMPTS") {
        setDeleteMsg(err.message);
        setDialog("deleteBlocked");
      } else {
        toast.error(e);
      }
    },
  });
  const [forceSubmit, setForceSubmit] = useState(false);
  // "Chỉ người được gán" chờ gán người đầu tiên (đề đã mở mà chưa gán ai thì chưa lưu được chế độ này)
  const [pendingAccess, setPendingAccess] = useState<AccessMode | null>(null);
  const saveAccess = useMutation({
    mutationFn: async (mode: AccessMode) => {
      const current = await examsApi.assignments(id);
      return examsApi.setAssignments(id, {
        groupIds: current.groups.map((g) => g.id),
        userIds: current.users.map((u) => u.id),
        classroomIds: current.classrooms.map((c) => c.id),
        accessMode: mode,
      });
    },
    onSuccess: (data) => {
      queryClient.setQueryData(["assignments", id], data);
      void queryClient.invalidateQueries({ queryKey: ["exam", id] });
      void queryClient.invalidateQueries({ queryKey: ["exams"] });
      setPendingAccess(null);
      toast.success(data.accessMode === "PUBLIC" ? "Đã lưu: đề mở cho mọi học viên." : "Đã lưu: chỉ người được gán mới thi được.");
    },
    onError: (e) => toast.error(e),
  });
  const changeAccess = (mode: AccessMode, current: ExamDetail) => {
    if (mode === current.accessMode) {
      setPendingAccess(null);
      return;
    }
    if (mode === "ASSIGNED" && current.status !== "DRAFT" && current.assignmentCount === 0) {
      setPendingAccess("ASSIGNED");
      toast.info("Chọn lớp / học viên ở mục \"Người được thi\": đề chuyển sang \"Chỉ người được gán\" ngay khi gán người đầu tiên.");
      return;
    }
    saveAccess.mutate(mode);
  };

  const onChanged = (exam?: ExamDetail) => {
    if (exam) {
      queryClient.setQueryData(["exam", id], exam);
    }
    void queryClient.invalidateQueries({ queryKey: ["exams"] });
    setDialog(null);
  };
  const action = useMutation({
    mutationFn: async (run: () => Promise<ExamDetail | void>) => run(),
    onSuccess: (exam) => onChanged(exam ?? undefined),
    onError: (e) => toast.error(e),
  });

  if (query.error) {
    return <ErrorAlert error={query.error} />;
  }
  if (!query.data) {
    return <Loading />;
  }
  const exam = query.data;

  return (
    <>
      <Link to="/admin/exams" className="small">← {t("nav.exams")}</Link>
      <PageHeader
        title={`${exam.name} (${exam.code})`}
        actions={
          <>
            {exam.draftVersionId && (
              <Link className="btn btn-primary" to={`/admin/exams/${id}/versions/${exam.draftVersionId}`}>
                <i className="bi bi-pencil-square me-1" aria-hidden="true" />
                Soạn câu hỏi & Xuất bản
              </Link>
            )}
            {exam.status !== "DRAFT" && hasPermission(Permissions.ResultView) && (
              <Link className="btn btn-outline-primary" to={`/admin/exams/${id}/results`}>Kết quả & lượt thi</Link>
            )}
            {exam.status === "PUBLISHED" && hasPermission(Permissions.ExamClose) && (
              <Button variant="outline-warning" onClick={() => setDialog("close")}>Đóng đề</Button>
            )}
            {exam.status === "CLOSED" && hasPermission(Permissions.ExamClose) && (
              <Button variant="outline-success" onClick={() => action.mutate(() => examsApi.reopen(id))}>Mở lại</Button>
            )}
            {hasPermission(Permissions.ExamCreate) && <Button variant="outline-secondary" onClick={() => setDialog("clone")}>{t("common.clone")}</Button>}
            {hasPermission(Permissions.ExamDelete) && (
              <Button variant="outline-danger" onClick={() => setDialog("delete")}>{t("common.delete")}</Button>
            )}
          </>
        }
      >
        <Badge bg={examStatusVariant[exam.status]}>{t(`enums.examStatus.${exam.status}`)}</Badge>
      </PageHeader>

      {exam.status === "DRAFT" && (
        <Alert variant="warning" className="d-flex justify-content-between align-items-center flex-wrap gap-2 py-2 mb-3">
          <div>
            <i className="bi bi-exclamation-triangle-fill me-2" aria-hidden="true" />
            <strong>Đề thi đang ở trạng thái Nháp (DRAFT).</strong> Học viên chỉ có thể thấy và làm bài thi khi bạn bấm <strong>Xuất bản (Publish)</strong>.
          </div>
          {exam.draftVersionId && (
            <Link className="btn btn-sm btn-primary" to={`/admin/exams/${id}/versions/${exam.draftVersionId}`}>
              Vào xuất bản ngay →
            </Link>
          )}
        </Alert>
      )}

      <Row className="g-3">
        <Col xl={7}>
          {/* key theo rowVersion: dữ liệu đổi (lưu / tải lại) thì form khởi tạo lại từ dữ liệu mới */}
          <ExamInfoForm
            key={exam.id}
            exam={exam}
            onSaved={(saved) => onChanged(saved)}
            accessMode={pendingAccess ?? exam.accessMode}
            onAccessModeChange={(mode) => changeAccess(mode, exam)}
          />
        </Col>
        <Col xl={5}>
          <ReviewPolicyCard exam={exam} onUpdated={(saved) => onChanged(saved)} />
          <VersionsCard
            exam={exam}
            busy={action.isPending}
            onRequestClose={() => setDialog("close")}
            onReopen={() => action.mutate(() => examsApi.reopen(id))}
          />
          <AssignmentsCard exam={exam} pendingAccessMode={pendingAccess} onAccessSaved={() => setPendingAccess(null)} />
          <UserOverridesCard exam={exam} />
        </Col>
      </Row>

      <ConfirmDialog
        show={dialog === "close"}
        title="Đóng đề thi"
        body="Học viên không thể bắt đầu lượt mới."
        variant="warning"
        busy={action.isPending}
        onCancel={() => setDialog(null)}
        onConfirm={() => action.mutate(() => examsApi.close(id, forceSubmit))}
      >
        <Form.Check className="mt-3" id="force-submit" label="Buộc nộp ngay mọi lượt đang làm" checked={forceSubmit} onChange={(e) => setForceSubmit(e.target.checked)} />
      </ConfirmDialog>
      <ConfirmDialog
        show={dialog === "delete"}
        title="Xóa đề thi"
        body="Đề thi sẽ bị xóa hẳn. Nếu đã có học sinh làm, hệ thống sẽ báo lại trước khi xóa."
        variant="danger"
        busy={removeExam.isPending}
        onCancel={() => setDialog(null)}
        onConfirm={() => removeExam.mutate(false)}
      />
      <ConfirmDialog
        show={dialog === "deleteForce"}
        title="Đề thi này đã có học sinh làm"
        body={deleteMsg}
        variant="danger"
        busy={removeExam.isPending}
        onCancel={() => setDialog(null)}
        onConfirm={() => removeExam.mutate(true)}
      />
      <Modal show={dialog === "deleteBlocked"} onHide={() => setDialog(null)} centered>
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">Chưa thể xóa đề thi</Modal.Title>
        </Modal.Header>
        <Modal.Body>{deleteMsg}</Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" onClick={() => setDialog(null)}>{t("common.close")}</Button>
        </Modal.Footer>
      </Modal>
      <ConfirmDialog
        show={dialog === "clone"}
        title="Nhân bản đề"
        body="Tạo đề nháp mới với cấu hình và câu hỏi của phiên bản hiện tại (không copy lịch thi và danh sách gán)."
        busy={action.isPending}
        onCancel={() => setDialog(null)}
        onConfirm={() =>
          action.mutate(async () => {
            const clone = await examsApi.clone(id, {});
            navigate(`/admin/exams/${clone.id}`);
          })
        }
      />
    </>
  );
}

function ReviewPolicyCard({ exam, onUpdated }: { exam: ExamDetail; onUpdated: (exam: ExamDetail) => void }) {
  const toast = useToast();
  const { hasPermission } = useAuth();
  // Đề nháp chưa có chính sách đã publish: chỉ hiện phần đặt riêng theo lớp (nếu đã gán lớp)
  const published = exam.status !== "DRAFT";
  const assignments = useQuery({ queryKey: ["assignments", exam.id], queryFn: () => examsApi.assignments(exam.id) });
  const currentPolicy = exam.publishedReviewPolicy ?? "NEVER";
  const isOpen = currentPolicy === "AFTER_SUBMIT";

  const toggle = useMutation({
    mutationFn: (newPolicy: ReviewPolicy) => examsApi.setReviewPolicy(exam.id, newPolicy),
    onSuccess: (updated) => {
      onUpdated(updated);
      toast.success(
        updated.publishedReviewPolicy === "AFTER_SUBMIT"
          ? "Đã mở quyền xem chi tiết câu hỏi & đáp án cho học sinh!"
          : "Đã khóa quyền xem chi tiết câu hỏi & đáp án."
      );
    },
    onError: (e) => toast.error(e),
  });

  if (!published && !assignments.data?.classrooms.length) {
    return null;
  }

  return (
    <Card className="mb-3 border-2 shadow-sm">
      <Card.Body>
        {published && (<>
        <div className="d-flex justify-content-between align-items-center mb-2">
          <h2 className="h6 mb-0 d-flex align-items-center gap-2">
            <i className={`bi ${isOpen ? "bi-unlock-fill text-success" : "bi-lock-fill text-secondary"}`} />
            <span>Quyền xem lại kết quả bài thi</span>
          </h2>
          <Badge bg={isOpen ? "success" : "secondary"} className="px-2 py-1">
            {isOpen ? "Đang mở xem chi tiết" : "Đang khóa xem chi tiết"}
          </Badge>
        </div>
        <p className="small text-secondary mb-3">
          {isOpen
            ? "Học sinh sau khi nộp bài được xem chi tiết từng câu hỏi, bài làm và đáp án đúng."
            : "Học sinh sau khi nộp bài chỉ xem được điểm và kết quả tổng quan. Chi tiết câu hỏi và đáp án sẽ hiển thị khi bạn mở quyền."}
        </p>
        {hasPermission(Permissions.ExamUpdate) && (
          <div className="d-flex gap-2">
            {isOpen ? (
              <Button
                variant="outline-warning"
                size="sm"
                disabled={toggle.isPending}
                onClick={() => toggle.mutate("NEVER")}
                className="d-inline-flex align-items-center gap-1"
              >
                <i className="bi bi-lock-fill" />
                Khóa xem lại chi tiết
              </Button>
            ) : (
              <Button
                variant="success"
                size="sm"
                disabled={toggle.isPending}
                onClick={() => toggle.mutate("AFTER_SUBMIT")}
                className="d-inline-flex align-items-center gap-1"
              >
                <i className="bi bi-unlock-fill" />
                Mở cho học sinh xem chi tiết
              </Button>
            )}
          </div>
        )}
        </>)}
        <ClassReviewPolicies exam={exam} />
      </Card.Body>
    </Card>
  );
}

/** Chờ sau lần gõ cuối rồi mới lưu; rời ô nhập (blur) thì lưu ngay. */
const EXAM_AUTOSAVE_MS = 800;

type AutosaveStatus = { kind: "idle" } | { kind: "saving" } | { kind: "saved"; at: Date } | { kind: "error"; message: string };

/**
 * Thông tin đề trên trang chi tiết: tự lưu khi thay đổi (không có nút Lưu). Gom thay đổi, gửi sau 0,8 giây hoặc khi rời ô;
 * đang lưu mà có thay đổi mới thì lưu tiếp sau khi xong; rời trang thì gửi nốt. Dùng rowVersion mới nhất sau mỗi lần lưu.
 */
function ExamInfoForm({
  exam,
  onSaved,
  accessMode,
  onAccessModeChange,
}: {
  exam: ExamDetail;
  onSaved: (exam: ExamDetail) => void;
  /** Chế độ người được thi đang hiển thị (gồm lựa chọn chờ gán người đầu tiên). */
  accessMode: AccessMode;
  onAccessModeChange: (mode: AccessMode) => void;
}) {
  const { hasPermission } = useAuth();
  const canEdit = hasPermission(Permissions.ExamUpdate);
  const [form, setForm] = useState<ExamForm>(() => ({
    code: exam.code,
    name: exam.name,
    description: exam.description ?? "",
    instructions: exam.instructions ?? "",
    startAt: utcIsoToVnLocal(exam.startAt),
    endAt: utcIsoToVnLocal(exam.endAt),
    maxAttempts: exam.maxAttempts,
    accessMode: exam.accessMode,
    retakeScoringPolicy: exam.retakeScoringPolicy,
    categoryId: exam.categoryId ?? "",
    kind: exam.kind ?? "GRADED",
  }));
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [status, setStatus] = useState<AutosaveStatus>({ kind: "idle" });

  const formRef = useRef(form);
  const examRef = useRef(exam);
  const onSavedRef = useRef(onSaved);
  const dirty = useRef(false);
  const saving = useRef(false);
  const again = useRef(false);
  const timer = useRef<number | undefined>(undefined);
  useEffect(() => {
    formRef.current = form;
  }, [form]);
  useEffect(() => {
    examRef.current = exam;
    onSavedRef.current = onSaved;
  });

  const flush = useCallback(async (): Promise<void> => {
    window.clearTimeout(timer.current);
    if (!canEdit || !dirty.current) return;
    if (saving.current) {
      again.current = true;
      return;
    }
    const f = formRef.current;
    if (!f.code.trim() || !f.name.trim()) {
      setStatus({ kind: "error", message: "Chưa lưu: mã và tên đề không được để trống." });
      return;
    }
    dirty.current = false;
    saving.current = true;
    setStatus({ kind: "saving" });
    try {
      // Người được thi được lưu riêng ngay khi chọn: gửi lại đúng giá trị đã lưu để không ghi đè
      const current = examRef.current;
      const saved = await examsApi.update(current.id, { ...toBody(f), accessMode: current.accessMode, rowVersion: current.rowVersion });
      examRef.current = saved;
      onSavedRef.current(saved);
      setErrors({});
      setStatus({ kind: "saved", at: new Date() });
    } catch (e) {
      setErrors(toApiError(e).fieldErrors());
      setStatus({ kind: "error", message: describeError(e) });
    } finally {
      saving.current = false;
      if (again.current) {
        again.current = false;
        void flush();
      }
    }
  }, [canEdit]);

  // Rời trang / đổi đề: gửi nốt thay đổi còn chờ
  useEffect(() => () => void flush(), [flush]);

  const set = (p: Partial<ExamForm>) => {
    setForm((prev) => ({ ...prev, ...p }));
    if (!canEdit) return;
    dirty.current = true;
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => void flush(), EXAM_AUTOSAVE_MS);
  };

  return (
    <Card>
      <Card.Body>
        <div className="d-flex align-items-center justify-content-between gap-2 mb-2">
          <h2 className="h6 mb-0">Thông tin đề</h2>
          <AutosaveIndicator status={status} canEdit={canEdit} />
        </div>
        {status.kind === "error" && Object.keys(errors).length === 0 && (
          <Alert variant="danger" className="py-2 small">
            {status.message}
          </Alert>
        )}
        <Form
          onSubmit={(e) => {
            e.preventDefault();
            void flush();
          }}
          onBlur={() => void flush()}
        >
          <fieldset disabled={!canEdit}>
            <ExamFields
              form={{ ...form, accessMode }}
              set={set}
              errors={errors}
              codeEditable={exam.status === "DRAFT"}
              kindLocked={exam.status !== "DRAFT"}
              onAccessModeChange={onAccessModeChange}
            />
          </fieldset>
        </Form>
      </Card.Body>
    </Card>
  );
}

/** Trạng thái tự lưu ở góc thẻ: đang lưu / đã lưu lúc … / lỗi. */
function AutosaveIndicator({ status, canEdit }: { status: AutosaveStatus; canEdit: boolean }) {
  if (!canEdit) {
    return <span className="small text-secondary">Chỉ xem</span>;
  }
  switch (status.kind) {
    case "saving":
      return (
        <span className="small text-secondary" role="status">
          <i className="bi bi-arrow-repeat me-1" aria-hidden="true" />
          Đang lưu…
        </span>
      );
    case "saved":
      return (
        <span className="small text-secondary" role="status">
          <i className="bi bi-check2 me-1 text-success" aria-hidden="true" />
          Đã lưu lúc {status.at.toLocaleTimeString("vi-VN", { hour: "2-digit", minute: "2-digit", second: "2-digit" })}
        </span>
      );
    case "error":
      return (
        <span className="small text-danger" role="status">
          <i className="bi bi-exclamation-circle me-1" aria-hidden="true" />
          Chưa lưu được
        </span>
      );
    default:
      return <span className="small text-secondary">Tự động lưu khi thay đổi</span>;
  }
}

type ExamVersionRow = ExamDetail["versions"][number];

/**
 * Danh sách phiên bản của đề. Thao tác theo dòng (theo quyền): bản nháp → Xuất bản (kiểm tra điều kiện trước);
 * bản đang dùng → Đóng đề / Mở lại (đóng / mở là trạng thái của đề, áp cho phiên bản đang dùng — docs/02 mục 4.2).
 * Bản lưu trữ không xuất bản lại được (docs/02 mục 4.3).
 */
function VersionsCard({
  exam,
  busy,
  onRequestClose,
  onReopen,
}: {
  exam: ExamDetail;
  busy: boolean;
  onRequestClose: () => void;
  onReopen: () => void;
}) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const [deleting, setDeleting] = useState<ExamVersionRow | null>(null);
  const [publishing, setPublishing] = useState<ExamVersionRow | null>(null);
  const createVersion = useMutation({
    mutationFn: () => examsApi.createVersion(exam.id),
    onSuccess: (v) => navigate(`/admin/exams/${exam.id}/versions/${v.id}`),
    onError: (e) => toast.error(e),
  });
  const deleteVersion = useMutation({
    mutationFn: (versionId: string) => examsApi.deleteVersion(exam.id, versionId),
    onSuccess: () => {
      setDeleting(null);
      toast.success("Đã xóa phiên bản nháp.");
      void queryClient.invalidateQueries({ queryKey: ["exam", exam.id] });
    },
    onError: (e) => toast.error(e),
  });
  // Đề chưa publish lần nào chỉ có một phiên bản: xóa đề thay vì xóa phiên bản
  const canDeleteDraft = exam.status !== "DRAFT" && hasPermission(Permissions.ExamUpdate);
  const canPublish = hasPermission(Permissions.ExamPublish);
  const canClose = hasPermission(Permissions.ExamClose);
  const hasActions = canDeleteDraft || canPublish || canClose;

  return (
    <Card className="mb-3">
      <Card.Body>
        <div className="d-flex justify-content-between align-items-center mb-2">
          <h2 className="h6 mb-0">Phiên bản</h2>
          {!exam.draftVersionId && hasPermission(Permissions.ExamUpdate) && (
            <Button size="sm" variant="outline-primary" disabled={createVersion.isPending} onClick={() => createVersion.mutate()}>
              Tạo phiên bản mới
            </Button>
          )}
        </div>
        <Table size="sm" responsive className="mb-0 small">
          <thead>
            <tr>
              <th>#</th>
              <th>{t("common.status")}</th>
              <th className="text-center">Số câu</th>
              <th className="text-center">Điểm</th>
              {hasActions && <th aria-label={t("common.actions")} />}
            </tr>
          </thead>
          <tbody>
            {exam.versions.map((v) => (
              <tr key={v.id}>
                <td>
                  <Link to={`/admin/exams/${exam.id}/versions/${v.id}`} className="fw-semibold">
                    v{v.versionNumber} {v.status === "DRAFT" && <span className="small text-primary">(Soạn / Xuất bản)</span>}
                  </Link>
                </td>
                <td>
                  <Badge bg={v.status === "PUBLISHED" ? "success" : "secondary"}>
                    {t(`enums.versionStatus.${v.status}`)}
                  </Badge>
                  {/* Phiên bản đang dùng: kèm trạng thái mở / đóng của đề */}
                  {v.status === "PUBLISHED" && exam.status !== "DRAFT" && (
                    <Badge bg={examStatusVariant[exam.status]} className="ms-1">
                      {t(`enums.examStatus.${exam.status}`)}
                    </Badge>
                  )}
                  {/* Khung hẹp (cột phải): ngày publish nằm dưới trạng thái thay cho cột riêng */}
                  <div className="small text-secondary">{v.publishedAt ? formatDateTime(v.publishedAt) : "Chưa xuất bản"}</div>
                </td>
                <td className="text-center">{v.questionCount}</td>
                <td className="text-center">{formatNumber(v.maxScore)}</td>
                {hasActions && (
                  <td className="text-end">
                    <div className="d-inline-flex flex-wrap justify-content-end align-items-center gap-2">
                      {v.status === "DRAFT" && canPublish && (
                        <Button size="sm" variant="primary" className="py-0" aria-label={`Xuất bản phiên bản ${v.versionNumber}`} onClick={() => setPublishing(v)}>
                          Xuất bản
                        </Button>
                      )}
                      {v.status === "PUBLISHED" && exam.status === "PUBLISHED" && canClose && (
                        <Button size="sm" variant="outline-warning" className="py-0" disabled={busy} aria-label={`Đóng đề (phiên bản ${v.versionNumber})`} onClick={onRequestClose}>
                          Đóng
                        </Button>
                      )}
                      {v.status === "PUBLISHED" && exam.status === "CLOSED" && canClose && (
                        <Button size="sm" variant="outline-success" className="py-0" disabled={busy} aria-label={`Mở lại đề (phiên bản ${v.versionNumber})`} onClick={onReopen}>
                          Mở lại
                        </Button>
                      )}
                      {v.status === "DRAFT" && canDeleteDraft && (
                        <Button size="sm" variant="link" className="text-danger p-0" aria-label={`Xóa phiên bản ${v.versionNumber}`} onClick={() => setDeleting(v)}>
                          {t("common.delete")}
                        </Button>
                      )}
                    </div>
                  </td>
                )}
              </tr>
            ))}
          </tbody>
        </Table>
      </Card.Body>
      <ConfirmDialog
        show={!!deleting}
        title={`Xóa phiên bản nháp v${deleting?.versionNumber ?? ""}`}
        body="Phiên bản nháp và các câu hỏi đã thêm vào sẽ bị xóa. Phiên bản đang dùng không bị ảnh hưởng."
        variant="danger"
        busy={deleteVersion.isPending}
        onCancel={() => setDeleting(null)}
        onConfirm={() => deleteVersion.mutate(deleting!.id)}
      />
      {publishing && (
        <PublishVersionDialog
          exam={exam}
          version={publishing}
          onClose={() => setPublishing(null)}
          onPublished={() => {
            setPublishing(null);
            toast.success(`Đã xuất bản phiên bản v${publishing.versionNumber}.`);
            void queryClient.invalidateQueries({ queryKey: ["exam", exam.id] });
            void queryClient.invalidateQueries({ queryKey: ["exams"] });
          }}
        />
      )}
    </Card>
  );
}

/** Xuất bản một phiên bản nháp từ trang đề: kiểm tra điều kiện (validate) rồi mới cho xác nhận publish. */
function PublishVersionDialog({
  exam,
  version,
  onClose,
  onPublished,
}: {
  exam: ExamDetail;
  version: ExamVersionRow;
  onClose: () => void;
  onPublished: () => void;
}) {
  const validation = useQuery({
    queryKey: ["version-validate", version.id],
    queryFn: () => examsApi.validate(exam.id, version.id),
    gcTime: 0,
    retry: false,
  });
  const publish = useMutation({ mutationFn: () => examsApi.publish(exam.id, version.id), onSuccess: onPublished });
  const result = validation.data;
  const replacing = exam.versions.find((v) => v.status === "PUBLISHED");

  return (
    <Modal show onHide={publish.isPending ? undefined : onClose} centered>
      <Modal.Header closeButton={!publish.isPending}>
        <Modal.Title className="h5">Xuất bản phiên bản v{version.versionNumber}</Modal.Title>
      </Modal.Header>
      <Modal.Body>
        {validation.isLoading ? (
          <Loading text="Đang kiểm tra điều kiện xuất bản…" />
        ) : validation.error ? (
          <ErrorAlert error={validation.error} onRetry={() => void validation.refetch()} />
        ) : result && !result.isValid ? (
          <Alert variant="danger" className="mb-0">
            <strong>Chưa thể xuất bản:</strong>
            <ul className="mb-2">
              {result.issues.map((issue, i) => (
                <li key={i}>{issue.message}</li>
              ))}
            </ul>
            <Link to={`/admin/exams/${exam.id}/versions/${version.id}`}>Mở trang soạn để sửa →</Link>
          </Alert>
        ) : (
          <>
            <Alert variant="success" className="py-2">
              Phiên bản hợp lệ: {version.questionCount} câu, tổng {formatNumber(version.maxScore)} điểm.
            </Alert>
            <p className="mb-0 small">
              Sau khi xuất bản, phiên bản <strong>không thể chỉnh sửa</strong>.
              {replacing
                ? ` Phiên bản đang dùng v${replacing.versionNumber} sẽ chuyển sang lưu trữ; lượt thi đang làm trên v${replacing.versionNumber} vẫn tiếp tục bình thường.`
                : " Học viên được gán đề sẽ bắt đầu làm bài được."}
              {exam.status === "CLOSED" && " Đề đang đóng và vẫn đóng sau khi xuất bản: bấm \"Mở lại\" để học viên làm bài."}
            </p>
          </>
        )}
        {publish.error && <ErrorAlert error={publish.error} />}
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onClose} disabled={publish.isPending}>
          Hủy
        </Button>
        <Button onClick={() => publish.mutate()} disabled={!result?.isValid || publish.isPending}>
          {publish.isPending ? "Đang xuất bản…" : "Xuất bản"}
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

/** Cấp thêm lượt thi cho từng học viên (docs/02-nghiep-vu.md; bảng ExamUserOverrides). */
function UserOverridesCard({ exam }: { exam: ExamDetail }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const canManage = hasPermission(Permissions.AttemptManage);
  const [page, setPage] = useState(1);
  const overrides = useQuery({
    queryKey: ["user-overrides", exam.id, page],
    queryFn: () => examsApi.userOverrides(exam.id, { page, pageSize: 10 }),
  });
  const [userSearch, setUserSearch] = useState("");
  const users = useQuery({
    queryKey: ["users", "search", userSearch],
    queryFn: () => usersApi.list({ keyword: userSearch, pageSize: 10, roleCode: "STUDENT", isActive: true }),
    enabled: canManage && userSearch.length >= 2,
  });
  const [editing, setEditing] = useState<{ userId: string; label: string; extraAttempts: number; note: string } | null>(null);
  const save = useMutation({
    mutationFn: (v: { userId: string; extraAttempts: number; note: string }) =>
      examsApi.setUserOverride(exam.id, v.userId, v.extraAttempts, v.note.trim() || undefined),
    onSuccess: () => {
      setEditing(null);
      setUserSearch("");
      toast.success(t("common.saved"));
      void queryClient.invalidateQueries({ queryKey: ["user-overrides", exam.id] });
    },
    onError: (e) => toast.error(e),
  });

  return (
    <Card className="mb-3">
      <Card.Body>
        <h2 className="h6">Cấp thêm lượt thi</h2>
        <p className="small text-secondary">
          Mỗi học viên được {exam.maxAttempts} lượt; số lượt cấp thêm được cộng vào giới hạn này cho riêng người đó.
        </p>
        {overrides.error && <ErrorAlert error={overrides.error} />}
        {overrides.data && overrides.data.items.length === 0 && <p className="small mb-2">Chưa cấp thêm lượt cho ai.</p>}
        {overrides.data && overrides.data.items.length > 0 && (
          <Table size="sm" responsive className="mb-2">
            <thead>
              <tr>
                <th>Học viên</th>
                <th className="text-center">Thêm</th>
                <th>Ghi chú</th>
                {canManage && <th aria-label={t("common.actions")} />}
              </tr>
            </thead>
            <tbody>
              {overrides.data.items.map((o) => (
                <tr key={o.userId}>
                  <td>
                    {o.userName}
                    <div className="small text-secondary">{o.fullName}</div>
                  </td>
                  <td className="text-center">+{o.extraAttempts}</td>
                  <td className="small">
                    {o.note}
                    <div className="text-secondary">{formatDateTime(o.updatedAt)}</div>
                  </td>
                  {canManage && (
                    <td className="text-end text-nowrap">
                      <Button size="sm" variant="link" className="p-0 me-2" aria-label={`Sửa lượt cấp thêm cho ${o.userName}`}
                        onClick={() => setEditing({ userId: o.userId, label: o.userName, extraAttempts: o.extraAttempts, note: o.note ?? "" })}>
                        {t("common.edit")}
                      </Button>
                      <Button size="sm" variant="link" className="p-0 text-danger" aria-label={`Thu hồi lượt cấp thêm của ${o.userName}`}
                        disabled={save.isPending} onClick={() => save.mutate({ userId: o.userId, extraAttempts: 0, note: "Thu hồi" })}>
                        Thu hồi
                      </Button>
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </Table>
        )}
        {overrides.data && overrides.data.totalPages > 1 && <Pager data={overrides.data} onPage={setPage} />}
        {canManage && (
          <>
            <Form.Control size="sm" aria-label="Tìm học viên để cấp thêm lượt" placeholder="Cấp thêm lượt cho học viên (mã hoặc họ tên)…"
              value={userSearch} onChange={(e) => setUserSearch(e.target.value)} />
            {users.data?.items.map((u) => (
              <Button key={u.id} size="sm" variant="link" className="d-block px-0"
                onClick={() => {
                  const current = overrides.data?.items.find((o) => o.userId === u.id);
                  setEditing({ userId: u.id, label: u.userName, extraAttempts: current?.extraAttempts ?? 1, note: current?.note ?? "" });
                }}>
                + {u.userName} — {u.fullName}
              </Button>
            ))}
          </>
        )}
      </Card.Body>

      <Modal show={!!editing} onHide={() => setEditing(null)} centered>
        <Form
          onSubmit={(e) => {
            e.preventDefault();
            save.mutate(editing!);
          }}
        >
          <Modal.Header closeButton>
            <Modal.Title as="h2" className="h5">Cấp thêm lượt — {editing?.label}</Modal.Title>
          </Modal.Header>
          <Modal.Body>
            {editing && (
              <>
                <Form.Group className="mb-3" controlId="override-extra">
                  <Form.Label>Số lượt cấp thêm</Form.Label>
                  <Form.Control type="number" min={0} max={50} required value={editing.extraAttempts}
                    onChange={(e) => setEditing({ ...editing, extraAttempts: Number(e.target.value) })} />
                  <Form.Text>Tổng số lượt của học viên này: {exam.maxAttempts + (editing.extraAttempts || 0)}. Nhập 0 để thu hồi.</Form.Text>
                </Form.Group>
                <Form.Group controlId="override-note">
                  <Form.Label>Ghi chú</Form.Label>
                  <Form.Control as="textarea" rows={2} maxLength={500} value={editing.note}
                    onChange={(e) => setEditing({ ...editing, note: e.target.value })} />
                </Form.Group>
              </>
            )}
          </Modal.Body>
          <Modal.Footer>
            <Button variant="secondary" onClick={() => setEditing(null)}>{t("common.cancel")}</Button>
            <Button type="submit" disabled={save.isPending}>{t("common.save")}</Button>
          </Modal.Footer>
        </Form>
      </Modal>
    </Card>
  );
}

function AssignmentsCard({
  exam,
  pendingAccessMode = null,
  onAccessSaved,
}: {
  exam: ExamDetail;
  /** Đã chọn "Chỉ người được gán" nhưng chờ gán người đầu tiên mới lưu. */
  pendingAccessMode?: AccessMode | null;
  onAccessSaved?: () => void;
}) {
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const canAssign = hasPermission(Permissions.ExamAssign);
  const assignments = useQuery({ queryKey: ["assignments", exam.id], queryFn: () => examsApi.assignments(exam.id) });
  const [groupSearch, setGroupSearch] = useState("");
  const [userSearch, setUserSearch] = useState("");
  const [classSearch, setClassSearch] = useState("");
  const classes = useQuery({
    queryKey: ["classes", "search", classSearch],
    queryFn: () => classesApi.list({ keyword: classSearch, pageSize: 10, isActive: true }),
    enabled: canAssign && classSearch.length >= 1,
  });
  const groups = useQuery({
    queryKey: ["groups", "search", groupSearch],
    queryFn: () => groupsApi.list({ keyword: groupSearch, pageSize: 10, isActive: true }),
    enabled: canAssign && groupSearch.length >= 1,
  });
  const users = useQuery({
    queryKey: ["users", "search", userSearch],
    queryFn: () => usersApi.list({ keyword: userSearch, pageSize: 10, roleCode: "STUDENT", isActive: true }),
    enabled: canAssign && userSearch.length >= 2,
  });
  const set = useMutation({
    mutationFn: (next: { groupIds?: string[]; userIds?: string[]; classroomIds?: string[] }) =>
      examsApi.setAssignments(exam.id, {
        groupIds: next.groupIds ?? groupIds,
        userIds: next.userIds ?? userIds,
        classroomIds: next.classroomIds ?? classroomIds,
        // Gán người đầu tiên thì lưu luôn chế độ "Chỉ người được gán" đang chờ
        ...(pendingAccessMode ? { accessMode: pendingAccessMode } : {}),
      }),
    onSuccess: (data) => {
      queryClient.setQueryData(["assignments", exam.id], data);
      void queryClient.invalidateQueries({ queryKey: ["exam", exam.id] });
      if (pendingAccessMode) {
        void queryClient.invalidateQueries({ queryKey: ["exams"] });
        onAccessSaved?.();
        toast.success("Đã lưu: chỉ người được gán mới thi được.");
      }
    },
    onError: (e) => toast.error(e),
  });

  const current = assignments.data;
  const groupIds = current?.groups.map((g) => g.id) ?? [];
  const userIds = current?.users.map((u) => u.id) ?? [];
  const classroomIds = current?.classrooms.map((c) => c.id) ?? [];

  return (
    <Card>
      <Card.Body>
        <h2 className="h6">Người được thi</h2>
        {pendingAccessMode === "ASSIGNED" && (
          <Alert variant="warning" className="py-2 small">
            Đã chọn <strong>Chỉ người được gán</strong>: thêm lớp / học viên bên dưới — đề chuyển chế độ ngay khi gán người đầu tiên
            (đề đang mở nên không để giới hạn mà chưa gán ai).
          </Alert>
        )}
        {(pendingAccessMode ?? exam.accessMode) === "PUBLIC" ? (
          <Alert variant="info" className="py-2 small mb-0">Đề mở cho mọi học viên; danh sách gán không có hiệu lực.</Alert>
        ) : (
          <>
            {!current && <Loading />}
            {current && (
              <>
                <div className="mb-2">
                  {current.classrooms.map((c) => (
                    <Badge key={c.id} bg="success" className="me-1 mb-1">
                      <i className="bi bi-easel2-fill me-1" aria-hidden="true" />
                      Lớp {c.code} ({c.studentCount})
                      {canAssign && (
                        <button type="button" className="btn-close btn-close-white ms-1" style={{ fontSize: "0.5rem" }} aria-label={`Bỏ lớp ${c.code}`}
                          onClick={() => set.mutate({ classroomIds: classroomIds.filter((x) => x !== c.id) })} />
                      )}
                    </Badge>
                  ))}
                  {current.groups.map((g) => (
                    <Badge key={g.id} bg="primary" className="me-1 mb-1">
                      Nhóm {g.code} ({g.memberCount})
                      {canAssign && (
                        <button type="button" className="btn-close btn-close-white ms-1" style={{ fontSize: "0.5rem" }} aria-label={`Bỏ nhóm ${g.code}`}
                          onClick={() => set.mutate({ groupIds: groupIds.filter((x) => x !== g.id) })} />
                      )}
                    </Badge>
                  ))}
                  {current.users.map((u) => (
                    <Badge key={u.id} bg="info" className="me-1 mb-1">
                      {u.userName}
                      {canAssign && (
                        <button type="button" className="btn-close ms-1" style={{ fontSize: "0.5rem" }} aria-label={`Bỏ ${u.userName}`}
                          onClick={() => set.mutate({ userIds: userIds.filter((x) => x !== u.id) })} />
                      )}
                    </Badge>
                  ))}
                  {current.classrooms.length + current.groups.length + current.users.length === 0 && <span className="small text-danger">Chưa gán cho ai — không ai thấy đề này.</span>}
                </div>
                {canAssign && (
                  <Row className="g-2">
                    <Col md={Features.userGroups ? 4 : 6}>
                      <Form.Control size="sm" aria-label="Tìm lớp" placeholder="Thêm lớp (mã hoặc tên)…" value={classSearch} onChange={(e) => setClassSearch(e.target.value)} />
                      {classes.data?.items.filter((c) => !classroomIds.includes(c.id)).map((c) => (
                        <Button key={c.id} size="sm" variant="link" className="d-block px-0" onClick={() => set.mutate({ classroomIds: [...classroomIds, c.id] })}>
                          + {c.code} — {c.name}
                        </Button>
                      ))}
                    </Col>
                    {Features.userGroups && (
                      <Col md={4}>
                        <Form.Control size="sm" aria-label="Tìm nhóm" placeholder="Thêm nhóm (mã hoặc tên)…" value={groupSearch} onChange={(e) => setGroupSearch(e.target.value)} />
                        {groups.data?.items.filter((g) => !groupIds.includes(g.id)).map((g) => (
                          <Button key={g.id} size="sm" variant="link" className="d-block px-0" onClick={() => set.mutate({ groupIds: [...groupIds, g.id] })}>
                            + {g.code} — {g.name}
                          </Button>
                        ))}
                      </Col>
                    )}
                    <Col md={Features.userGroups ? 4 : 6}>
                      <Form.Control size="sm" aria-label="Tìm học viên" placeholder="Thêm học viên (mã hoặc họ tên)…" value={userSearch} onChange={(e) => setUserSearch(e.target.value)} />
                      {users.data?.items.filter((u) => !userIds.includes(u.id)).map((u) => (
                        <Button key={u.id} size="sm" variant="link" className="d-block px-0" onClick={() => set.mutate({ userIds: [...userIds, u.id] })}>
                          + {u.userName} — {u.fullName}
                        </Button>
                      ))}
                    </Col>
                  </Row>
                )}
              </>
            )}
          </>
        )}
      </Card.Body>
    </Card>
  );
}
