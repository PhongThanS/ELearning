import { useEffect, useRef, useState } from "react";
import { Alert, Badge, Button, Col, Form, Row } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useSearchParams } from "react-router";
import { DataTable, PageHeader, SearchBox, type Column } from "../../components/common/DataTable";
import { Empty } from "../../components/common/Feedback";
import { MarkdownView } from "../../components/common/MarkdownView";
import { QuestionSetSelect } from "../../components/common/QuestionSetSelect";
import { SearchableSelect } from "../../components/common/SearchableSelect";
import { useActiveCategories } from "../../hooks/useCategories";
import { similarPairsApi } from "../../services/api";
import type { QuestionPairKind, QuestionType, SimilarPair, SimilarPairQuestion, SimilarPairStatus } from "../../types/api";
import { markdownExcerpt } from "../../utils/format";
import { KIND_VARIANT, PAIR_KINDS } from "./similarPairKinds";
import { SimilarPairPanel } from "./SimilarPairPanel";

const STATUSES: SimilarPairStatus[] = ["OPEN", "NOT_DUPLICATE", "SAME_GROUP"];
const QUESTION_TYPES: QuestionType[] = ["SINGLE_CHOICE", "MULTIPLE_CHOICE", "TRUE_FALSE", "FILL_IN", "ESSAY"];
const SIMILARITIES = [70, 75, 80, 85, 90, 95];
const DEFAULT_SIMILARITY = 80;
const PAGE_SIZE = 20;
const PROGRESS_POLL_MS = 15_000;

/** Bộ lọc nằm trên URL: tải lại trang, hoặc mở cặp rồi bấm Back, thì vẫn đúng danh sách đang xem. */
function readFilters(params: URLSearchParams) {
  const minSimilarity = Number(params.get("minSimilarity"));
  return {
    kind: PAIR_KINDS.find((k) => k === params.get("kind")) ?? "",
    minSimilarity: SIMILARITIES.includes(minSimilarity) ? minSimilarity : DEFAULT_SIMILARITY,
    categoryId: params.get("categoryId") ?? "",
    questionType: QUESTION_TYPES.find((q) => q === params.get("questionType")) ?? "",
    questionSetId: params.get("questionSetId") ?? "",
    keyword: params.get("keyword") ?? "",
    status: STATUSES.find((s) => s === params.get("status")) ?? "OPEN",
    page: Math.max(1, Number.parseInt(params.get("page") ?? "", 10) || 1),
  };
}

type Filters = ReturnType<typeof readFilters>;

function writeFilters(filters: Filters, pairId?: string): URLSearchParams {
  const params = new URLSearchParams();
  const { page, minSimilarity, status, ...rest } = filters;
  Object.entries(rest).forEach(([key, value]) => value && params.set(key, value));
  if (minSimilarity !== DEFAULT_SIMILARITY) params.set("minSimilarity", String(minSimilarity));
  if (status !== "OPEN") params.set("status", status);
  if (page > 1) params.set("page", String(page));
  if (pairId) params.set("pair", pairId);
  return params;
}

/** Ngưỡng chỉ có nghĩa với cặp "Gần giống" chưa xử lý; cặp đã xử lý phải tìm lại được dù giống bao nhiêu phần trăm. */
const usesSimilarity = ({ status, kind }: Filters) => status === "OPEN" && (kind === "" || kind === "SIMILAR");

const pairsQuery = (filters: Filters) => ({
  queryKey: ["similar-pairs", "list", filters],
  queryFn: () =>
    similarPairsApi.list({
      ...Object.fromEntries(Object.entries(filters).filter(([, value]) => value !== "")),
      minSimilarity: usesSimilarity(filters) ? filters.minSimilarity : undefined,
      pageSize: PAGE_SIZE,
    }),
});

