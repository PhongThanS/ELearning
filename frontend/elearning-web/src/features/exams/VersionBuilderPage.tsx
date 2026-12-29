import { useEffect, useMemo, useRef, useState } from "react";
import { Alert, Badge, Button, Card, Col, Form, InputGroup, ListGroup, Modal, Row, Tab, Tabs } from "react-bootstrap";
import { SearchableSelect, type SearchableOption } from "../../components/common/SearchableSelect";
import { useLocation, useParams } from "react-router";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { examsApi, questionsApi } from "../../services/api";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { describeError } from "../../utils/errors";
import { Pager, PageHeader, SearchBox } from "../../components/common/DataTable";
import { MarkdownView } from "../../components/common/MarkdownView";
import { MediaUrls } from "../../components/common/MediaUrls";
import { BackLink } from "../../components/common/BackLink";
import { AnswerKeyFields } from "./AnswerKeyFields";
import { buildKey, initialKey, type AnswerKeyError } from "./answerKey";
import { useListQuery } from "../../hooks/useListQuery";
import { formatAnswerNumber, formatNumber, markdownExcerpt } from "../../utils/format";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import { QuestionCard } from "../attempts/ExamPlayerPage";
import { useActiveCategories } from "../../hooks/useCategories";
import { VersionSettingsFields, type VersionSettingsValue } from "./ExamPages";
import { AutosaveIndicator, useAutoSave } from "../../components/common/autosave";
import { PoolRulesCard } from "./PoolRulesCard";
import { RandomMatrixModal } from "./RandomMatrixModal";
import { ScoreBalanceCard } from "./ScoreBalanceCard";
import { isVersionConflict, type VersionChange } from "./versionChange";
import { ScoreInput } from "../../components/common/ScoreInput";
import { parseScore, scoreText } from "../../utils/score";
import type { PublishValidation, VersionDetail, VersionQuestion } from "../../types/api";

