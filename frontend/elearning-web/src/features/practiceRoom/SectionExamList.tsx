import { useEffect, useState } from "react";
import { Button, Form, ListGroup } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { practiceRoomApi } from "../../services/api";
import { Pager, SearchBox } from "../../components/common/DataTable";
import { ConfirmDialog, Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import type { PracticeRoomExam, PracticeSection } from "../../types/api";
import { PracticeExamInfo } from "./PracticeExamInfo";
import { BATCH_LIMIT, invalidatePracticeRoom, toggleSelection } from "./practiceRoomLogic";
import { CopyStudentLinkButton } from "../exams/CopyStudentLinkButton";

const PAGE_SIZE = 20;

/** Danh sách đề của một mục: tìm, chọn nhiều để bỏ, sắp thứ tự (mũi tên, số vị trí, kéo thả). */
export function SectionExamList({ section, onAdd }: { section: PracticeSection; onAdd: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [keyword, setKeyword] = useState("");
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<ReadonlySet<string>>(new Set());
  const [removing, setRemoving] = useState<string[] | null>(null);
  const [dragged, setDragged] = useState<string | null>(null);
  const [dropTarget, setDropTarget] = useState<string | null>(null);

  const query = useQuery({
    queryKey: ["practice-exams", section.id, keyword, page],
    queryFn: () => practiceRoomApi.exams(section.id, { page, pageSize: PAGE_SIZE, keyword: keyword || undefined }),
    placeholderData: keepPreviousData,
  });

  // Bỏ hết đề của trang cuối thì lùi về trang còn dữ liệu
  const totalPages = query.data?.totalPages;
  useEffect(() => {
    if (totalPages !== undefined && page > Math.max(1, totalPages)) {
      setPage(Math.max(1, totalPages));
    }
  }, [page, totalPages]);

  const move = useMutation({
    mutationFn: ({ examId, position }: { examId: string; position: number }) =>
      practiceRoomApi.moveExam(section.id, examId, position),
    onSettled: () => invalidatePracticeRoom(queryClient),
    onError: (error) => toast.error(error),
  });
  const remove = useMutation({
    mutationFn: (ids: string[]) => practiceRoomApi.removeExams(section.id, ids),
    onSuccess: (result, ids) => {
      toast.success(t("practiceRoom.removed", { count: result.changed }));
      setSelected((current) => toggleSelection(current, ids, false));
      setRemoving(null);
    },
    onError: (error) => {
      toast.error(error);
      setRemoving(null);
    },
    onSettled: () => invalidatePracticeRoom(queryClient),
  });

  const items = query.data?.items ?? [];
  const pageSelected = items.length > 0 && items.every((e) => selected.has(e.examId));
  // Kéo thả chỉ khi xem đúng thứ tự của mục (không lọc)
  const canDrag = !keyword && !move.isPending;

  const drop = (target: PracticeRoomExam) => {
    if (dragged && dragged !== target.examId && target.position != null) {
      move.mutate({ examId: dragged, position: target.position });
    }
    setDragged(null);
    setDropTarget(null);
  };

  return (
    <>
      <div className="d-flex flex-wrap gap-2 align-items-center mb-2">
        <div style={{ maxWidth: 380, width: "100%" }}>
          <SearchBox
            value={keyword}
            placeholder={t("practiceRoom.searchInSection")}
            onSearch={(value) => {
              setKeyword(value);
              setPage(1);
            }}
          />
        </div>
        {items.length > 1 && <span className="small text-secondary d-none d-md-inline">{t("practiceRoom.dragHint")}</span>}
      </div>

      {query.error && <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />}
      {query.isLoading && <Loading />}
      {query.data && items.length === 0 && (
        <>
          <Empty text={t(keyword ? "practiceRoom.noSearchResult" : "practiceRoom.emptySection")} />
          {!keyword && (
            <div className="text-center">
              <Button onClick={onAdd}>
                <i className="bi bi-plus-lg me-1" aria-hidden="true" />
                {t("practiceRoom.addExams")}
              </Button>
            </div>
          )}
        </>
      )}

      {query.data && items.length > 0 && (
        <>
          <div className="d-flex flex-wrap gap-2 align-items-center mb-2">
            <Form.Check
              id="section-select-page"
              label={t("practiceRoom.selectPage")}
              checked={pageSelected}
              onChange={(e) => setSelected((current) => toggleSelection(current, items.map((x) => x.examId), e.target.checked))}
            />
            {selected.size > 0 && (
              <>
                <Button size="sm" variant="outline-danger" className="ms-auto" onClick={() => setRemoving([...selected])}>
                  <i className="bi bi-trash me-1" aria-hidden="true" />
                  {t("practiceRoom.removeSelected", { count: selected.size })}
                </Button>
                <Button size="sm" variant="link" onClick={() => setSelected(new Set())}>
                  {t("practiceRoom.clearSelection")}
                </Button>
              </>
            )}
            {selected.size >= BATCH_LIMIT && (
              <span className="small text-danger">{t("practiceRoom.batchLimit", { max: BATCH_LIMIT })}</span>
            )}
          </div>
          <ListGroup className="mb-3" aria-busy={query.isFetching}>
            {items.map((exam) => {
              const position = exam.position ?? 1;
              return (
                <ListGroup.Item
                  key={exam.examId}
                  className={`practice-row ${dropTarget === exam.examId ? "is-drop-target" : ""}`}
                  draggable={canDrag}
                  onDragStart={(e) => {
                    e.dataTransfer.effectAllowed = "move";
                    e.dataTransfer.setData("text/plain", exam.examId);
                    setDragged(exam.examId);
                  }}
                  onDragOver={(e) => {
                    if (dragged) {
                      e.preventDefault();
                      setDropTarget(exam.examId);
                    }
                  }}
                  onDrop={(e) => {
                    e.preventDefault();
                    drop(exam);
                  }}
                  onDragEnd={() => {
                    setDragged(null);
                    setDropTarget(null);
                  }}
                >
                  <Form.Check
                    aria-label={t("practiceRoom.selectExam", { name: exam.name })}
                    checked={selected.has(exam.examId)}
                    onChange={(e) => setSelected((current) => toggleSelection(current, [exam.examId], e.target.checked))}
                  />
                  <PositionInput
                    key={position}
                    position={position}
                    disabled={move.isPending}
                    onMove={(to) => move.mutate({ examId: exam.examId, position: to })}
                  />
                  <PracticeExamInfo exam={exam} />
                  <div className="practice-row-actions">
                    <CopyStudentLinkButton compact examId={exam.examId} slug={exam.slug} status={exam.status} accessMode={exam.accessMode} />
                    <Button
                      size="sm"
                      variant="outline-secondary"
                      aria-label={t("practiceRoom.moveUp", { name: exam.name })}
                      disabled={move.isPending || position <= 1}
                      onClick={() => move.mutate({ examId: exam.examId, position: position - 1 })}
                    >
                      <i className="bi bi-arrow-up" aria-hidden="true" />
                    </Button>
                    <Button
                      size="sm"
                      variant="outline-secondary"
                      aria-label={t("practiceRoom.moveDown", { name: exam.name })}
                      disabled={move.isPending || position >= section.examCount}
                      onClick={() => move.mutate({ examId: exam.examId, position: position + 1 })}
                    >
                      <i className="bi bi-arrow-down" aria-hidden="true" />
                    </Button>
                    <Button
                      size="sm"
                      variant="outline-danger"
                      aria-label={t("practiceRoom.removeExam", { name: exam.name })}
                      title={t("practiceRoom.remove")}
                      onClick={() => setRemoving([exam.examId])}
                    >
                      <i className="bi bi-x-lg" aria-hidden="true" />
                    </Button>
                  </div>
                </ListGroup.Item>
              );
            })}
          </ListGroup>
          <Pager data={query.data} onPage={setPage} label={t("practiceRoom.examCount", { count: query.data.totalCount })} />
        </>
      )}

      <ConfirmDialog
        show={removing !== null}
        title={t("practiceRoom.remove")}
        body={t("practiceRoom.removeBody", { count: removing?.length ?? 0, name: section.name })}
        confirmText={t("practiceRoom.remove")}
        variant="danger"
        busy={remove.isPending}
        onCancel={() => setRemoving(null)}
        onConfirm={() => removing && remove.mutate(removing)}
      />
    </>
  );
}

/** Số thứ tự của đề; sửa số rồi Enter (hoặc rời ô) để chuyển tới vị trí đó, kể cả sang trang khác. */
function PositionInput({ position, disabled, onMove }: { position: number; disabled: boolean; onMove: (position: number) => void }) {
  const { t } = useTranslation();
  const [value, setValue] = useState(String(position));

  const commit = () => {
    const next = Number.parseInt(value, 10);
    if (Number.isInteger(next) && next > 0 && next !== position) {
      onMove(next);
    }
    setValue(String(position));
  };

  return (
    <Form
      onSubmit={(e) => {
        e.preventDefault();
        commit();
      }}
    >
      <Form.Control
        size="sm"
        className="practice-position text-center"
        style={{ width: "3.5rem" }}
        inputMode="numeric"
        aria-label={t("practiceRoom.position", { position })}
        title={t("practiceRoom.moveTo")}
        value={value}
        disabled={disabled}
        onFocus={(e) => e.target.select()}
        onChange={(e) => setValue(e.target.value.replace(/\D/g, ""))}
        onBlur={commit}
      />
    </Form>
  );
}
