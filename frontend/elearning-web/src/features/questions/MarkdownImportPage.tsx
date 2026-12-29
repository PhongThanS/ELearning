import { useEffect, useMemo, useRef, useState } from "react";
import { useTranslation } from "react-i18next";
import { Alert, Badge, Button, Card, Col, Form, Row, Spinner, Table } from "react-bootstrap";
import { useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate } from "react-router";
import { examsApi, mediaApi, questionsApi } from "../../services/api";
import { PageHeader } from "../../components/common/DataTable";
import { MarkdownView } from "../../components/common/MarkdownView";
import { TheoryBasisBox } from "../../components/common/TheoryBasisBox";
import { useToast } from "../../components/common/toast";
import { describeError } from "../../utils/errors";
import { ApiError } from "../../services/apiClient";
import { importExamCode } from "./importExamCode";
import { formatAnswerNumber, formatNumber } from "../../utils/format";
import type { DocxSkippedImage, MarkdownImportQuestion, MarkdownImportResult, MediaUrlMap } from "../../types/api";
import { newPendingId, pendingImageHashes, readAsDataUrl, referencedPending, replacePendingIds, validateImage, type PendingImage } from "./pendingImages";
import { DuplicateMatches } from "./DuplicateMatches";
import { isStrongMatch, type FileRef } from "./duplicateCheck";
import { normalizeMarkdown, questionText, replaceQuestion, setQuestionDifficulty, type Difficulty } from "./markdownBlocks";
import { checkFormulas, wordQuestionBlocks } from "./formulaCheck";
import { MarkdownImportDialog, type ImportChoice, type ImportMode } from "./MarkdownImportDialog";
import { SearchableSelect, type SearchableOption } from "../../components/common/SearchableSelect";
import { useActiveCategories } from "../../hooks/useCategories";
import { PdfCropDialog, type CropTarget } from "./PdfCropDialog";
import { imageTargets, MAX_PDF_BYTES } from "./pdfCrop";
import { NEW_EXAM_DEFAULTS } from "../exams/examDefaults";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import "./markdownImport.css";

const DIFFICULTY_LABEL: Record<Difficulty, string> = Object.fromEntries(
  Array.from({ length: 10 }, (_, i) => [`LEVEL${i + 1}`, `Mức ${i + 1}`]),
) as Record<Difficulty, string>;

const TYPE_LABEL: Record<string, string> = {
  SINGLE_CHOICE: "Chọn một",
  MULTIPLE_CHOICE: "Chọn nhiều",
  TRUE_FALSE: "Đúng / Sai",
  FILL_IN: "Trả lời ngắn",
  ESSAY: "Tự luận",
};

const IMAGE_REF = /(!\[[^\]]*\]\()([^)\s]+)((?:\s+"[^"]*")?\))/g;

/** Tên file trong tham chiếu ảnh (bỏ thư mục, chữ thường) để khớp với ảnh người dùng chọn. */
function baseName(path: string): string {
  return (path.split(/[\\/]/).pop() ?? path).toLowerCase();
}

/** Tên bỏ đuôi: file .md ghi hinh-p1-c3.png nhưng hình trong Word có thể là .jpg / .gif. */
export function imageStem(name: string): string {
  return baseName(name).replace(/\.[a-z0-9]+$/, "");
}

type ImportImage = PendingImage & { name: string; fromDocx?: boolean };

const isPdf = (file: File) => file.name.toLowerCase().endsWith(".pdf");

/** "PHẦN I. Câu trắc nghiệm…" → "PHẦN I" cho gọn danh sách hình cần cắt. */
const shortPart = (part: string | null) => part?.split(/[.:]/)[0]?.trim();

/** Nhóm của một câu: hinh-p1-c3-2 → hinh-p1-c3. */
const imageGroup = (stem: string) => stem.replace(/-\d+$/, "");

const IMAGE_NAME = /^hinh-p(\d+)-c(\d+)(-\d+)?$/;

/** Dòng ảnh nằm ở câu thứ mấy: trong phần (`local`, đếm lại từ 1 mỗi @part) và trong cả file (`global`). */
type ImagePosition = { local: number; global: number };

function imagePositions(markdown: string): Map<string, ImagePosition> {
  const positions = new Map<string, ImagePosition>();
  let local = 0;
  let global = 0;
  for (const line of markdown.split(/\r?\n/)) {
    const directive = /^\s*@(part|question)\s*:/i.exec(line)?.[1]?.toLowerCase();
    if (directive === "part") {
      local = 0;
    } else if (directive === "question") {
      local++;
      global++;
    } else if (local > 0) {
      for (const m of line.matchAll(IMAGE_REF)) {
        const target = (m[2] ?? "").toLowerCase();
        if (!positions.has(target)) {
          positions.set(target, { local, global });
        }
      }
    }
  }
  return positions;
}

/**
 * Số câu có thể dùng trong tên hình của dòng ảnh: Word thường đánh số liên tục qua các phần (phần II bắt đầu "Câu 13")
 * nhưng AI hay đánh lại từ 1 mỗi phần, hoặc ngược lại. Trả về số câu kiểu còn lại, theo vị trí thật của dòng ảnh.
 */
function positionalStems(target: string, position: ImagePosition | undefined): string[] {
  const name = IMAGE_NAME.exec(imageStem(target));
  if (!name || !position) {
    return [];
  }
  const [, part, numbered, suffix = ""] = name;
  const n = Number(numbered);
  const numbers =
    n === position.local ? [position.global] : n === position.global ? [position.local] : [position.global, position.local];
  return [...new Set(numbers)].filter((x) => x !== n).map((x) => `hinh-p${part}-c${x}${suffix}`);
}

/**
 * Ghép từng dòng ảnh trong file .md với một ảnh đã chọn, theo thứ tự:
 * 1. đúng tên → tên bỏ đuôi;
 * 2. AI đánh số câu kiểu khác Word (đánh lại từ 1 mỗi phần: "hinh-p2-c2" trong khi Word in "Câu 14" → "hinh-p2-c14"),
 *    tính lại theo vị trí của dòng ảnh trong file;
 * 3. AI đặt sai số thứ tự hình trong câu ("hinh-p1-c2-2" trong khi Word chỉ có "hinh-p1-c2") → ảnh cùng câu chưa dòng
 *    nào dùng. Không bao giờ lấy ảnh của câu khác.
 * Trả về: đích trong .md (chữ thường) → ảnh.
 */
export function matchImages<T extends Pick<ImportImage, "id" | "name">>(markdown: string, images: readonly T[]): Map<string, T> {
  const targets = [...new Set([...markdown.matchAll(IMAGE_REF)].map((m) => (m[2] ?? "").toLowerCase()))].filter(
    (t) => !t.startsWith("media:"),
  );
  const positions = imagePositions(markdown);
  const byName = new Map(images.map((i) => [i.name.toLowerCase(), i]));
  const byStem = new Map(images.map((i) => [imageStem(i.name), i]));
  const result = new Map<string, T>();
  for (const target of targets) {
    const image = byName.get(baseName(target)) ?? byStem.get(imageStem(target));
    if (image) {
      result.set(target, image);
    }
  }
  const used = new Set([...result.values()].map((i) => i.id));
  const take = (target: string, image: T | undefined) => {
    if (image && !used.has(image.id)) {
      result.set(target, image);
      used.add(image.id);
      return true;
    }
    return false;
  };
  for (const target of targets.filter((t) => !result.has(t))) {
    positionalStems(target, positions.get(target)).some((stem) => take(target, byStem.get(stem)));
  }
  for (const target of targets.filter((t) => !result.has(t))) {
    const groups = new Set([imageStem(target), ...positionalStems(target, positions.get(target))].map(imageGroup));
    take(
      target,
      images.find((i) => !used.has(i.id) && groups.has(imageGroup(imageStem(i.name)))),
    );
  }
  return result;
}

function fileFromBase64(name: string, type: string, base64: string): File {
  const binary = atob(base64);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) {
    bytes[i] = binary.charCodeAt(i);
  }
  return new File([bytes], name, { type });
}