/** Dựng phiên bản đề (docs/06-frontend.md mục 3.3). Version đã publish chỉ đọc, trừ sửa đáp án / hủy câu (D-11). */
export function VersionBuilderPage() {
  const { t } = useTranslation();
  const { id = "", versionId = "" } = useParams();
  const queryClient = useQueryClient();
  const toast = useToast();
  const { hasPermission } = useAuth();
  const [showMatrixModal, setShowMatrixModal] = useState(false);
  const exam = useQuery({ queryKey: ["exam", id], queryFn: () => examsApi.get(id) });
  const version = useQuery({ queryKey: ["version", versionId], queryFn: () => examsApi.version(id, versionId) });

  const setVersion = (v: VersionDetail) => {
    queryClient.setQueryData(["version", versionId], v);
    void queryClient.invalidateQueries({ queryKey: ["exam", id] });
  };
  const change = useMutation({
    mutationFn: async (run: () => Promise<VersionDetail>) => run(),
    onSuccess: setVersion,
    onError: (e) => {
      if (isVersionConflict(e)) {
        toast.error(t("scoring.conflict"));
        void queryClient.invalidateQueries({ queryKey: ["version", versionId] });
      } else {
        toast.error(e);
      }
    },
  });

  if (exam.error || version.error) {
    return <ErrorAlert error={exam.error ?? version.error} />;
  }
  if (!exam.data || !version.data) {
    return <Loading />;
  }
  const v = version.data;
  const draft = v.status === "DRAFT";
  const canEdit = draft && hasPermission(Permissions.ExamUpdate);

  return (
    <>
      <BackLink to={`/admin/exams/${id}`} label={exam.data.name} />
      <PageHeader title={`Phiên bản ${v.versionNumber} — ${exam.data.code}`}>
        {exam.data.categoryName && (
          <Badge bg="primary-subtle" text="primary" className="border border-primary-subtle me-1">{exam.data.categoryName}</Badge>
        )}
        <Badge bg={draft ? "secondary" : v.status === "PUBLISHED" ? "success" : "dark"}>{t(`enums.versionStatus.${v.status}`)}</Badge>{" "}
        <span className="small text-secondary">
          {v.questionCount} câu · {formatNumber(v.maxScore)} điểm · {v.durationMinutes > 0 ? `${v.durationMinutes} phút` : t("assignedExams.unlimited")}
        </span>
      </PageHeader>
      {!draft && (
        <Alert variant="info" className="small">
          Phiên bản đã publish không thể chỉnh sửa. Muốn thay đổi, hãy tạo phiên bản mới từ trang đề.
          {hasPermission(Permissions.ExamRegrade) && " Nếu đáp án sai, dùng “Sửa đáp án” hoặc “Hủy câu” để chấm lại mọi bài đã nộp."}
        </Alert>
      )}
      <Tabs defaultActiveKey="questions" className="mb-3" mountOnEnter>
        <Tab eventKey="questions" title={`Câu hỏi (${v.questionCount})`}>
          {canEdit && (
            <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-3 p-2 px-3 bg-light border rounded shadow-sm">
              <div className="d-flex align-items-center gap-2">
                <span className="badge bg-primary fs-6 px-2 py-1">
                  Tạo nhanh
                </span>
                <span className="small text-secondary">
                  Tự động lấy số lượng câu hỏi theo chuyên đề và ma trận mức độ (Mức 1 – Mức 5)
                </span>
              </div>
              <Button
                variant="primary"
                size="sm"
                className="fw-semibold px-3 shadow-sm"
                onClick={() => setShowMatrixModal(true)}
              >
                Tạo câu hỏi theo ma trận độ khó
              </Button>
            </div>
          )}
          <Row className="g-3">
            {canEdit && (
              <Col xl={5}>
                <QuestionPicker
                  lockedCategoryId={exam.data.categoryId ?? null}
                  existing={v.questions}
                  onAdd={(ids, score) => change.mutate(() => examsApi.addQuestions(id, versionId, ids, score))}
                  busy={change.isPending}
                  onOpenMatrix={() => setShowMatrixModal(true)}
                />
              </Col>
            )}
            <Col xl={canEdit ? 7 : 12}>
              <PoolRulesCard examId={id} version={v} canEdit={canEdit} change={change} lockedCategoryId={exam.data.categoryId ?? null} />
              {canEdit && <ScoreBalanceCard examId={id} version={v} change={change} />}
              <SelectedQuestions examId={id} version={v} canEdit={canEdit} change={change} />
            </Col>
          </Row>
        </Tab>
        <Tab eventKey="settings" title="Cấu hình">
          <SettingsTab examId={id} version={v} canEdit={canEdit} onSaved={setVersion} practice={exam.data.kind === "PRACTICE"} />
        </Tab>
        <Tab eventKey="preview" title={t("common.preview")}>
          <PreviewTab examId={id} versionId={versionId} />
        </Tab>
        {draft && hasPermission(Permissions.ExamPublish) && (
          <Tab eventKey="publish" title="Publish">
            <PublishTab examId={id} versionId={versionId} replacing={exam.data.publishedVersionId !== null} onPublished={setVersion} />
          </Tab>
        )}
      </Tabs>
      {canEdit && (
        <RandomMatrixModal
          show={showMatrixModal}
          onHide={() => setShowMatrixModal(false)}
          examId={id}
          version={v}
          lockedCategoryId={exam.data.categoryId ?? null}
          onSuccess={setVersion}
        />
      )}
    </>
  );
}

