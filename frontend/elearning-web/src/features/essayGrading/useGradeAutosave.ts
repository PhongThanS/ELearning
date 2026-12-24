import { useEffect, useMemo, useSyncExternalStore } from "react";
import { useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useTranslation } from "react-i18next";
import { AUTOSAVE_DELAY_MS } from "../../components/common/autosave";
import { useToast } from "../../components/common/toast";
import { adminApi } from "../../services/api";
import type { ManualGradingItem, Paged } from "../../types/api";
import { GradeDraftStore, isNewer, isOutdated, textOf, type GradeActions, type SavedGrade } from "./gradeDrafts";
import { PENDING_COUNT_KEY } from "./pendingCount";

/** Nhận xét gõ lâu và hay dừng để nghĩ: chờ lâu hơn điểm, để mỗi câu chỉ sinh một, hai lần ghi và dòng audit. */
export const COMMENT_DELAY_MS = 3000;

/** Một kho cho cả ứng dụng (một QueryClient), sống lâu hơn các trang chấm. */
const stores = new WeakMap<QueryClient, GradeDraftStore>();
function storeOf(queryClient: QueryClient) {
  let store = stores.get(queryClient);
  if (!store) {
    store = new GradeDraftStore();
    stores.set(queryClient, store);
  }
  return store;
}

/**
 * Ghi điểm mới vào danh sách đang có, không tải lại: thẻ đứng yên khi đang lọc "Chờ chấm", ảnh không nháy, server không phải trả lại cả trang.
 * Danh sách được đánh dấu cũ để lần mở sau tải mới.
 */
function patchLists(queryClient: QueryClient, examId: string, id: string, grade: SavedGrade) {
  queryClient.setQueriesData<Paged<ManualGradingItem>>({ queryKey: ["manual-grading", examId] }, (page) =>
    page?.items.some((i) => i.attemptQuestionId === id)
      ? { ...page, items: page.items.map((i) => (i.attemptQuestionId === id ? { ...i, ...grade } : i)) }
      : page,
  );
  for (const queryKey of [["manual-grading", examId], ["essay-grading"], ["results", examId], ["attempts", examId]]) {
    void queryClient.invalidateQueries({ queryKey, refetchType: "none" });
  }
}

/** Tự lưu điểm và nhận xét của một câu (D-96). */
export function useGradeAutosave(examId: string, item: ManualGradingItem) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const store = storeOf(queryClient);
  const id = item.attemptQuestionId;
  const draft = useSyncExternalStore(store.subscribe, () => store.get(id));

  useEffect(() => {
    store.mount(id);
    return () => store.unmount(id);
  }, [store, id]);

  const actions = useMemo<GradeActions>(() => {
    const label = (i: ManualGradingItem) => ({ order: i.questionOrder, name: i.fullName || i.userName });
    return {
      send: (i, score, comment, expectedGradedAt) => adminApi.manualGrade(i.attemptId, i.attemptQuestionId, score, comment, expectedGradedAt),
      loadCurrent: async (i) => {
        const page = await adminApi.manualGrading(examId, { status: "ALL", userId: i.userId, examQuestionId: i.examQuestionId, page: 1, pageSize: 100 });
        return page.items.find((x) => x.attemptQuestionId === i.attemptQuestionId) ?? null;
      },
      onSaved: (i, saved, result, firstGrade) => {
        patchLists(queryClient, examId, i.attemptQuestionId, saved);
        if (!firstGrade) return;
        queryClient.setQueryData<Paged<ManualGradingItem>>(["manual-grading", examId, "count"], (page) =>
          page && { ...page, totalCount: Math.max(0, page.totalCount - 1) },
        );
        // Số đỏ đếm theo bài: chỉ có thể đổi khi lượt thi vừa hết câu chờ
        if (result.pendingManualCount === 0) void queryClient.invalidateQueries({ queryKey: PENDING_COUNT_KEY });
      },
      onCurrent: (i, { manualScore, manualComment, manualGradedAt }) =>
        patchLists(queryClient, examId, i.attemptQuestionId, { manualScore, manualComment, manualGradedAt }),
      onFailed: (i, reason) => toast.error(t("manualGrading.saveFailedToast", { ...label(i), reason })),
      onConflict: (i) => toast.error(t("manualGrading.conflictToast", label(i))),
      onLeftUnsaved: (i) => toast.info(t("manualGrading.keptUnsaved", label(i))),
    };
  }, [examId, queryClient, t, toast]);

  const active = draft && !isOutdated(draft, item) ? draft : undefined;
  const grade: SavedGrade = active && !isNewer(item, active.saved) ? active.saved : item;
  return {
    draft: active,
    text: active?.text ?? textOf(item),
    /** Điểm mới nhất đã biết trên server. */
    grade,
    setScore: (score: string) => store.edit(item, actions, { score }, AUTOSAVE_DELAY_MS),
    setComment: (comment: string) => store.edit(item, actions, { comment }, COMMENT_DELAY_MS),
    flush: () => store.flush(id),
    retry: () => store.flush(id, true),
    discard: () => store.discard(id),
    overwrite: () => store.overwrite(id),
    loadCurrent: () => void store.loadCurrent(id),
  };
}
