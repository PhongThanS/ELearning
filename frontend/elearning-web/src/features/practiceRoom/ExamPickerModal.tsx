import { useEffect, useState } from "react";
import { Badge, Button, Col, Form, InputGroup, ListGroup, Modal, Row, Spinner } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { practiceRoomApi } from "../../services/api";
import { Pager } from "../../components/common/DataTable";
import { Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { useActiveCategories } from "../../hooks/useCategories";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import type { PracticeRoomExam, PracticeSection } from "../../types/api";
import { PracticeExamInfo } from "./PracticeExamInfo";
import { BATCH_LIMIT, invalidatePracticeRoom, toggleSelection } from "./practiceRoomLogic";

const SEARCH_DELAY_MS = 300;

/**
 * Chọn đề để thêm vào một mục: tìm theo mã / tên, lọc, chọn nhiều đề qua nhiều trang rồi thêm một lần.
 * Đề đã có trong mục hiện nhãn và không chọn lại được.
 */
export function ExamPickerModal({ section, onClose }: { section: PracticeSection; onClose: () => void }) {
  const { t } = useTranslation();
  const { hasPermission } = useAuth();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [text, setText] = useState("");
  const [filters, setFilters] = useState({ keyword: "", kind: "", status: "", categoryId: "", hideAdded: false, unplaced: false });
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());

  const changeFilter = (patch: Partial<typeof filters>) => {
    setFilters((current) => ({ ...current, ...patch }));
    setPage(1);
  };

  // Gõ tới đâu tìm tới đó, chờ ngừng gõ một chút để không gọi API từng phím
  useEffect(() => {
    const keyword = text.trim();
    if (keyword === filters.keyword) {
      return;
    }
    const timer = window.setTimeout(() => changeFilter({ keyword }), SEARCH_DELAY_MS);
    return () => window.clearTimeout(timer);
  }, [text, filters.keyword]);

  const query = useQuery({
    queryKey: ["practice-candidates", section.id, filters, page],
    queryFn: () =>
      practiceRoomApi.candidates(section.id, {
        page,
        pageSize: 20,
        keyword: filters.keyword || undefined,
        kind: filters.kind || undefined,
        status: filters.status || undefined,
        categoryId: filters.categoryId || undefined,
        hideAdded: filters.hideAdded || undefined,
        unplaced: filters.unplaced || undefined,
      }),
    placeholderData: keepPreviousData,
  });

  const add = useMutation({
    mutationFn: () => practiceRoomApi.addExams(section.id, [...selected]),
    onSuccess: (result) => {
      toast.success(t("practiceRoom.added", { count: result.changed }));
      invalidatePracticeRoom(queryClient);
      onClose();
    },
    // Đề vừa bị xóa / đổi trạng thái: tải lại danh sách để chọn lại
    onError: () => invalidatePracticeRoom(queryClient),
  });

  const selectable = (query.data?.items ?? []).filter((e) => !e.added);
  const pageSelected = selectable.length > 0 && selectable.every((e) => selected.has(e.examId));
  const full = selected.size >= BATCH_LIMIT;

  return (
    <Modal show onHide={onClose} size="xl" fullscreen="md-down" scrollable>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          {t("practiceRoom.pickerTitle", { name: section.name })}
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <p className="small text-secondary">{t("practiceRoom.accessNote")}</p>
        <InputGroup className="mb-2">
          <InputGroup.Text aria-hidden="true">
            <i className="bi bi-search" />
          </InputGroup.Text>
          <Form.Control
            type="search"
            autoFocus
            aria-label={t("practiceRoom.pickerSearch")}
            placeholder={t("practiceRoom.pickerSearch")}
            value={text}
            onChange={(e) => setText(e.target.value)}
          />
        </InputGroup>
        <Row className="g-2 mb-2">
          <Col xs={6} md={3}>
            <Form.Select
              size="sm"
              aria-label={t("practiceRoom.kindFilter")}
              value={filters.kind}
              onChange={(e) => changeFilter({ kind: e.target.value })}
            >
              <option value="">{t("practiceRoom.allKinds")}</option>
              <option value="PRACTICE">{t("practiceRoom.kindPractice")}</option>
              <option value="GRADED">{t("practiceRoom.kindGraded")}</option>
            </Form.Select>
          </Col>
          <Col xs={6} md={3}>
            <Form.Select
              size="sm"
              aria-label={t("practiceRoom.statusFilter")}
              value={filters.status}
              onChange={(e) => changeFilter({ status: e.target.value })}
            >
              <option value="">{t("practiceRoom.allStatuses")}</option>
              <option value="PUBLISHED">{t("enums.examStatus.PUBLISHED")}</option>
              <option value="CLOSED">{t("enums.examStatus.CLOSED")}</option>
            </Form.Select>
          </Col>
          {hasPermission(Permissions.CategoryView) && (
            <Col xs={12} md={6}>
              <CategoryFilter value={filters.categoryId} onChange={(categoryId) => changeFilter({ categoryId })} />
            </Col>
          )}
        </Row>
        <div className="d-flex flex-wrap column-gap-3 row-gap-1 mb-3 small">
          <Form.Check
            id="picker-hide-added"
            label={t("practiceRoom.hideAdded")}
            checked={filters.hideAdded}
            onChange={(e) => changeFilter({ hideAdded: e.target.checked })}
          />
          <Form.Check
            id="picker-unplaced"
            label={t("practiceRoom.unplaced")}
            checked={filters.unplaced}
            onChange={(e) => changeFilter({ unplaced: e.target.checked })}
          />
        </div>

        <ErrorAlert error={add.error} />
        {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
        {query.isLoading && <Loading />}
        {query.data && query.data.items.length === 0 && <Empty text={t("practiceRoom.noCandidates")} />}
        {query.data && query.data.items.length > 0 && (
          <div aria-busy={query.isFetching}>
            <Form.Check
              id="picker-select-page"
              className="mb-2 fw-semibold"
              label={t("practiceRoom.selectPage")}
              checked={pageSelected}
              disabled={selectable.length === 0}
              onChange={(e) =>
                setSelected((current) => toggleSelection(current, selectable.map((x) => x.examId), e.target.checked))
              }
            />
            <ListGroup className={`mb-3 ${query.isPlaceholderData ? "opacity-50" : ""}`}>
              {query.data.items.map((exam) => (
                <CandidateRow
                  key={exam.examId}
                  exam={exam}
                  checked={selected.has(exam.examId)}
                  disabled={exam.added || (full && !selected.has(exam.examId))}
                  onToggle={(checked) => setSelected((current) => toggleSelection(current, [exam.examId], checked))}
                />
              ))}
            </ListGroup>
            <Pager data={query.data} onPage={setPage} label={t("practiceRoom.examCount", { count: query.data.totalCount })} />
          </div>
        )}
      </Modal.Body>
      <Modal.Footer className="justify-content-between">
        <div className="small" aria-live="polite">
          {t("practiceRoom.selected", { count: selected.size })}
          {selected.size > 0 && (
            <Button variant="link" size="sm" onClick={() => setSelected(new Set())}>
              {t("practiceRoom.clearSelection")}
            </Button>
          )}
          {full && <div className="text-danger">{t("practiceRoom.batchLimit", { max: BATCH_LIMIT })}</div>}
        </div>
        <div className="d-flex gap-2">
          <Button variant="secondary" onClick={onClose}>
            {t("common.close")}
          </Button>
          <Button disabled={selected.size === 0 || add.isPending} onClick={() => add.mutate()}>
            {add.isPending && <Spinner animation="border" size="sm" className="me-2" />}
            {t("practiceRoom.addSelected", { count: selected.size })}
          </Button>
        </div>
      </Modal.Footer>
    </Modal>
  );
}

function CandidateRow({
  exam,
  checked,
  disabled,
  onToggle,
}: {
  exam: PracticeRoomExam;
  checked: boolean;
  disabled: boolean;
  onToggle: (checked: boolean) => void;
}) {
  const { t } = useTranslation();
  return (
    // Bấm cả dòng để chọn (dễ bấm trên điện thoại); ô tích vẫn dùng được bằng bàn phím
    <ListGroup.Item
      className={`practice-row ${checked ? "bg-primary-subtle" : ""}`}
      role="listitem"
      onClick={() => !disabled && onToggle(!checked)}
      style={{ cursor: disabled ? "default" : "pointer" }}
    >
      <Form.Check
        aria-label={t("practiceRoom.selectExam", { name: exam.name })}
        checked={checked || exam.added}
        disabled={disabled}
        onClick={(e) => e.stopPropagation()}
        onChange={(e) => onToggle(e.target.checked)}
      />
      <PracticeExamInfo
        exam={exam}
        extra={
          exam.added && (
            <Badge bg="success">
              <i className="bi bi-check2 me-1" aria-hidden="true" />
              {t("practiceRoom.alreadyAdded")}
            </Badge>
          )
        }
      />
    </ListGroup.Item>
  );
}

/** Tách riêng để chỉ gọi API chuyên đề khi người dùng có quyền Category.View. */
function CategoryFilter({ value, onChange }: { value: string; onChange: (id: string) => void }) {
  const { t } = useTranslation();
  const categories = useActiveCategories();
  return (
    <Form.Select size="sm" aria-label={t("practiceRoom.categoryFilter")} value={value} onChange={(e) => onChange(e.target.value)}>
      <option value="">{t("practiceRoom.allCategories")}</option>
      {categories.data?.items.map((c) => (
        <option key={c.id} value={c.id}>
          {c.name}
        </option>
      ))}
    </Form.Select>
  );
}