function QuestionPicker({
  lockedCategoryId,
  existing,
  onAdd,
  busy,
  onOpenMatrix,
}: {
  /** Chuyên đề của đề (D-30): chỉ lấy câu của chuyên đề này. */
  lockedCategoryId: string | null;
  existing: VersionQuestion[];
  onAdd: (ids: string[], score: number | null) => void;
  busy: boolean;
  onOpenMatrix?: () => void;
}) {
  const list = useListQuery({ isActive: "true", pageSize: 10, ...(lockedCategoryId ? { categoryId: lockedCategoryId } : {}) });
  const categories = useActiveCategories();
  const query = useQuery({ queryKey: ["questions", "picker", list.params], queryFn: () => questionsApi.list(list.params) });
  const [selected, setSelected] = useState<string[]>([]);
  const [scoreValue, setScore] = useState<string>("");
  const score = parseScore(scoreValue);
  const scoreInvalid = scoreValue.trim() !== "" && score === null;
  const [showModal, setShowModal] = useState(false);
  const inVersion = new Set(existing.map((q) => q.sourceQuestionId));
  const { t } = useTranslation();

  const categoryOptions = useMemo<SearchableOption[]>(() => {
    return (categories.data?.items ?? []).map((c) => ({
      value: c.id,
      label: `${c.name} (${c.totalQuestionCount ?? c.questionCount} câu)`,
      code: c.code,
    }));
  }, [categories.data?.items]);

  const handleSelectAllPage = () => {
    const pageAvailable = query.data?.items.filter((q) => !inVersion.has(q.id)).map((q) => q.id) ?? [];
    setSelected(Array.from(new Set([...selected, ...pageAvailable])));
  };

  const handleClearAll = () => {
    setSelected([]);
  };

  return (
    <>
      <Card className="shadow-sm border">
        <Card.Body>
          <div className="d-flex justify-content-between align-items-center mb-2">
            <h2 className="h6 mb-0 fw-bold">Ngân hàng câu hỏi</h2>
            <div className="d-flex gap-1">
              {onOpenMatrix && (
                <Button size="sm" variant="outline-success" onClick={onOpenMatrix} title="Tạo câu hỏi theo ma trận độ khó">
                  Ma trận
                </Button>
              )}
              <Button size="sm" variant="outline-primary" onClick={() => setShowModal(true)}>
                Mở rộng
              </Button>
            </div>
          </div>

          {/* Bộ lọc tối ưu cho sidebar */}
          <div className="mb-2">
            <div className="mb-2">
              <SearchableSelect
                size="sm"
                disabled={!!lockedCategoryId}
                value={String(list.state.categoryId ?? "")}
                onChange={(val) => list.setFilter({ categoryId: val })}
                options={categoryOptions}
                placeholder="Tất cả chuyên đề"
                searchPlaceholder="Tìm theo mã hoặc tên..."
                clearable={true}
              />
            </div>
            <div className="d-flex gap-2">
              <div className="flex-grow-1">
                <SearchBox
                  value={list.state.keyword ?? ""}
                  onSearch={(keyword) => list.setFilter({ keyword })}
                  placeholder="Tìm nội dung / mã..."
                />
              </div>
              <Form.Select
                size="sm"
                style={{ width: "40%" }}
                value={String(list.state.questionType ?? "")}
                onChange={(e) => list.setFilter({ questionType: e.target.value })}
              >
                <option value="">Mọi loại</option>
                <option value="SINGLE_CHOICE">1 đáp án</option>
                <option value="MULTIPLE_CHOICE">Nhiều đáp án</option>
                <option value="TRUE_FALSE">Đúng/Sai</option>
                <option value="FILL_IN">Điền khuyết (ô vuông)</option>
              </Form.Select>
            </div>
          </div>

          {/* Thanh chọn nhanh */}
          <div className="d-flex justify-content-between align-items-center gap-1 mb-2">
            <div className="d-flex gap-1">
              <Button size="sm" variant="light" className="border py-0 px-2 small" onClick={handleSelectAllPage}>
                ✓ Chọn trang này
              </Button>
              {selected.length > 0 && (
                <Button size="sm" variant="light" className="border py-0 px-2 small text-secondary" onClick={handleClearAll}>
                  Bỏ chọn
                </Button>
              )}
            </div>
            <span className="small text-primary fw-bold">
              {selected.length > 0 ? `Đã chọn ${selected.length} câu` : ""}
            </span>
          </div>

          {query.isLoading && <Loading />}
          <ListGroup className="mb-2">
            {query.data?.items.map((q) => {
              const added = inVersion.has(q.id);
              const isChecked = added || selected.includes(q.id);
              return (
                <ListGroup.Item
                  key={q.id}
                  className={`d-flex gap-2 align-items-start p-2 ${isChecked && !added ? "bg-light border-primary" : ""}`}
                >
                  <Form.Check
                    aria-label={`Chọn ${q.code}`}
                    disabled={added}
                    checked={isChecked}
                    onChange={(e) => setSelected(e.target.checked ? [...selected, q.id] : selected.filter((x) => x !== q.id))}
                  />
                  <div className="small flex-grow-1 min-w-0">
                    <div className="d-flex flex-wrap align-items-center gap-1 mb-1">
                      <code>{q.code}</code>
                      <Badge bg="secondary" className="fw-normal">{q.categoryName || "Chưa phân loại"}</Badge>
                      <Badge bg="light" text="dark" className="border fw-normal">{t(`enums.questionType.${q.questionType}`)}</Badge>
                      {added && <Badge bg="success">Đã có trong đề</Badge>}
                    </div>
                    <div className="text-truncate">{markdownExcerpt(q.contentPreview)}</div>
                  </div>
                </ListGroup.Item>
              );
            })}
            {query.data?.items.length === 0 && (
              <div className="text-center py-3 text-secondary small">
                Không tìm thấy câu hỏi trong chuyên đề đã chọn.
              </div>
            )}
          </ListGroup>
          {query.data && <Pager data={query.data} onPage={list.setPage} />}
          <InputGroup size="sm" className="mt-2">
            <ScoreInput placeholder={t("scoring.addPlaceholder")} aria-label="Điểm" value={scoreValue} onChange={setScore} />
            <Button
              variant="primary"
              disabled={selected.length === 0 || busy || scoreInvalid}
              onClick={() => {
                onAdd(selected, score);
                setSelected([]);
              }}
            >
              Thêm {selected.length > 0 ? `${selected.length} ` : ""}câu vào đề
            </Button>
          </InputGroup>
        </Card.Body>
      </Card>

      {/* Modal mở rộng Ngân hàng câu hỏi để chọn tiện lợi */}
      <Modal show={showModal} onHide={() => setShowModal(false)} size="xl" centered>
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">Lấy câu hỏi từ Ngân hàng câu hỏi</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          <div className="bg-light p-3 rounded mb-3 border">
            <Row className="g-2 align-items-center">
              <Col md={4}>
                <Form.Label className="small fw-bold mb-1">Chuyên đề</Form.Label>
                <SearchableSelect
                  size="sm"
                  value={String(list.state.categoryId ?? "")}
                  onChange={(val) => list.setFilter({ categoryId: val })}
                  options={categoryOptions}
                  placeholder="-- Tất cả chuyên đề --"
                  searchPlaceholder="Tìm theo mã hoặc tên..."
                  clearable={true}
                />
              </Col>
              <Col md={4}>
                <Form.Label className="small fw-bold mb-1">Tìm kiếm</Form.Label>
                <SearchBox
                  value={list.state.keyword ?? ""}
                  onSearch={(keyword) => list.setFilter({ keyword })}
                  placeholder="Mã hoặc từ khóa nội dung..."
                />
              </Col>
              <Col md={2}>
                <Form.Label className="small fw-bold mb-1">Loại câu</Form.Label>
                <Form.Select
                  size="sm"
                  value={String(list.state.questionType ?? "")}
                  onChange={(e) => list.setFilter({ questionType: e.target.value })}
                >
                  <option value="">Tất cả loại</option>
                  <option value="SINGLE_CHOICE">1 đáp án</option>
                  <option value="MULTIPLE_CHOICE">Nhiều đáp án</option>
                  <option value="TRUE_FALSE">Đúng / Sai</option>
                  <option value="FILL_IN">Điền khuyết (ô vuông)</option>
                </Form.Select>
              </Col>
              <Col md={2}>
                <Form.Label className="small fw-bold mb-1">Độ khó</Form.Label>
                <Form.Select
                  size="sm"
                  value={String(list.state.difficulty ?? "")}
                  onChange={(e) => list.setFilter({ difficulty: e.target.value })}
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

          <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-2 p-2 bg-primary-subtle rounded border border-primary-subtle">
            <div className="d-flex align-items-center gap-2">
              <Button size="sm" variant="outline-primary" onClick={handleSelectAllPage}>
                ✓ Chọn tất cả trên trang
              </Button>
              <Button size="sm" variant="outline-secondary" disabled={selected.length === 0} onClick={handleClearAll}>
                Bỏ chọn tất cả
              </Button>
              <span className="small fw-bold text-primary">
                Đã chọn: {selected.length} câu hỏi
              </span>
            </div>
            <div className="d-flex align-items-center gap-2">
              <span className="small text-secondary">Điểm mỗi câu:</span>
              <ScoreInput size="sm" style={{ width: 150 }} aria-label={t("scoring.perQuestion")} placeholder={t("scoring.balanceLater")} value={scoreValue} onChange={setScore} />
            </div>
          </div>

          {query.isLoading && <Loading />}
          <div style={{ maxHeight: 400, overflowY: "auto" }}>
            <ListGroup className="mb-2">
              {query.data?.items.map((q) => {
                const added = inVersion.has(q.id);
                const isSelected = added || selected.includes(q.id);
                return (
                  <ListGroup.Item
                    key={q.id}
                    action={!added}
                    onClick={() => {
                      if (!added) {
                        setSelected(
                          selected.includes(q.id)
                            ? selected.filter((x) => x !== q.id)
                            : [...selected, q.id]
                        );
                      }
                    }}
                    className={`d-flex gap-3 align-items-start ${isSelected && !added ? "border-primary bg-light" : ""}`}
                  >
                    <Form.Check
                      className="mt-1"
                      disabled={added}
                      checked={isSelected}
                      onChange={() => {}}
                    />
                    <div className="flex-grow-1 min-w-0">
                      <div className="d-flex flex-wrap align-items-center gap-2 mb-1">
                        <code>{q.code}</code>
                        <Badge bg="secondary" className="fw-normal">{q.categoryName || "Chưa phân loại"}</Badge>
                        <Badge bg="info" text="dark" className="fw-normal">{t(`enums.questionType.${q.questionType}`)}</Badge>
                        {added ? (
                          <Badge bg="success">Đã có trong đề</Badge>
                        ) : (
                          q.difficulty && <Badge bg="light" text="dark" className="border fw-normal">{t(`enums.difficulty.${q.difficulty}`)}</Badge>
                        )}
                      </div>
                      <div className="small text-dark" style={{ lineHeight: 1.4 }}>
                        {markdownExcerpt(q.contentPreview)}
                      </div>
                    </div>
                  </ListGroup.Item>
                );
              })}
            </ListGroup>
          </div>
          {query.data && <Pager data={query.data} onPage={list.setPage} />}
        </Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" onClick={() => setShowModal(false)}>
            {t("common.cancel")}
          </Button>
          <Button
            variant="primary"
            disabled={selected.length === 0 || busy || scoreInvalid}
            onClick={() => {
              onAdd(selected, score);
              setSelected([]);
              setShowModal(false);
            }}
          >
            Thêm {selected.length > 0 ? `${selected.length} ` : ""}câu vào đề thi
          </Button>
        </Modal.Footer>
      </Modal>
    </>
  );
}