/** Màn "Rà câu trùng" (D-105): danh sách các cặp câu giống nhau, mở từng cặp để so và xử lý. */
export function SimilarPairsPage() {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [params, setParams] = useSearchParams();
  const filters = readFilters(params);
  const pairId = params.get("pair");
  const list = useQuery(pairsQuery(filters));
  const progress = useQuery({
    queryKey: ["similar-pairs", "progress"],
    queryFn: similarPairsApi.progress,
    refetchInterval: ({ state }) => (state.data && state.data.processedQuestions < state.data.totalQuestions ? PROGRESS_POLL_MS : false),
  });
  const preparing = !!progress.data && progress.data.processedQuestions < progress.data.totalQuestions;

  const setFilter = (patch: Partial<Filters>) => setParams(writeFilters({ ...filters, page: 1, ...patch }), { replace: true });

  // Xử lý hết cặp của trang cuối thì trang đó không còn: lùi về trang cuối hiện có
  const lastPage = Math.max(1, list.data?.totalPages ?? 1);
  const beyondLastPage = !!list.data && list.data.items.length === 0 && filters.page > lastPage;
  useEffect(() => {
    if (beyondLastPage && !pairId) {
      setParams(writeFilters({ ...filters, page: lastPage }), { replace: true });
    }
  });

  // Cặp đang mở lúc này; null khi đã rời trang. Tải xong danh sách mới mà người dùng đã đi chỗ khác thì không kéo họ lại.
  const openPair = useRef<string | null>(null);
  useEffect(() => {
    openPair.current = pairId;
    return () => {
      openPair.current = null;
    };
  }, [pairId]);

  const [moving, setMoving] = useState(false);
  /**
   * Mở cặp kế tiếp theo thứ tự danh sách; hết cặp thì về danh sách. `resolved`: cặp đang mở vừa rời danh sách nên phải tải lại.
   * Không bao giờ mở lại chính cặp đang mở: khung của nó đã khóa thao tác để chờ được thay (BUG-06).
   */
  const openNext = async (resolved: boolean) => {
    const before = list.data?.items.map((p) => p.id) ?? [];
    const rest = before.slice(before.indexOf(pairId ?? "") + 1);
    const unseen = (id: string) => id !== pairId && !before.includes(id);
    let page = filters.page;
    let target: string | undefined;
    setMoving(true);
    try {
      let current = before;
      let totalPages = lastPage;
      if (resolved) {
        void queryClient.invalidateQueries({ queryKey: ["similar-pairs"], refetchType: "none" });
        void progress.refetch();
        const fresh = await list.refetch({ throwOnError: true });
        current = fresh.data?.items.map((p) => p.id) ?? [];
        totalPages = fresh.data?.totalPages ?? 1;
      }
      // Cặp từ trang sau dồn lên chỗ vừa trống
      target = rest.find((id) => current.includes(id)) ?? current.find(unseen);
      // Cặp mới chen lên trên đẩy các cặp của trang này sang trang sau: bỏ qua chúng, có khi hết cả trang
      while (!target && page < totalPages) {
        page += 1;
        const next = await queryClient.fetchQuery(pairsQuery({ ...filters, page }));
        target = next.items.map((p) => p.id).find(unseen);
        totalPages = next.totalPages;
      }
    } catch {
      // Không tải được danh sách: về danh sách, ở đó có khung báo lỗi và nút tải lại
      page = filters.page;
      target = undefined;
    } finally {
      setMoving(false);
    }
    if (openPair.current === pairId) {
      setParams(writeFilters({ ...filters, page }, target), { replace: true });
    }
  };

  const progressNote = preparing && (
    <Alert variant="info" className="small py-2">
      {t("similarPairs.progress", { x: progress.data.processedQuestions, y: progress.data.totalQuestions })}
    </Alert>
  );

  if (pairId) {
    return (
      <SimilarPairPanel
        key={pairId}
        pairId={pairId}
        status={filters.status}
        moving={moving}
        onBack={() => setParams(writeFilters(filters))}
        onNext={(resolved) => void openNext(resolved)}
      />
    );
  }

  const open = (pair: SimilarPair) => setParams(writeFilters(filters, pair.id));
  const columns: Column<SimilarPair>[] = [
    { key: "kind", header: t("similarPairs.columnKind"), render: (pair) => <PairKind pair={pair} /> },
    { key: "left", header: t("similarPairs.columnLeft"), className: "cell-content", render: (pair) => <PairQuestion question={pair.left} /> },
    { key: "right", header: t("similarPairs.columnRight"), className: "cell-content", render: (pair) => <PairQuestion question={pair.right} /> },
    {
      key: "actions",
      header: <span className="visually-hidden">{t("common.actions")}</span>,
      className: "text-end text-nowrap",
      render: (pair) => (
        <Button size="sm" variant="outline-primary" aria-label={t("similarPairs.viewPair", { left: pair.left.code, right: pair.right.code })} onClick={() => open(pair)}>
          {t("similarPairs.view")}
        </Button>
      ),
    },
  ];
  const openPairs = progress.data?.openPairs ?? 0;
  const nothingLeft = filters.status === "OPEN" && openPairs === 0;

  return (
    <>
      <PageHeader title={t("nav.similarPairs")}>
        <p className="text-secondary small mb-0">{t("similarPairs.hint")}</p>
      </PageHeader>
      {progressNote}
      <PairFilters filters={filters} onChange={setFilter} onClear={() => setParams(new URLSearchParams(), { replace: true })} />
      {list.data?.items.length === 0 && !list.error ? (
        <>
          <Empty icon="bi-check2-circle" text={t(nothingLeft ? "similarPairs.empty" : "similarPairs.emptyFiltered")} />
          {filters.status === "OPEN" && openPairs > 0 && (
            <p className="text-center small text-secondary">{t("similarPairs.openOutside", { value: openPairs })}</p>
          )}
        </>
      ) : (
        <DataTable
          data={list.data}
          columns={columns}
          rowKey={(pair) => pair.id}
          isLoading={list.isLoading}
          error={list.error}
          onRetry={() => void list.refetch()}
          onPage={(page) => setFilter({ page })}
        />
      )}
    </>
  );
}