function isDocx(file: File): boolean {
  return file.name.toLowerCase().endsWith(".docx");
}

/**
 * Thay ![..](hinh-1.png) bằng ![..](media:pending-x) cho các ảnh đã chọn (ghép theo {@link matchImages}); tên chưa có
 * ảnh giữ nguyên để server báo thiếu ảnh.
 */
export function attachImages(markdown: string, images: readonly Pick<ImportImage, "id" | "name">[]): string {
  const matched = matchImages(markdown, images);
  return markdown.replace(IMAGE_REF, (whole, open: string, target: string, close: string) => {
    const image = matched.get(target.toLowerCase());
    return image ? `${open}media:${image.id}${close}` : whole;
  });
}

/**
 * Đổi đích của mọi dòng ảnh trỏ tới `from` (không phân biệt hoa thường) thành `to`: người dùng tự chọn ảnh cho dòng ảnh
 * bị thiếu (AI gán hình cho nhầm câu). Sửa thẳng file .md nên tải "file đã sửa" về cũng giữ được.
 */
export function renameImageRef(markdown: string, from: string, to: string): string {
  const key = from.toLowerCase();
  return markdown.replace(IMAGE_REF, (whole, open: string, target: string, close: string) =>
    target.toLowerCase() === key ? `${open}${to}${close}` : whole,
  );
}

/** Số dòng (đếm từ 1) của dòng ảnh đầu tiên trỏ tới `target`. */
export function imageRefLine(markdown: string, target: string): number | null {
  const key = target.toLowerCase();
  const index = markdown
    .split(/\r?\n/)
    .findIndex((line) => [...line.matchAll(IMAGE_REF)].some((m) => (m[2] ?? "").toLowerCase() === key));
  return index < 0 ? null : index + 1;
}

/**
 * Nhập đề từ file Markdown "elearning-exam/1" (docs/02-nghiep-vu.md mục 1.5, D-29). Chọn file → server đọc và kiểm tra
 * (dryRun) → xem trước đúng như học viên thấy → nhập. Ảnh chỉ tải lên khi bấm nhập; có thể tạo sẵn đề thi nháp.
 */