/** Ô điểm của một câu: trống khi chưa có điểm; rời ô với điểm hợp lệ và khác điểm đang lưu thì lưu. */
function QuestionScoreInput({ label, score, notCounted, onSave }: { label: string; score: number; notCounted: boolean; onSave: (score: number, onError: () => void) => void }) {
  const { t } = useTranslation();
  const [text, setText] = useState(() => scoreText(score));
  return (
    <ScoreInput
      size="sm"
      style={{ width: 124 }}
      aria-label={label}
      placeholder={t(notCounted ? "scoring.notCounted" : "scoring.missing")}
      value={text}
      onChange={setText}
      onBlur={() => {
        const value = parseScore(text);
        if (value !== null && value !== score) {
          // Không lưu được thì trả lại điểm đang lưu, không để ô hiện số chưa lưu
          onSave(value, () => setText(scoreText(score)));
        } else if (text.trim() === "") {
          setText(scoreText(score));
        }
      }}
    />
  );
}

/** Số thứ tự (đang hiện trên thẻ) của các câu cùng một nhóm biến thể, mỗi nhóm một dòng. */
function fixedInSameGroup(questions: VersionQuestion[]): number[][] {
  const groups = new Map<string, number[]>();
  questions.forEach((q, index) => {
    if (q.variantGroupId) groups.set(q.variantGroupId, [...(groups.get(q.variantGroupId) ?? []), index + 1]);
  });
  return [...groups.values()].filter((numbers) => numbers.length > 1);
}