function PairKind({ pair }: { pair: SimilarPair }) {
  const { t } = useTranslation();
  return (
    <>
      <Badge {...KIND_VARIANT[pair.kind]} className="text-wrap">{t(`enums.questionPairKind.${pair.kind}`)}</Badge>
      {/* Các loại khác nhận bằng so khớp chính xác nên phần trăm không có ý nghĩa */}
      {pair.kind === "SIMILAR" && <div className="small">{t("similarPairs.similarity", { value: pair.similarity })}</div>}
      {(pair.imageCheck === "DIFFERENT" || pair.imageCheck === "UNKNOWN") && (
        <div className="small text-secondary">{t(`similarPairs.image.${pair.imageCheck}`)}</div>
      )}
    </>
  );
}

function PairQuestion({ question }: { question: SimilarPairQuestion }) {
  const { t } = useTranslation();
  return (
    <div className="min-w-0">
      <div className="cell-clamp-2">
        <MarkdownView content={markdownExcerpt(question.contentPreview)} inline />
      </div>
      <div className="small text-secondary">
        <code>{question.code}</code> · {t(`enums.questionType.${question.questionType}`)} · {question.categoryName ?? t("similarPairs.noCategory")}
        {!question.isActive && <Badge bg="secondary" className="ms-1">{t("common.inactive")}</Badge>}
      </div>
    </div>
  );
}

function PairFilters({ filters, onChange, onClear }: { filters: Filters; onChange: (patch: Partial<Filters>) => void; onClear: () => void }) {
  const { t } = useTranslation();
  const categories = useActiveCategories();
  const filtered = [...writeFilters({ ...filters, page: 1 }).keys()].length > 0;
  return (
    <Row className="g-2 mb-3">
      <Col xs={12} md={6} xl={4}>
        {/* key: bỏ bộ lọc thì ô tìm cũng về trống */}
        <SearchBox key={filters.keyword} value={filters.keyword} onSearch={(keyword) => onChange({ keyword })} placeholder={t("similarPairs.keyword")} />
      </Col>
      <Col xs={12} sm={6} md={3} xl={2}>
        <Form.Select size="sm" aria-label={t("similarPairs.status")} value={filters.status} onChange={(e) => onChange({ status: e.target.value as SimilarPairStatus })}>
          {STATUSES.map((s) => (
            <option key={s} value={s}>{t(`enums.similarPairStatus.${s}`)}</option>
          ))}
        </Form.Select>
      </Col>
      <Col xs={12} sm={6} md={3} xl={3}>
        <Form.Select size="sm" aria-label={t("similarPairs.kind")} value={filters.kind} onChange={(e) => onChange({ kind: e.target.value as QuestionPairKind | "" })}>
          <option value="">{t("similarPairs.anyKind")}</option>
          {PAIR_KINDS.map((k) => (
            <option key={k} value={k}>{t(`enums.questionPairKind.${k}`)}</option>
          ))}
        </Form.Select>
      </Col>
      <Col xs={12} sm={6} md={3} xl={3}>
        <Form.Select
          size="sm"
          aria-label={t("similarPairs.minSimilarity")}
          value={filters.minSimilarity}
          disabled={!usesSimilarity(filters)}
          onChange={(e) => onChange({ minSimilarity: Number(e.target.value) })}
        >
          {SIMILARITIES.map((value) => (
            <option key={value} value={value}>{t("similarPairs.minSimilarityOption", { value })}</option>
          ))}
        </Form.Select>
      </Col>
      <Col xs={12} sm={6} md={3} xl={2}>
        <Form.Select size="sm" aria-label={t("similarPairs.questionType")} value={filters.questionType} onChange={(e) => onChange({ questionType: e.target.value as QuestionType | "" })}>
          <option value="">{t("similarPairs.anyType")}</option>
          {QUESTION_TYPES.map((type) => (
            <option key={type} value={type}>{t(`enums.questionType.${type}`)}</option>
          ))}
        </Form.Select>
      </Col>
      <Col xs={12} md={6} xl={4}>
        <SearchableSelect
          size="sm"
          value={filters.categoryId}
          onChange={(categoryId) => onChange({ categoryId })}
          options={(categories.data?.items ?? []).map((c) => ({ value: c.id, label: c.name, code: c.code }))}
          emptyLabel={t("similarPairs.anyCategory")}
          emptyValue=""
          placeholder={t("similarPairs.anyCategory")}
          searchPlaceholder={t("similarPairs.searchCategory")}
        />
      </Col>
      <Col xs={12} md={6} xl={4}>
        <QuestionSetSelect id="pair-question-set" value={filters.questionSetId} onChange={(questionSetId) => onChange({ questionSetId })} />
      </Col>
      {filtered && (
        <Col xs="auto">
          <Button size="sm" variant="link" onClick={onClear}>{t("similarPairs.clearFilters")}</Button>
        </Col>
      )}
    </Row>
  );
}