export function MarkdownImportPage() {
  const { t } = useTranslation();
  const toast = useToast();
  // Đề PDF dùng để cắt hình (D-50): chỉ đọc trên máy, không tải lên server
  const [pdf, setPdf] = useState<File | null>(null);
  const [cropping, setCropping] = useState(false);
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const [fileName, setFileName] = useState<string | null>(null);
  const [markdown, setMarkdown] = useState<string>("");
  const [images, setImages] = useState<ImportImage[]>([]);
  const [docx, setDocx] = useState<{
    file: File;
    fileName: string;
    skipped: DocxSkippedImage[];
    mathTypeFormulas: number;
    /** Văn bản file Word (công thức đã thành LaTeX) để đối chiếu công thức của file .md; null nếu không đọc được. */
    text: string | null;
  } | null>(null);
  const [converting, setConverting] = useState(false);

  /** Đề Word → file .md cho AI đọc (công thức MathType đã thành LaTeX, hình đặt tên sẵn), tải về máy. */
  const downloadForAi = async (word: File | undefined) => {
    if (!word) {
      return;
    }
    setConverting(true);
    try {
      const converted = await questionsApi.docxForAi(word);
      const url = URL.createObjectURL(new Blob([converted.text], { type: "text/markdown;charset=utf-8" }));
      const link = document.createElement("a");
      link.href = url;
      link.download = word.name.replace(/\.docx$/i, "") + "-cho-AI.md";
      link.click();
      URL.revokeObjectURL(url);
      const summary = `${converted.formulas} công thức, ${converted.pictures} hình`;
      if (converted.unreadFormulas > 0) {
        toast.error(`Đã tạo file cho AI (${summary}); ${converted.unreadFormulas} công thức không đọc được, ghi [?] — điền tay sau khi nhập.`);
      } else {
        toast.success(`Đã tạo file cho AI (${summary}). Gửi file này kèm prompt cho AI.`);
      }
    } catch (e) {
      toast.error(`${word.name}: ${describeError(e)}`);
    } finally {
      setConverting(false);
    }
  };
  const [result, setResult] = useState<MarkdownImportResult | null>(null);
  const [busy, setBusy] = useState<"check" | "import" | "docx" | null>(null);
  const [error, setError] = useState<unknown>(null);
  // Bấm "Import" sau khi xem trước: xác nhận chuyên đề và cách nhập (chỉ câu hỏi / tạo cả đề thi)
  const [importing, setImporting] = useState(false);
  // Kiểu import (D-56): chuyên đề (cả file một chuyên đề, bắt buộc) hoặc đề thi (mỗi câu chọn chuyên đề riêng)
  const [mode, setMode] = useState<ImportMode | null>(null);
  const [topicId, setTopicId] = useState("");
  /** Import đề thi: chuyên đề của từng câu theo số thứ tự câu trong file (index); không có = Chưa phân loại. */
  const [questionCategories, setQuestionCategories] = useState<Record<number, string>>({});
  const categories = useActiveCategories();
  // Câu hỏi chỉ nằm ở chuyên đề không có chuyên đề con (D-32)
  const categoryOptions = useMemo<SearchableOption[]>(
    () => (categories.data?.items ?? []).filter((c) => !c.childCount).map((c) => ({ value: c.id, label: c.name, code: c.code })),
    [categories.data],
  );
  const topic = categoryOptions.find((c) => c.value === topicId) ?? null;

  // @topic: trong file → tự chọn sẵn chuyên đề cho từng câu (một lần cho mỗi file; sau đó người dùng đổi tự do)
  const topicsApplied = useRef(false);
  const topicCodeToId = useMemo(() => new Map(categoryOptions.map((o) => [(o.code ?? "").toLowerCase(), o.value])), [categoryOptions]);
  useEffect(() => {
    if (!result || topicsApplied.current || categoryOptions.length === 0) {
      return;
    }
    topicsApplied.current = true;
    const preset: Record<number, string> = {};
    for (const q of result.questions) {
      const id = q.topicCode ? topicCodeToId.get(q.topicCode.toLowerCase()) : undefined;
      if (id) {
        preset[q.index] = id;
      }
    }
    setQuestionCategories(preset);
  }, [result, categoryOptions, topicCodeToId]);
  const unknownTopics = (result?.questions ?? []).filter((q) => q.topicCode && !topicCodeToId.has(q.topicCode.toLowerCase()));

  const media = useMemo<MediaUrlMap>(() => Object.fromEntries(images.map((i) => [i.id, i.previewUrl])), [images]);

  const check = async (text: string, imgs: typeof images) => {
    if (!text) {
      return;
    }
    setBusy("check");
    setError(null);
    try {
      const attached = attachImages(text, imgs);
      setResult(
        await questionsApi.importMarkdown({
          markdown: attached,
          categoryId: null,
          dryRun: true,
          // Ảnh chưa tải lên: gửi mã băm để server so hình với kho (D-104)
          pendingImageHashes: await pendingImageHashes([attached], imgs),
        }),
      );
    } catch (e) {
      setResult(null);
      setError(e);
    } finally {
      setBusy(null);
    }
  };

  const onFile = async (file: File | undefined) => {
    if (!file) {
      return;
    }
    const text = normalizeMarkdown(await file.text());
    setFileName(file.name);
    setMarkdown(text);
    setEdited(false);
    setOnlyWarned(false);
    // File mới: bỏ chuyên đề đã chọn cho từng câu của file trước
    setQuestionCategories({});
    topicsApplied.current = false;
    await check(text, images);
  };

  // Sửa lúc xem trước: đổi thẳng nội dung file .md rồi cho server kiểm tra lại cả file
  const [edited, setEdited] = useState(false);
  // Cảnh báo trùng (D-104). Câu còn lỗi luôn hiện: server chưa so các câu này, và phải sửa mới nhập được
  const [onlyWarned, setOnlyWarned] = useState(false);
  const warnedCount = (result?.questions ?? []).filter((q) => q.duplicates?.length).length;
  const hiddenByFilter = (q: MarkdownImportQuestion) => onlyWarned && warnedCount > 0 && !q.duplicates?.length && q.issues.length === 0;
  /** Số câu ghi trên thẻ có thể đếm lại ở mỗi phần, nên câu thuộc một phần hoặc có số khác thứ tự trong file thì kèm nhãn. */
  const fileRef: FileRef = (value) => {
    const other = result?.questions.find((q) => q.index === value);
    return other && (other.part || other.label !== String(value))
      ? t("duplicates.ref.questionLabelled", { value, label: [other.label, shortPart(other.part)].filter(Boolean).join(", ") })
      : t("duplicates.ref.question", { value });
  };
  const applyEdit = async (next: string) => {
    if (next === markdown) {
      return;
    }
    setMarkdown(next);
    setEdited(true);
    await check(next, images);
  };

  /** Đặt độ khó cho mọi câu; sửa từ câu cuối lên để số dòng của các câu phía trên không đổi. */
  const setAllDifficulty = (difficulty: Difficulty) => {
    const lines = [...(result?.questions ?? [])].map((q) => q.line).sort((a, b) => b - a);
    void applyEdit(lines.reduce((text, line) => setQuestionDifficulty(text, line, difficulty), markdown));
  };

  const downloadEdited = () => {
    const url = URL.createObjectURL(new Blob([markdown], { type: "text/markdown;charset=utf-8" }));
    const link = document.createElement("a");
    link.href = url;
    link.download = (fileName ?? "de-thi.md").replace(/(\.[^.]+)?$/, "-da-sua.md");
    link.click();
    URL.revokeObjectURL(url);
  };

  const onImages = async (files: FileList | null) => {
    if (!files) {
      return;
    }
    const added: typeof images = [];
    const all = Array.from(files);
    const word = all.find(isDocx);
    const chosenPdf = all.find(isPdf);
    if (chosenPdf) {
      if (chosenPdf.size > MAX_PDF_BYTES) {
        toast.error(t("pdfCrop.pdfTooLarge", { name: chosenPdf.name }));
      } else {
        setPdf(chosenPdf);
        setCropping(true);
      }
    }
    if (word) {
      setBusy("docx");
      try {
        // Lấy hình và đọc công thức (để đối chiếu với file .md) trong một lần tải file lên; đọc công thức lỗi thì
        // aiText null, vẫn dùng được hình
        const extracted = await questionsApi.docxImages(word, true);
        const wordText = extracted.aiText ?? null;
        const chosenByHand = new Set(images.filter((i) => !i.fromDocx).map((i) => i.name));
        for (const img of extracted.images) {
          const name = img.name.toLowerCase();
          if (!chosenByHand.has(name)) {
            const file = fileFromBase64(name, img.contentType, img.dataBase64);
            added.push({ id: newPendingId(), file, previewUrl: `data:${img.contentType};base64,${img.dataBase64}`, name, fromDocx: true });
          }
        }
        setDocx({ file: word, fileName: word.name, skipped: extracted.skipped, mathTypeFormulas: extracted.mathTypeFormulas, text: wordText });
      } catch (e) {
        toast.error(`${word.name}: ${describeError(e)}`);
      } finally {
        setBusy(null);
      }
    }
    for (const file of all.filter((f) => !isDocx(f) && !isPdf(f))) {
      const problem = validateImage(file);
      if (problem) {
        toast.error(problem === "type" ? `${file.name}: chỉ nhận ảnh PNG, JPEG, GIF, WebP.` : `${file.name}: ảnh tối đa 2 MB.`);
        continue;
      }
      added.push({ id: newPendingId(), file, previewUrl: await readAsDataUrl(file), name: file.name.toLowerCase() });
    }
    // Chọn file Word mới thì bỏ các ảnh lấy từ file Word trước
    const keep = images.filter((i) => !(word && i.fromDocx) && !added.some((a) => a.name === i.name));
    const next = [...keep, ...added];
    setImages(next);
    await check(markdown, next);
  };

  /** Hình vừa cắt từ PDF: thay ảnh cùng tên (cắt lại) rồi cho server kiểm tra lại. */
  const addCropped = async (cropped: { name: string; file: File; previewUrl: string }) => {
    const stem = imageStem(cropped.name);
    const next = [...images.filter((i) => imageStem(i.name) !== stem), { id: newPendingId(), ...cropped }];
    setImages(next);
    await check(markdown, next);
  };

  const canImport =
    !!result && result.fileIssues.length === 0 && result.missingImages.length === 0 && result.validQuestions === result.totalQuestions;
  // Phải chọn kiểu import; Import chuyên đề thì bắt buộc chọn chuyên đề
  const modeReady = mode === "exam" || (mode === "topic" && !!topic);
  const questionsInOrder = [...(result?.questions ?? [])].sort((a, b) => a.index - b.index);
  const categorizedCount = questionsInOrder.filter((q) => questionCategories[q.index]).length;
  const setAllCategories = (categoryId: string) =>
    setQuestionCategories(Object.fromEntries(questionsInOrder.map((q) => [q.index, categoryId])));

  const doImport = async (choice: ImportChoice) => {
    if (!result || !modeReady) {
      return;
    }
    const categoryId = mode === "topic" ? topicId : null;
    setImporting(false);
    setBusy("import");
    setError(null);
    try {
      // Chỉ ảnh còn được dùng mới tải lên; mã tạm được thay bằng id thật trước khi nhập
      const attached = attachImages(markdown, images);
      const used = referencedPending([attached], images);
      const replacements: Record<string, string> = {};
      for (const image of used) {
        replacements[image.id] = (await mediaApi.upload(image.file)).id;
      }
      const imported = await questionsApi.importMarkdown({
        markdown: replacePendingIds(attached, replacements),
        categoryId,
        dryRun: false,
        // Tên file: tên ngân hàng nhỏ khi file không có @title (D-81)
        fileName: fileName ?? undefined,
        forExam: choice.target !== "BANK",
        // Import đề thi: chuyên đề từng câu theo thứ tự trong file, câu không chọn vào Chưa phân loại
        questionCategoryIds: mode === "exam" ? questionsInOrder.map((q) => questionCategories[q.index] ?? null) : undefined,
      });
      setResult(imported);
      if (!imported.imported) {
        toast.error("File còn lỗi, chưa nhập câu nào.");
        return;
      }
      toast.success(`Đã nhập ${imported.totalQuestions} câu hỏi.`);
      void queryClient.invalidateQueries({ queryKey: ["question-sets"] });

      if (choice.target !== "BANK") {
        const exam = imported.exam;
        // Đề nháp đã tạo mà thêm câu / quy tắc lỗi thì mở trang soạn đề để thêm tiếp, không nhập lại file
        let draftUrl: string | null = null;
        try {
          // File không có @code (nhập đề nhanh) hay mã trùng đề khác: tự đặt mã, thử lại tối đa 5 lần khi trùng
          const now = new Date();
          const createWithCode = (attempt: number) => examsApi.create({
            code: importExamCode(exam.code, now, attempt),
            name: exam.title ?? fileName?.replace(/\.[^.]+$/, "") ?? "Đề nhập từ file",
            description: exam.description,
            instructions: exam.instructions,
            startAt: null,
            endAt: null,
            // Mặc định giống form Tạo đề thi (D-71); thời lượng theo @duration của file nếu có
            maxAttempts: NEW_EXAM_DEFAULTS.maxAttempts,
            accessMode: NEW_EXAM_DEFAULTS.accessMode,
            retakeScoringPolicy: "LATEST",
            durationMinutes: exam.durationMinutes ?? NEW_EXAM_DEFAULTS.durationMinutes,
            passPercentage: NEW_EXAM_DEFAULTS.passPercentage,
            scoreVisibility: NEW_EXAM_DEFAULTS.scoreVisibility,
            reviewPolicy: NEW_EXAM_DEFAULTS.reviewPolicy,
            categoryId: imported.categoryId,
            kind: choice.target === "EXAM_DRAW" ? choice.kind : undefined,
          });
          let created: Awaited<ReturnType<typeof createWithCode>> | null = null;
          for (let attempt = 0; created === null; attempt++) {
            try {
              created = await createWithCode(attempt);
            } catch (e) {
              if (!(e instanceof ApiError && e.code === "DUPLICATE_CODE") || attempt >= 4) throw e;
            }
          }
          const versionId = created.draftVersionId;
          if (versionId) {
            draftUrl = `/admin/exams/${created.id}/versions/${versionId}`;
            if (choice.target === "EXAM_DRAW") {
              for (const rule of choice.rules) {
                await examsApi.addPoolRule(created.id, versionId, { ...rule, categoryIds: [], tags: [], questionSetId: imported.questionSetId });
              }
            } else {
              const items = imported.questions.flatMap((q) => (q.questionId ? [{ questionId: q.questionId, score: q.score }] : []));
              await examsApi.addScoredQuestions(created.id, versionId, items);
            }
          }
          toast.success(`Đã tạo đề thi nháp.${mode === "exam" && categorizedCount < imported.totalQuestions ? " Câu chưa chọn chuyên đề nằm ở mục Chưa phân loại, phân loại sau." : ""} Kiểm tra lại rồi publish.`);
          navigate(choice.target === "EXAM_DRAW" && draftUrl ? draftUrl : `/admin/exams/${created.id}`);
          return;
        } catch (e) {
          toast.error(t(draftUrl ? "importTarget.examIncomplete" : "importTarget.examFailed", { value: imported.totalQuestions, reason: describeError(e) }));
          if (draftUrl) {
            navigate(draftUrl);
            return;
          }
        }
      }
      navigate(imported.categoryId ? `/admin/questions?categoryId=${imported.categoryId}` : "/admin/questions?uncategorized=true");
    } catch (e) {
      setError(e);
    } finally {
      setBusy(null);
    }
  };

  // Ảnh Word đã được dòng ảnh nào trong .md dùng (kể cả ghép theo câu khi AI đặt sai số thứ tự hình)
  const matched = useMemo(() => [...matchImages(markdown, images).values()], [markdown, images]);
  const referenced = useMemo(() => new Set(matched.map((i) => imageStem(i.name))), [matched]);
  // Ảnh đã chọn (lấy từ Word hoặc tự chọn) mà chưa dòng ảnh nào dùng: để gán tay cho dòng ảnh bị thiếu
  const unusedImages = useMemo(() => images.filter((i) => !matched.some((m) => m.id === i.id)), [images, matched]);
  /** Câu chứa dòng ảnh bị thiếu: câu cuối cùng bắt đầu trước dòng đó. */
  const cropTargets: CropTarget[] = (() => {
    if (!cropping) {
      return [];
    }
    const byTarget = matchImages(markdown, images);
    const questions = [...(result?.questions ?? [])].sort((a, b) => a.line - b.line);
    return imageTargets(markdown).map(({ target, line }) => {
      const q = [...questions].reverse().find((x) => x.line <= line);
      const label = q ? [t("pdfCrop.question", { label: q.label }), shortPart(q.part)].filter(Boolean).join(" · ") : t("pdfCrop.line", { line });
      return { target, label, previewUrl: byTarget.get(target)?.previewUrl ?? null };
    });
  })();
  // Đối chiếu công thức của file .md với file Word gốc: câu nào có công thức không có trong Word (AI tự viết) thì báo câu đó
  const formulaCheck = useMemo(() => (docx?.text && markdown ? checkFormulas(markdown, docx.text) : null), [docx, markdown]);
  const orderedQuestions = useMemo(() => [...(result?.questions ?? [])].sort((a, b) => a.line - b.line), [result]);
  const wordBlocks = useMemo(
    () => (docx?.text ? wordQuestionBlocks(docx.text, orderedQuestions.length) : null),
    [docx, orderedQuestions],
  );
  const wrongByQuestion = useMemo(() => {
    const map = new Map<number, string[]>();
    for (const m of formulaCheck?.missing.filter((x) => !x.explanation) ?? []) {
      const q = [...orderedQuestions].reverse().find((x) => x.line <= m.line);
      if (q) {
        map.set(q.line, [...(map.get(q.line) ?? []), m.formula]);
      }
    }
    return map;
  }, [formulaCheck, orderedQuestions]);
  const questionAt = (line: number | null) =>
    line == null ? undefined : [...(result?.questions ?? [])].filter((q) => q.line <= line).sort((a, b) => b.line - a.line)[0];
  const docxImages = images.filter((i) => i.fromDocx);
  const unusedDocx = markdown ? docxImages.filter((i) => !referenced.has(imageStem(i.name))) : [];

  const counts = useMemo(() => {
    const map = new Map<string, number>();
    for (const q of result?.questions ?? []) {
      const type = q.question?.questionType ?? "?";
      map.set(type, (map.get(type) ?? 0) + 1);
    }
    return [...map.entries()];
  }, [result]);

  return (
    <>
      <Link to="/admin/questions" className="small">← Ngân hàng câu hỏi</Link>
      <PageHeader title="Nhập đề từ file (Markdown)">
        <span className="text-secondary small">
          Đề Word / PDF / ảnh chụp → nhờ AI chuyển sang file <code>.md</code> theo hướng dẫn → nhập vào đây.
        </span>
      </PageHeader>

      <Card className="mb-3 border-primary-subtle" data-testid="import-mode">
        <Card.Body>
          <div className="fw-semibold mb-2">Bạn muốn nhập gì?</div>
          <Row className="g-2">
            <Col md={6}>
              <label className={`choice-card border rounded-3 p-3 d-flex gap-2 h-100 ${mode === "topic" ? "is-selected bg-primary-subtle border-primary" : ""}`} role="button">
                <Form.Check type="radio" name="import-mode" id="import-mode-topic" checked={mode === "topic"} onChange={() => setMode("topic")} />
                <span>
                  <span className="fw-semibold d-block">Import chuyên đề</span>
                  <span className="small text-secondary">Cả file là câu hỏi của một chuyên đề. Bắt buộc chọn chuyên đề.</span>
                </span>
              </label>
            </Col>
            <Col md={6}>
              <label className={`choice-card border rounded-3 p-3 d-flex gap-2 h-100 ${mode === "exam" ? "is-selected bg-primary-subtle border-primary" : ""}`} role="button">
                <Form.Check type="radio" name="import-mode" id="import-mode-exam" checked={mode === "exam"} onChange={() => setMode("exam")} />
                <span>
                  <span className="fw-semibold d-block">Import đề thi</span>
                  <span className="small text-secondary">
                    Đề giữa kỳ, cuối kỳ… gồm nhiều chuyên đề: chọn chuyên đề ở từng câu khi xem trước; câu không chọn vào mục Chưa phân loại.
                  </span>
                </span>
              </label>
            </Col>
          </Row>
          {mode === "topic" && (
            <Form.Group controlId="import-topic" className="mt-2" style={{ maxWidth: 420 }}>
              <Form.Label className="small fw-semibold">Chuyên đề *</Form.Label>
              <SearchableSelect
                id="import-topic"
                value={topicId}
                onChange={setTopicId}
                options={categoryOptions}
                placeholder="-- Chọn chuyên đề --"
                searchPlaceholder="Tìm theo mã hoặc tên chuyên đề..."
                loading={categories.isLoading}
                isInvalid={!topicId}
              />
              {!topicId && <Form.Text className="text-danger">Chọn chuyên đề trước khi Import.</Form.Text>}
            </Form.Group>
          )}
        </Card.Body>
      </Card>

      <Row className="g-3 mb-3">
        <Col lg={8}>
          <Card className="h-100">
            <Card.Body>
              <Row className="g-3">
                <Col md={6}>
                  <Form.Group controlId="md-file">
                    <Form.Label className="fw-semibold">1. File đề (.md)</Form.Label>
                    <Form.Control type="file" accept=".md,.markdown,.txt,text/markdown,text/plain" onChange={(e) => void onFile((e.target as HTMLInputElement).files?.[0])} />
                    {fileName && <Form.Text>Đã chọn: {fileName}</Form.Text>}
                  </Form.Group>
                </Col>
                <Col md={6}>
                  <Form.Group controlId="md-images">
                    <Form.Label className="fw-semibold">2. Hình trong đề: Word gốc, PDF hoặc ảnh</Form.Label>
                    <Form.Control
                      type="file"
                      accept=".docx,.pdf,application/pdf,image/png,image/jpeg,image/gif,image/webp"
                      multiple
                      onChange={(e) => void onImages((e.target as HTMLInputElement).files)}
                    />
                    <Form.Text>
                      Chọn <strong>file Word gốc (.docx)</strong> để tự lấy hình theo câu (<code>hinh-p1-c3.png</code>…),{" "}
                      <strong>file đề PDF</strong> để khoanh cắt từng hình, hoặc chọn ảnh có tên trùng tên ghi trong file .md.
                    </Form.Text>
                    {pdf && (
                      <Button size="sm" variant="outline-primary" className="mt-2 d-block" onClick={() => setCropping(true)}>
                        <i className="bi bi-crop me-1" aria-hidden="true" />
                        {t("pdfCrop.reopen", { name: pdf.name })}
                      </Button>
                    )}
                  </Form.Group>
                </Col>
              </Row>
              <Form.Text className="d-block mt-2">
                Xem trước xong, bấm <strong>Import</strong> để chọn cách nhập: chỉ vào kho, tạo đề gồm tất cả câu, hoặc tạo đề bốc ngẫu
                nhiên từ file này.
              </Form.Text>
            </Card.Body>
          </Card>
        </Col>
        <Col lg={4}>
          <Card className="h-100 border-primary-subtle">
            <Card.Body>
              <h2 className="h6"><i className="bi bi-robot me-1" aria-hidden="true" />Chuyển đề sang file .md bằng AI</h2>
              <ol className="small ps-3 mb-3">
                <li>Tải <strong>prompt & hướng dẫn chi tiết</strong> bên dưới (phần A dành cho thầy cô, phần B cho AI).</li>
                <li>
                  Đề <strong>Word (.docx)</strong>: bấm <strong>"Chuyển đề Word cho AI"</strong> bên dưới, SClass đổi mọi công thức
                  (kể cả MathType) sang dạng AI đọc được → file <code>…-cho-AI.md</code>. Đề <strong>PDF</strong> / ảnh: gửi thẳng cho AI.
                </li>
                <li>
                  Mở AI bất kỳ (Claude, ChatGPT, Gemini…), <strong>đính kèm file prompt và file đề</strong> (file{" "}
                  <code>-cho-AI.md</code> hoặc PDF — <strong>không</strong> gửi thẳng file Word), nhắn "Làm đúng theo PHẦN B".
                </li>
                <li>Lưu phần <strong>bên trong khối code</strong> AI trả về thành file <code>.md</code>, chọn ở bước 1.</li>
                <li>Ở bước 2 chọn file Word gốc để tự lấy hình cho từng câu; đề PDF thì chọn file PDF rồi khoanh từng hình.</li>
              </ol>
              <div className="d-grid gap-2">
                <Form.Label
                  className={`btn btn-sm btn-success mb-0 ${converting ? "disabled" : ""}`}
                  title="Chọn file đề Word (.docx): SClass đổi công thức MathType / Word sang LaTeX, đặt tên hình sẵn, tải về file .md để gửi cho AI"
                >
                  {converting ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-filetype-docx me-1" aria-hidden="true" />}
                  Chuyển đề Word cho AI (.docx → .md)
                  <Form.Control
                    type="file"
                    accept=".docx"
                    hidden
                    aria-label="Chọn đề Word để chuyển cho AI"
                    disabled={converting}
                    onChange={(e) => {
                      const input = e.target as HTMLInputElement;
                      void downloadForAi(input.files?.[0]);
                      input.value = "";
                    }}
                  />
                </Form.Label>
                <a className="btn btn-sm btn-primary" href="/huong-dan/prompt-chuyen-de-thi.md" download>
                  <i className="bi bi-download me-1" aria-hidden="true" />Tải prompt & hướng dẫn chi tiết
                </a>
                <a
                  className="btn btn-sm btn-outline-primary"
                  href="/huong-dan/de-thi-mau.zip"
                  download
                  title="File nén gồm đề Word gốc (de-goc-mau.docx) và file đã chuyển (mau-de-thi.md): thử nhập 2 bước, có hình vẽ"
                >
                  <i className="bi bi-file-earmark-zip me-1" aria-hidden="true" />Tải đề mẫu (Word gốc + .md)
                </a>
                <span className="small text-secondary">
                  Giải nén, chọn <code>mau-de-thi.md</code> ở bước 1 và <code>de-goc-mau.docx</code> ở bước 2 để thử.
                </span>
              </div>
            </Card.Body>
          </Card>
        </Col>
      </Row>

      {cropping && pdf && (
        <PdfCropDialog
          key={`${pdf.name}-${pdf.lastModified}`}
          file={pdf}
          targets={cropTargets}
          imageNames={images.map((i) => i.name)}
          onSave={(image) => void addCropped(image)}
          onClose={() => setCropping(false)}
        />
      )}

      {busy === "docx" && <div className="text-secondary small mb-2"><Spinner size="sm" className="me-2" />Đang lấy hình từ file Word…</div>}
      {docx && (
        <Card className="mb-3">
          <Card.Body>
            {docx.mathTypeFormulas > 0 && docx.text == null && (
              <Alert variant="warning" className="small py-2" data-testid="mathtype-warning">
                File Word có {docx.mathTypeFormulas} công thức MathType nhưng SClass không đọc được để đối chiếu: so tay từng công
                thức ở phần xem trước trước khi nhập.
              </Alert>
            )}
            {docx.mathTypeFormulas > 0 && (
              <div className="small text-secondary mb-2">
                File Word có {docx.mathTypeFormulas} công thức MathType — chưa có file .md thì{" "}
                <Button size="sm" variant="link" className="p-0 align-baseline" disabled={converting} onClick={() => void downloadForAi(docx.file)}>
                  tải file cho AI từ {docx.fileName}
                </Button>{" "}
                (gửi file đó cho AI, không gửi thẳng file Word).
              </div>
            )}
            <div className="fw-semibold mb-2">
              Hình lấy từ <span className="text-primary">{docx.fileName}</span>: {docxImages.length} ảnh
            </div>
            {docxImages.length > 0 && (
              <div className="d-flex flex-wrap gap-2 mb-2">
                {docxImages.map((i) => (
                  <figure key={i.id} className={`border rounded p-1 mb-0 text-center ${referenced.has(imageStem(i.name)) ? "border-success" : "border-warning"}`}>
                    <img src={i.previewUrl} alt={i.name} style={{ height: 64, maxWidth: 140, objectFit: "contain" }} />
                    <figcaption className="small"><code>{i.name}</code></figcaption>
                  </figure>
                ))}
              </div>
            )}
            {unusedDocx.length > 0 && (
              <Alert variant="warning" className="small py-2 mb-2">
                File Word có hình nhưng file .md không dùng:{" "}
                {unusedDocx.map((i) => <code key={i.id} className="me-1">{i.name}</code>)}— câu đó có thể đang thiếu hình. Thêm dòng{" "}
                <code>![mô tả](tên-ảnh)</code> vào đúng câu trong file .md (hoặc bỏ qua nếu là hình không cần thiết).
              </Alert>
            )}
            {docx.skipped.length > 0 && (
              <Alert variant="warning" className="small py-2 mb-0">
                <div className="fw-semibold">Không lấy được, cần chọn ảnh tay:</div>
                <ul className="mb-0 ps-3">
                  {docx.skipped.map((s, index) => (
                    <li key={index}>{s.name ? <code>{s.name}</code> : "Ảnh"}: {s.reason}</li>
                  ))}
                </ul>
              </Alert>
            )}
          </Card.Body>
        </Card>
      )}
      {busy === "check" && <div className="text-secondary small mb-2"><Spinner size="sm" className="me-2" />Đang đọc file…</div>}
      {error != null && <Alert variant="danger">{describeError(error)}</Alert>}

      {result && (
        <>
          <Card className="mb-3">
            <Card.Body className="d-flex flex-wrap align-items-center gap-3">
              <div>
                <div className="fw-semibold">{result.exam.title ?? "(chưa có @title)"}</div>
                <div className="small text-secondary">
                  {result.totalQuestions} câu · tổng {formatNumber(result.totalScore)} điểm
                  {result.questions.some((q) => q.question && q.score === null) &&
                    ` · ${t("importTarget.unscored", { value: result.questions.filter((q) => q.question && q.score === null).length })}`}
                  {result.exam.durationMinutes ? ` · ${result.exam.durationMinutes} phút` : ""}
                </div>
              </div>
              <div className="d-flex flex-wrap gap-1">
                {counts.map(([type, n]) => (
                  <Badge key={type} bg="info-subtle" text="dark" className="border">{TYPE_LABEL[type] ?? type}: {n}</Badge>
                ))}
              </div>
              <div className="ms-auto d-flex flex-wrap align-items-center justify-content-end gap-2">
                {canImport ? (
                  <Badge bg="success">Hợp lệ {result.validQuestions}/{result.totalQuestions}</Badge>
                ) : result.fileIssues.length === 0 && result.validQuestions === result.totalQuestions ? (
                  <Badge bg="warning" text="dark">Thiếu {result.missingImages.length} ảnh</Badge>
                ) : (
                  <Badge bg="danger">Còn lỗi — hợp lệ {result.validQuestions}/{result.totalQuestions}</Badge>
                )}
                {formulaCheck && formulaCheck.checked > 0 && !result.imported && (
                  wrongByQuestion.size > 0 ? (
                    <Badge bg="danger" title="Câu có công thức không có trong file Word gốc — xem các câu đánh dấu đỏ bên dưới">
                      {wrongByQuestion.size} câu có công thức khác file Word
                    </Badge>
                  ) : (
                    <Badge bg="success" title={`Đã đối chiếu ${formulaCheck.checked} công thức trong đề với file Word gốc`}>
                      Công thức khớp file Word
                    </Badge>
                  )
                )}
                {!!result.duplicateCount && !result.imported && (
                  <Badge bg="warning" text="dark" title={t("duplicates.importHint")}>
                    {t("duplicates.summary", { value: result.duplicateCount })}
                  </Badge>
                )}
                {!modeReady && !result.imported && (
                  <span className="small text-danger">{mode === "topic" ? "Chọn chuyên đề ở trên" : "Chọn kiểu import ở trên"}</span>
                )}
                <Button onClick={() => setImporting(true)} disabled={!canImport || !modeReady || busy !== null || result.imported}>
                  {busy === "import" ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-cloud-upload me-1" aria-hidden="true" />}
                  {result.imported ? "Đã nhập" : "Import"}
                </Button>
              </div>
            </Card.Body>
          </Card>

          {!result.imported && (
            <div className="d-flex flex-wrap align-items-center gap-2 mb-3 small">
              <span className="text-secondary">
                Sửa trước khi nhập: chọn độ khó hoặc bấm <i className="bi bi-pencil" aria-hidden="true" /> ở từng câu.
              </span>
              <Form.Select
                size="sm"
                style={{ width: "auto" }}
                aria-label="Đặt độ khó cho tất cả câu"
                value=""
                disabled={busy !== null}
                onChange={(e) => e.target.value && setAllDifficulty(e.target.value as Difficulty)}
              >
                <option value="">Đặt độ khó cho tất cả câu…</option>
                {(Object.keys(DIFFICULTY_LABEL) as Difficulty[]).map((d) => (
                  <option key={d} value={d}>{DIFFICULTY_LABEL[d]}</option>
                ))}
              </Form.Select>
              {mode === "exam" && (
                <div style={{ minWidth: 280 }}>
                  <SearchableSelect
                    size="sm"
                    value=""
                    onChange={(v) => v && setAllCategories(v)}
                    options={categoryOptions}
                    placeholder="Đặt chuyên đề cho tất cả câu…"
                    searchPlaceholder="Tìm theo mã hoặc tên chuyên đề..."
                    loading={categories.isLoading}
                  />
                </div>
              )}
              {mode === "exam" && (
                <span className="text-secondary">
                  {categorizedCount}/{result.totalQuestions} câu đã chọn chuyên đề
                </span>
              )}
              {warnedCount > 0 && (
                <Form.Check
                  type="checkbox"
                  id="import-only-warned"
                  label={t("duplicates.onlyWarned", { value: warnedCount })}
                  checked={onlyWarned}
                  onChange={(e) => setOnlyWarned(e.target.checked)}
                />
              )}
              {result.dryRun && result.duplicateCheckReady === false && <span className="text-secondary">{t("duplicates.notReady")}</span>}
              {edited && (
                <Button size="sm" variant="outline-secondary" onClick={downloadEdited}>
                  <i className="bi bi-download me-1" aria-hidden="true" />Tải file .md đã sửa
                </Button>
              )}
            </div>
          )}

          {result.fileIssues.length > 0 && (
            <Alert variant="danger">
              <div className="fw-semibold mb-1">Lỗi trong file</div>
              <ul className="mb-0 small">
                {result.fileIssues.map((i, n) => (
                  <li key={n}>{i.line ? <strong>Dòng {i.line}: </strong> : null}{i.message}</li>
                ))}
              </ul>
            </Alert>
          )}
          {mode === "exam" && unknownTopics.length > 0 && (
            <Alert variant="warning" data-testid="unknown-topics">
              <div className="fw-semibold mb-1">{unknownTopics.length} câu ghi mã chuyên đề không có trong hệ thống (hoặc chuyên đề còn chuyên đề con)</div>
              <div className="small">
                {unknownTopics.map((q) => `Câu ${q.label}${q.part ? ` (${q.part.slice(0, 8)})` : ""}: ${q.topicCode}`).join("; ")}. Chọn chuyên đề thủ công ở từng câu.
              </div>
            </Alert>
          )}
          {result.missingImages.length > 0 && (
            <Alert variant="warning" data-testid="missing-images">
              <div className="fw-semibold mb-1">Thiếu {result.missingImages.length} ảnh</div>
              <div className="small mb-2">
                {unusedImages.length > 0
                  ? "AI có thể đã gán hình cho nhầm câu. Bấm vào hình đúng (trong các hình chưa dùng) để gán cho dòng ảnh — đối chiếu với đề gốc; hoặc chọn thêm ảnh ở bước 2."
                  : "Chọn file Word gốc hoặc ảnh có tên trùng ở bước 2, hoặc sửa / xóa dòng ảnh trong câu."}
              </div>
              {result.missingImages.map((name) => {
                const line = imageRefLine(markdown, name);
                const question = questionAt(line);
                return (
                  <div key={name} className="mb-2">
                    <Badge bg="warning" text="dark" className="me-2">{name}</Badge>
                    <span className="small text-secondary">
                      {question ? `Câu ${question.label}${question.part ? ` · ${question.part}` : ""}` : null}
                      {line != null ? ` · dòng ${line}` : null}
                    </span>
                    {unusedImages.length > 0 && (
                      <div className="d-flex flex-wrap gap-2 mt-1">
                        {unusedImages.map((i) => (
                          <Button
                            key={i.id}
                            variant="light"
                            size="sm"
                            className="border p-1"
                            disabled={busy !== null}
                            title={`Dùng ${i.name} cho dòng ảnh ${name}`}
                            aria-label={`Dùng ${i.name} cho ${name}`}
                            onClick={() => void applyEdit(renameImageRef(markdown, name, i.name))}
                          >
                            <img src={i.previewUrl} alt={i.name} style={{ height: 56, maxWidth: 120, objectFit: "contain" }} />
                            <div className="small"><code>{i.name}</code></div>
                          </Button>
                        ))}
                      </div>
                    )}
                  </div>
                );
              })}
            </Alert>
          )}

          <div className="d-grid gap-3">
            {result.questions.map((q) => (
              <PreviewQuestion
                key={`${q.index}-${q.line}`}
                q={q}
                hidden={hiddenByFilter(q)}
                fileRef={fileRef}
                media={media}
                source={result.imported ? null : questionText(markdown, q.line)}
                wrongFormulas={wrongByQuestion.get(q.line) ?? []}
                wordOriginal={wordBlocks?.[orderedQuestions.indexOf(q)] ?? null}
                busy={busy !== null}
                category={
                  mode === "exam" && !result.imported
                    ? {
                        value: questionCategories[q.index] ?? "",
                        options: categoryOptions,
                        loading: categories.isLoading,
                        onChange: (v) =>
                          setQuestionCategories((prev) => {
                            const next = { ...prev };
                            if (v) next[q.index] = v;
                            else delete next[q.index];
                            return next;
                          }),
                      }
                    : null
                }
                onDifficulty={(d) => void applyEdit(setQuestionDifficulty(markdown, q.line, d))}
                onSave={(text) => applyEdit(replaceQuestion(markdown, q.line, text))}
              />
            ))}
          </div>
        </>
      )}

      <MarkdownImportDialog
        show={importing}
        mode={mode ?? "topic"}
        topic={topic ? { code: topic.code ?? "", name: topic.label } : null}
        categorized={categorizedCount}
        questions={questionsInOrder}
        canCreateExam={hasPermission(Permissions.ExamCreate) && hasPermission(Permissions.ExamUpdate)}
        examTitle={result?.exam.title ?? null}
        onHide={() => setImporting(false)}
        onConfirm={(choice) => void doImport(choice)}
      />
    </>
  );
}

function PreviewQuestion({
  q,
  hidden,
  fileRef,
  media,
  source,
  category,
  busy,
  onDifficulty,
  onSave,
  wrongFormulas,
  wordOriginal,
}: {
  q: MarkdownImportQuestion;
  /** Bị ẩn bởi ô "Chỉ hiện câu có cảnh báo": chỉ ẩn, không gỡ, để không mất phần đang sửa dở. */
  hidden: boolean;
  fileRef: FileRef;
  media: MediaUrlMap;
  /** Nội dung gốc của câu trong file .md; null = không cho sửa (đã nhập). */
  source: string | null;
  /** Import đề thi: ô chọn chuyên đề của câu (trống = Chưa phân loại); null = không hiện. */
  category: { value: string; options: SearchableOption[]; loading: boolean; onChange: (value: string) => void } | null;
  busy: boolean;
  onDifficulty: (difficulty: Difficulty | null) => void;
  onSave: (text: string) => Promise<void>;
  /** Công thức (phần đề) của câu không có trong file Word gốc: AI có thể đã tự viết. */
  wrongFormulas: string[];
  /** Đề gốc của câu này lấy từ file Word (công thức đã thành LaTeX), để đối chiếu khi sửa; null nếu không có. */
  wordOriginal: string | null;
}) {
  const { t } = useTranslation();
  const input = q.question;
  const isTrueFalse = input?.questionType === "TRUE_FALSE";
  const [draft, setDraft] = useState<string | null>(null);
  const difficulty = (input?.difficulty ?? "") as Difficulty | "";
  const suspicious = wrongFormulas.length > 0;
  const original = wordOriginal && (suspicious || draft != null) && (
    <div className="border rounded p-2 mb-2 bg-body-tertiary small" data-testid="word-original">
      <div className="fw-semibold mb-1"><i className="bi bi-file-earmark-word me-1" aria-hidden="true" />Đề gốc trong file Word</div>
      <MarkdownView content={wordOriginal} />
    </div>
  );
  return (
    <Card
      className={[q.issues.length > 0 || suspicious ? "border-danger" : "", hidden ? "d-none" : ""].filter(Boolean).join(" ") || undefined}
      data-suspicious={suspicious || undefined}
      data-testid={`import-question-${q.index}`}
    >
      <Card.Header className="d-flex flex-wrap align-items-center gap-2 bg-transparent">
        <strong>Câu {q.label}</strong>
        {q.part && <span className="small text-secondary">{q.part}</span>}
        {input && <Badge bg="primary-subtle" text="dark" className="border">{TYPE_LABEL[input.questionType] ?? input.questionType}</Badge>}
        {input && <Badge bg="light" text="dark" className="border">{q.score === null ? t("importTarget.noScore") : `${formatNumber(q.score)} điểm`}</Badge>}
        {q.code && <code className="small">{q.code}</code>}
        <span className="ms-auto" />
        {category && (
          <div style={{ width: 340, maxWidth: "100%" }}>
            <SearchableSelect
              size="sm"
              value={category.value}
              onChange={category.onChange}
              options={category.options}
              emptyLabel="Chưa phân loại"
              emptyValue=""
              placeholder="Chọn chuyên đề…"
              searchPlaceholder="Tìm theo mã hoặc tên chuyên đề..."
              loading={category.loading}
            />
          </div>
        )}
        <span className="small text-secondary">dòng {q.line}</span>
        {source != null && (
          <>
            <Form.Select
              size="sm"
              style={{ width: "auto" }}
              aria-label={`Độ khó câu ${q.label}`}
              value={difficulty}
              disabled={busy || draft != null}
              onChange={(e) => onDifficulty((e.target.value || null) as Difficulty | null)}
            >
              <option value="">Độ khó: chưa đặt</option>
              {(Object.keys(DIFFICULTY_LABEL) as Difficulty[]).map((d) => (
                <option key={d} value={d}>{DIFFICULTY_LABEL[d]}</option>
              ))}
            </Form.Select>
            <Button
              size="sm"
              variant={draft != null ? "secondary" : "outline-primary"}
              disabled={busy}
              onClick={() => setDraft(draft != null ? null : source)}
              aria-label={`Sửa câu ${q.label}`}
              title="Sửa nội dung câu trong file .md"
            >
              <i className="bi bi-pencil" aria-hidden="true" />
            </Button>
          </>
        )}
      </Card.Header>
      <Card.Body>
        {suspicious && draft == null && (
          <Alert variant="danger" className="py-2 small">
            <div className="fw-semibold mb-1">
              Công thức không có trong file Word gốc — AI có thể đã tự viết (thường do gửi thẳng file Word cho AI):
            </div>
            <div className="d-flex flex-wrap gap-2 mb-2">
              {wrongFormulas.map((f, n) => (
                <span key={n} className="border border-danger rounded px-1 bg-body">
                  <MarkdownView content={`$${f}$`} inline />
                </span>
              ))}
            </div>
            {source != null && (
              <Button size="sm" variant="danger" disabled={busy} onClick={() => setDraft(source)}>
                <i className="bi bi-pencil me-1" aria-hidden="true" />Sửa câu này theo đề gốc
              </Button>
            )}
          </Alert>
        )}
        {draft == null && original}
        {draft != null && (
          <div className="mb-3">
            {original}
            <Form.Control
              as="textarea"
              aria-label={`Nội dung câu ${q.label} (định dạng elearning-exam/1)`}
              className="font-monospace small"
              rows={Math.min(24, Math.max(6, draft.split("\n").length + 1))}
              value={draft}
              onChange={(e) => setDraft(e.target.value)}
            />
            <div className="d-flex flex-wrap align-items-center gap-2 mt-2">
              <Button
                size="sm"
                disabled={busy}
                onClick={async () => {
                  await onSave(draft);
                  setDraft(null);
                }}
              >
                {busy ? <Spinner size="sm" className="me-1" /> : <i className="bi bi-check-lg me-1" aria-hidden="true" />}Lưu và kiểm tra lại
              </Button>
              <Button size="sm" variant="outline-secondary" onClick={() => setDraft(null)}>Hủy</Button>
              <span className="small text-secondary">
                Giữ đúng định dạng: <code>@content:</code>, <code>@option A:</code>, <code>@answer:</code>, <code>@difficulty: 1 | 2 | 3 | 4</code>…
              </span>
            </div>
          </div>
        )}
        {q.issues.length > 0 && (
          <Alert variant="danger" className="py-2 small">
            <ul className="mb-0 ps-3">
              {q.issues.map((i, n) => <li key={n}>{i.line ? <strong>Dòng {i.line}: </strong> : null}{i.message}</li>)}
            </ul>
          </Alert>
        )}
        {!!q.duplicates?.length && (
          q.duplicates.some(isStrongMatch) ? (
            <Alert variant="warning" className="py-2 small">
              <DuplicateMatches matches={q.duplicates} total={q.duplicateTotal ?? q.duplicates.length} fileRef={fileRef} />
            </Alert>
          ) : (
            <div className="mb-2">
              <DuplicateMatches matches={q.duplicates} total={q.duplicateTotal ?? q.duplicates.length} fileRef={fileRef} />
            </div>
          )
        )}
        {input && (
          <>
            <MarkdownView content={input.content} media={media} />
            {input.options && input.options.length > 0 && !isTrueFalse && (
              <ul className="list-unstyled mt-2 mb-0">
                {input.options.map((o) => (
                  <li key={o.optionCode} className={`d-flex gap-2 align-items-start p-1 rounded ${o.isCorrect ? "bg-success-subtle" : ""}`}>
                    <strong>{o.optionCode}.</strong>
                    <MarkdownView content={o.content} inline media={media} />
                    {o.isCorrect && <i className="bi bi-check-circle-fill text-success ms-auto" aria-label="Đáp án đúng" />}
                  </li>
                ))}
              </ul>
            )}
            {isTrueFalse && input.options && (
              <Table size="sm" className="mt-2 mb-0">
                <tbody>
                  {input.options.map((o) => (
                    <tr key={o.optionCode}>
                      <td style={{ width: 32 }}><strong>{o.optionCode})</strong></td>
                      <td><MarkdownView content={o.content} inline media={media} /></td>
                      <td style={{ width: 80 }} className="text-end">
                        <Badge bg={o.isCorrect ? "success" : "secondary"}>{o.isCorrect ? "Đúng" : "Sai"}</Badge>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </Table>
            )}
            {input.questionType === "FILL_IN" && (
              <div className="mt-2 small">
                <span className="text-secondary">Đáp án: </span>
                <strong>
                  {input.answerDataType === "NUMBER"
                    ? `${formatAnswerNumber(input.correctAnswerNumber ?? 0)}${input.numericTolerance ? ` (± ${formatAnswerNumber(input.numericTolerance)})` : ""}`
                    : (input.acceptedAnswers ?? []).join(" | ")}
                </strong>
              </div>
            )}
            <TheoryBasisBox content={input.theoryBasis} media={media} />
            {input.explanation && (
              <details className="mt-2">
                <summary className="small text-primary">Lời giải</summary>
                <div className="small mt-1"><MarkdownView content={input.explanation} media={media} /></div>
              </details>
            )}
          </>
        )}
      </Card.Body>
    </Card>
  );
}