function SelectedQuestions({
  examId,
  version,
  canEdit,
  change,
}: {
  examId: string;
  version: VersionDetail;
  canEdit: boolean;
  change: VersionChange;
}) {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const draft = version.status === "DRAFT";
  const essaysCounted = version.essayGradingMode === "MANUAL";
  const questions = [...version.questions].filter((q) => !draft || q.poolRuleId === null).sort((a, b) => a.order - b.order);
  const ruleOrder = new Map(version.poolRules.map((r) => [r.id, r.order]));
  const [keyEditing, setKeyEditing] = useState<VersionQuestion | null>(null);
  const [voiding, setVoiding] = useState<VersionQuestion | null>(null);
  const changedCount = questions.filter((q) => q.sourceChanged).length;
  // Câu cố định cùng nhóm biến thể: được phép, chỉ nhắc (D-106)
  const sameGroup = canEdit ? fixedInSameGroup(questions) : [];
  // Mở từ trang "Câu hỏi bị báo lỗi": cuộn tới đúng câu
  const { hash } = useLocation();
  useEffect(() => {
    if (hash.startsWith("#cau-")) document.getElementById(hash.slice(1))?.scrollIntoView({ block: "center" });
  }, [hash]);

  const move = (index: number, delta: number) => {
    const ids = questions.map((q) => q.id);
    const target = index + delta;
    [ids[index], ids[target]] = [ids[target]!, ids[index]!];
    change.mutate(() => examsApi.reorder(examId, version.id, ids));
  };

  return (
    <>
      {canEdit && changedCount > 0 && (
        <Alert variant="warning" className="d-flex justify-content-between align-items-center py-2">
          <span className="small">{changedCount} câu đã thay đổi trong ngân hàng sau khi thêm vào đề.</span>
          <Button size="sm" variant="outline-dark" onClick={() => change.mutate(() => examsApi.sync(examId, version.id))}>Đồng bộ tất cả</Button>
        </Alert>
      )}
      {canEdit && version.missingScoreCount > 0 && (
        <Alert variant="warning" className="small py-2" data-testid="missing-scores">{t("scoring.missingCount", { value: version.missingScoreCount })}</Alert>
      )}
      {sameGroup.map((numbers) => (
        <Alert key={numbers.join()} variant="warning" className="small py-2">
          {t("variantGroup.fixedTogether", { questions: numbers.join(", ") })}
        </Alert>
      ))}
      {questions.length === 0 && <p className="text-secondary">Chưa có câu hỏi.</p>}
      {questions.map((q, index) => (
        <Card key={q.id} id={`cau-${q.id}`} className={`mb-2 ${hash === `#cau-${q.id}` ? "question-target" : ""}`}>
          <Card.Body className="py-2">
            <div className="d-flex justify-content-between align-items-start gap-2">
              <div className="small">
                <strong>Câu {index + 1}</strong> <Badge bg="light" text="dark">{t(`enums.questionType.${q.questionType}`)}</Badge>{" "}
                {q.sourceCode && <code>{q.sourceCode}</code>} {q.sourceChanged && <Badge bg="warning" text="dark">Câu gốc đã thay đổi</Badge>}{" "}
                {q.isVoided && <Badge bg="dark">Đã hủy</Badge>}{" "}
                {q.poolRuleId && <Badge bg="info-subtle" text="dark">Pool {ruleOrder.get(q.poolRuleId)}</Badge>}
              </div>
              <div className="d-flex gap-1 align-items-center">
                {canEdit ? (
                  <>
                    {/* key theo điểm: điểm đổi từ thẻ Cân đối điểm thì ô nạp lại giá trị mới */}
                    <QuestionScoreInput
                      key={q.score}
                      label={`Điểm câu ${index + 1}`}
                      score={q.score}
                      notCounted={q.questionType === "ESSAY" && !essaysCounted}
                      onSave={(value, onError) => change.mutate(() => examsApi.setQuestionScore(examId, version.id, q.id, value), { onError })}
                    />
                    <Button size="sm" variant="outline-secondary" aria-label="Lên" disabled={index === 0 || change.isPending} onClick={() => move(index, -1)}>↑</Button>
                    <Button size="sm" variant="outline-secondary" aria-label="Xuống" disabled={index === questions.length - 1 || change.isPending} onClick={() => move(index, 1)}>↓</Button>
                    {q.sourceChanged && (
                      <Button size="sm" variant="outline-warning" onClick={() => change.mutate(() => examsApi.sync(examId, version.id, [q.id]))}>Đồng bộ</Button>
                    )}
                    <Button size="sm" variant="outline-danger" aria-label={`Xóa câu ${index + 1}`} onClick={() => change.mutate(() => examsApi.removeQuestion(examId, version.id, q.id))}>✕</Button>
                  </>
                ) : (
                  <>
                    <Badge bg="secondary">
                      {q.score > 0 ? `${formatNumber(q.score)} điểm` : t(q.questionType === "ESSAY" && !essaysCounted ? "scoring.notCounted" : "scoring.missing")}
                    </Badge>
                    {version.status !== "DRAFT" && hasPermission(Permissions.ExamRegrade) && !q.isVoided && (
                      <>
                        <Button size="sm" variant="outline-primary" onClick={() => setKeyEditing(q)}>Sửa đáp án</Button>
                        <Button size="sm" variant="outline-danger" onClick={() => setVoiding(q)}>Hủy câu</Button>
                      </>
                    )}
                  </>
                )}
              </div>
            </div>
            <div className="mt-1">
              <MarkdownView content={q.content} format={q.contentFormat} media={version.media} />
            </div>
            <div className="small text-secondary">
              Đáp án:{" "}
              {q.questionType === "FILL_IN"
                ? q.answerDataType === "NUMBER"
                  ? `${formatAnswerNumber(q.correctAnswerNumber)} (±${formatAnswerNumber(q.numericTolerance)})`
                  : q.acceptedAnswers.join(" / ")
                : q.options.filter((o) => o.isCorrect).map((o) => o.optionCode).join(", ")}
            </div>
          </Card.Body>
        </Card>
      ))}
      <AnswerKeyModal examId={examId} version={version} question={keyEditing} onHide={() => setKeyEditing(null)} />
      <VoidDialog examId={examId} version={version} question={voiding} onHide={() => setVoiding(null)} />
    </>
  );
}

function useRegrade(examId: string, version: VersionDetail, onDone: () => void) {
  const toast = useToast();
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (run: () => Promise<{ affectedAttempts: number; changedResults: number }>) => run(),
    onSuccess: (summary) => {
      toast.success(`Đã chấm lại ${summary.affectedAttempts} lượt thi, ${summary.changedResults} kết quả thay đổi.`);
      void queryClient.invalidateQueries({ queryKey: ["version", version.id] });
      void queryClient.invalidateQueries({ queryKey: ["exam", examId] });
      // Hủy câu tự luận làm đổi số bài chờ chấm (D-90)
      void queryClient.invalidateQueries({ queryKey: ["essay-grading"] });
      void queryClient.invalidateQueries({ queryKey: ["manual-grading"] });
      onDone();
    },
  });
}

