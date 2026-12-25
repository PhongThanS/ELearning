import { useCallback, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { useQueryClient } from "@tanstack/react-query";
import { studentApi } from "../../services/api";
import type { AnswerImage, Attempt } from "../../types/api";
import { AnswerImageError, isImageFile, MAX_IMAGE_BYTES, MAX_IMAGES_PER_ANSWER, prepareAnswerImage } from "../../utils/answerImage";
import { describeError } from "../../utils/errors";

/** Ảnh chưa nằm trên server: đang chờ / đang tải, hoặc tải lỗi chờ thử lại. */
export interface PendingImage {
  key: string;
  questionId: string;
  /** Chưa đọc xong hoặc không đọc được ảnh thì null. */
  previewUrl: string | null;
  status: "uploading" | "failed";
  error: string | null;
}

/**
 * Ảnh bài làm của cả lượt thi (D-80). Đặt ở Player chứ không ở từng câu: đang tải mà chuyển câu thì vẫn tải tiếp, và lúc nộp
 * bài biết được còn ảnh nào chưa lên. Mọi thao tác xếp hàng chạy lần lượt để giữ đúng thứ tự trang.
 */
export function useAnswerImages(attemptId: string) {
  const { t } = useTranslation();
  const queryClient = useQueryClient();
  const [pending, setPending] = useState<PendingImage[]>([]);
  const [notice, setNotice] = useState<{ questionId: string; text: string } | null>(null);
  // File gốc của ảnh chưa lên server; ref để các tác vụ trong hàng đợi đọc được giá trị mới nhất
  const files = useRef(new Map<string, File>());
  const queue = useRef<Promise<void>>(Promise.resolve());
  const nextKey = useRef(0);
  const refreshing = useRef(false);

  const setImages = useCallback(
    (questionId: string, images: AnswerImage[]) =>
      queryClient.setQueryData<Attempt>(
        ["attempt", attemptId],
        (old) => old && { ...old, questions: old.questions.map((q) => (q.id === questionId ? { ...q, images } : q)) },
      ),
    [attemptId, queryClient],
  );

  const forget = useCallback((key: string) => {
    files.current.delete(key);
    setPending((list) => list.filter((p) => p.key !== key));
  }, []);

  const enqueue = useCallback((task: () => Promise<void>) => {
    queue.current = queue.current.then(task);
    return queue.current;
  }, []);

  const upload = useCallback(
    (key: string, questionId: string) =>
      enqueue(async () => {
        const original = files.current.get(key);
        if (!original) return;
        try {
          const prepared = await prepareAnswerImage(original);
          // Học sinh bỏ ảnh trong lúc chờ
          if (!files.current.has(key)) return;
          setPending((list) => list.map((p) => (p.key === key ? { ...p, previewUrl: prepared.thumbnail } : p)));
          setImages(questionId, await studentApi.uploadAnswerImage(attemptId, questionId, prepared.file));
          forget(key);
        } catch (error) {
          const text = error instanceof AnswerImageError ? t(`answerImages.${error.problem}`) : describeError(error);
          setPending((list) => list.map((p) => (p.key === key ? { ...p, status: "failed", error: text } : p)));
        }
      }),
    [attemptId, enqueue, forget, setImages, t],
  );

  const add = useCallback(
    (questionId: string, selected: File[], existing: number) => {
      const free = MAX_IMAGES_PER_ANSWER - existing;
      const usable = selected.filter((f) => isImageFile(f) && f.size <= MAX_IMAGE_BYTES);
      const accepted = usable.slice(0, Math.max(0, free));
      const skipped = selected.length - accepted.length;
      setNotice(skipped > 0 ? { questionId, text: t("answerImages.skipped", { count: skipped }) } : null);
      for (const file of accepted) {
        const key = String(nextKey.current++);
        files.current.set(key, file);
        setPending((list) => [...list, { key, questionId, previewUrl: null, status: "uploading", error: null }]);
        void upload(key, questionId);
      }
    },
    [t, upload],
  );

  const retry = useCallback(
    (image: PendingImage) => {
      setPending((list) => list.map((p) => (p.key === image.key ? { ...p, status: "uploading", error: null } : p)));
      void upload(image.key, image.questionId);
    },
    [upload],
  );

  const change = useCallback(
    (questionId: string, call: () => Promise<AnswerImage[]>) =>
      enqueue(async () => {
        try {
          setImages(questionId, await call());
          setNotice(null);
        } catch (error) {
          setNotice({ questionId, text: describeError(error) });
        }
      }),
    [enqueue, setImages],
  );

  const remove = useCallback(
    (questionId: string, imageId: string) => void change(questionId, () => studentApi.deleteAnswerImage(attemptId, questionId, imageId)),
    [attemptId, change],
  );

  const move = useCallback(
    (questionId: string, images: AnswerImage[], index: number, delta: -1 | 1) => {
      const ids = images.map((i) => i.id);
      [ids[index], ids[index + delta]] = [ids[index + delta]!, ids[index]!];
      void change(questionId, () => studentApi.reorderAnswerImages(attemptId, questionId, ids));
    },
    [attemptId, change],
  );

  /** URL ảnh hết hạn (làm bài lâu hơn 1 giờ): lấy URL mới một lần, không đụng tới câu trả lời đang làm. */
  const refreshUrls = useCallback(async () => {
    if (refreshing.current) return;
    refreshing.current = true;
    try {
      const fresh = await studentApi.attempt(attemptId);
      fresh.questions.filter((q) => q.images?.length).forEach((q) => setImages(q.id, q.images!));
    } catch {
      // Vẫn làm bài bình thường, chỉ không xem được ảnh nhỏ
    } finally {
      window.setTimeout(() => (refreshing.current = false), 60_000);
    }
  }, [attemptId, setImages]);

  const discardAll = useCallback(() => [...files.current.keys()].forEach(forget), [forget]);

  /** Đợi hàng đợi chạy xong, tối đa `ms`. */
  const settle = useCallback(async (ms: number) => {
    await Promise.race([queue.current, new Promise((resolve) => window.setTimeout(resolve, ms))]);
  }, []);

  /** Số ảnh chưa lên server ngay lúc này, không chờ React vẽ lại. */
  const missingCount = useCallback(() => files.current.size, []);

  return { pending, notice, add, retry, discard: forget, discardAll, remove, move, refreshUrls, settle, missingCount };
}

export type AnswerImages = ReturnType<typeof useAnswerImages>;