function AnswerKeyModal(props: { examId: string; version: VersionDetail; question: VersionQuestion | null; onHide: () => void }) {
  // key theo câu hỏi: mở cho câu khác thì form khởi tạo lại từ đáp án hiện tại
  return props.question ? <AnswerKeyForm key={props.question.id} {...props} question={props.question} /> : null;
}

function AnswerKeyForm({ examId, version, question, onHide }: { examId: string; version: VersionDetail; question: VersionQuestion; onHide: () => void }) {
  const { t } = useTranslation();
  const [key, setKey] = useState(() => initialKey(question));
  const [error, setError] = useState<AnswerKeyError | null>(null);
  const [reason, setReason] = useState("");
  const regrade = useRegrade(examId, version, onHide);

  const submit = () => {
    const next = buildKey(question, key);
    if ("error" in next) {
      setError(next.error);
      return;
    }
    regrade.mutate(() => examsApi.correctAnswerKey(examId, version.id, question.id, { ...next.body, reason: reason.trim() }));
  };

  return (
    <Modal show onHide={onHide} centered>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">Sửa đáp án và chấm lại</Modal.Title>
      </Modal.Header>
      <Modal.Body>
        {regrade.error && <Alert variant="danger">{describeError(regrade.error)}</Alert>}
        <MediaUrls value={version.media}>
          <MarkdownView content={question.content} format={question.contentFormat} />
          <AnswerKeyFields
            question={question}
            value={key}
            onChange={(next) => {
              setKey(next);
              setError(null);
            }}
          />
        </MediaUrls>
        {error && <div className="small text-danger mt-1" role="alert">{t(`answerEdit.errors.${error}`)}</div>}
        <Form.Group className="mt-3" controlId="ak-reason">
          <Form.Label>Lý do *</Form.Label>
          <Form.Control as="textarea" rows={2} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Form.Group>
        <p className="small text-secondary mt-2 mb-0">Mọi bài đã nộp của phiên bản này sẽ được chấm lại; điểm cũ được lưu vào lịch sử.</p>
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>Hủy</Button>
        <Button disabled={!reason.trim() || regrade.isPending} onClick={submit}>
          Lưu và chấm lại
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

function VoidDialog({ examId, version, question, onHide }: { examId: string; version: VersionDetail; question: VersionQuestion | null; onHide: () => void }) {
  const regrade = useRegrade(examId, version, onHide);
  return (
    <ConfirmDialog
      show={!!question}
      title={`Hủy câu ${question?.order ?? ""}`}
      body="Mọi thí sinh được trọn điểm câu này và toàn bộ bài đã nộp sẽ được chấm lại."
      variant="danger"
      requireReason
      busy={regrade.isPending}
      onCancel={onHide}
      onConfirm={(reason) => regrade.mutate(() => examsApi.voidQuestion(examId, version.id, question!.id, reason))}
    />
  );
}

/**
 * Cấu hình phiên bản (thời lượng, tỉ lệ đạt, hiển thị điểm / xem lại, xáo, gợi ý): tự lưu khi thay đổi, không có nút Lưu.
 * Mỗi lần lưu dùng rowVersion mới nhất của version (thêm / bớt câu ở tab khác cũng đổi rowVersion).
 */
function SettingsTab({
  examId,
  version,
  canEdit,
  onSaved,
  practice,
}: {
  examId: string;
  version: VersionDetail;
  canEdit: boolean;
  onSaved: (v: VersionDetail) => void;
  practice?: boolean;
}) {
  const [value, setValue] = useState<VersionSettingsValue>({
    durationMinutes: version.durationMinutes,
    passPercentage: version.passPercentage,
    scoreVisibility: version.scoreVisibility,
    reviewPolicy: version.reviewPolicy,
    shuffleQuestions: version.shuffleQuestions,
    shuffleOptions: version.shuffleOptions,
    hintsEnabled: version.hintsEnabled,
    maxHints: version.maxHints,
    essayGradingMode: version.essayGradingMode ?? "NONE",
  });
  const versionRef = useRef(version);
  useEffect(() => {
    versionRef.current = version;
  });
  const autosave = useAutoSave<typeof value>({
    enabled: canEdit,
    save: async (next) => {
      const saved = await examsApi.updateVersion(examId, versionRef.current.id, { ...next, rowVersion: versionRef.current.rowVersion });
      versionRef.current = saved;
      onSaved(saved);
    },
  });
  return (
    <Card>
      <Card.Body>
        <div className="d-flex justify-content-end mb-2">
          <AutosaveIndicator status={autosave.status} canEdit={canEdit} />
        </div>
        {autosave.status.kind === "error" && (
          <Alert variant="danger" className="py-2 small">
            {autosave.status.message}
          </Alert>
        )}
        <div onBlur={() => void autosave.flush()}>
          <VersionSettingsFields
            value={value}
            onChange={(next) => {
              setValue(next);
              autosave.schedule(next);
            }}
            disabled={!canEdit}
            practice={practice}
          />
        </div>
        <p className="small text-secondary mt-2 mb-0">
          “Xem lại bài ngay sau khi nộp” chỉ dùng được khi đề có 1 lượt thi; “sau khi đề đóng” cần đặt thời điểm đóng.
        </p>
      </Card.Body>
    </Card>
  );
}

function PreviewTab({ examId, versionId }: { examId: string; versionId: string }) {
  const query = useQuery({ queryKey: ["preview", versionId], queryFn: () => examsApi.preview(examId, versionId) });
  if (query.error) {
    return <ErrorAlert error={query.error} />;
  }
  if (!query.data) {
    return <Loading />;
  }
  const p = query.data;
  return (
    <MediaUrls value={p.media}>
      <Alert variant="secondary" className="small">Hiển thị đúng như học viên thấy (không có đáp án). Chế độ xem trước không lưu và không tính giờ.</Alert>
      {p.instructions && (
        <Card className="mb-3">
          <Card.Body>
            <MarkdownView content={p.instructions} />
          </Card.Body>
        </Card>
      )}
      {p.questions.map((q) => (
        <div className="mb-3" key={q.id}>
          <QuestionCard
            question={q}
            total={p.questionCount}
            draft={{ selectedOptions: [], answerText: null, isMarkedForReview: false }}
            onSelect={() => undefined}
            onText={() => undefined}
            onMark={() => undefined}
            readOnly
          />
        </div>
      ))}
    </MediaUrls>
  );
}

function PublishTab({ examId, versionId, replacing, onPublished }: { examId: string; versionId: string; /** Đề đang có phiên bản được dùng. */ replacing: boolean; onPublished: (v: VersionDetail) => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [validation, setValidation] = useState<PublishValidation | null>(null);
  const [confirm, setConfirm] = useState(false);
  const validate = useMutation({ mutationFn: () => examsApi.validate(examId, versionId), onSuccess: setValidation, onError: (e) => toast.error(e) });
  const publish = useMutation({
    mutationFn: () => examsApi.publish(examId, versionId),
    onSuccess: (v) => {
      setConfirm(false);
      onPublished(v);
      toast.success("Đã publish phiên bản.");
    },
  });

  return (
    <Card>
      <Card.Body>
        <p>Kiểm tra toàn bộ điều kiện trước khi publish. Sau khi publish, phiên bản không thể chỉnh sửa.</p>
        <Button variant="outline-primary" onClick={() => validate.mutate()} disabled={validate.isPending}>Kiểm tra</Button>
        {validation && (
          <div className="mt-3">
            {validation.isValid ? (
              <Alert variant="success">Phiên bản hợp lệ, có thể publish.</Alert>
            ) : (
              <Alert variant="danger">
                <strong>Chưa thể publish:</strong>
                <ul className="mb-0">
                  {validation.issues.map((issue, i) => (
                    <li key={i}>{issue.message}</li>
                  ))}
                </ul>
              </Alert>
            )}
            {validation.isValid && <Button onClick={() => setConfirm(true)}>Publish</Button>}
          </div>
        )}
        {publish.error && <ErrorAlert error={publish.error} />}
      </Card.Body>
      <ConfirmDialog
        show={confirm}
        title="Publish phiên bản"
        body={`Phiên bản đang dùng (nếu có) sẽ chuyển sang lưu trữ; lượt thi đang làm trên phiên bản cũ vẫn tiếp tục bình thường.${replacing ? ` ${t("answerEdit.retakeWarning")}` : ""}`}
        busy={publish.isPending}
        onCancel={() => setConfirm(false)}
        onConfirm={() => publish.mutate()}
      />
    </Card>
  );
}
