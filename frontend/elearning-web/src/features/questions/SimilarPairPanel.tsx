import { useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { Alert, Badge, Button, Card, Col, Row } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ActiveBadge } from "../../components/common/DataTable";
import { ConfirmDialog, ErrorAlert, Loading } from "../../components/common/Feedback";
import { MarkdownView } from "../../components/common/MarkdownView";
import { MediaUrls } from "../../components/common/MediaUrls";
import { TheoryBasisBox } from "../../components/common/TheoryBasisBox";
import { useToast } from "../../components/common/toast";
import { Permissions } from "../../constants/permissions";
import { similarPairsApi } from "../../services/api";
import { toApiError } from "../../services/apiClient";
import type { SimilarPairSide, SimilarPairStatus } from "../../types/api";
import { formatDateTime } from "../../utils/format";
import { useAuth } from "../auth/useAuth";
import { markCaseDifferences } from "./caseDiff";
import { QuestionAnswers } from "./QuestionAnswers";
import { KIND_VARIANT } from "./similarPairKinds";

/**
 * Vừa hiện ra thì khóa nút một lúc: các cặp dùng chung vị trí nút, nên lần bấm thứ hai của một cú bấm đúp sẽ trúng nút của
 * nội dung người dùng chưa kịp xem (BUG-04).
 */
const SETTLE_MS = 500;

/** true khi nội dung `view` đã hiện đủ lâu; đổi sang nội dung khác thì về false ngay trong lần vẽ đó. */
function useSettled(view: string | null): boolean {
  const [settled, setSettled] = useState<string | null>(null);
  useEffect(() => {
    if (view === null) return;
    const timer = setTimeout(() => setSettled(view), SETTLE_MS);
    return () => {
      clearTimeout(timer);
      // Quay lại nội dung cũ (đóng hộp thoại) cũng phải chờ lại
      setSettled(null);
    };
  }, [view]);
  return view !== null && settled === view;
}

type Dialog = { type: "deactivate"; side: SimilarPairSide } | { type: "merge" };

type Props = {
  pairId: string;
  status: SimilarPairStatus;
  /** Đang tìm cặp kế tiếp. */
  moving: boolean;
  onBack: () => void;
  /**
   * Phải rời cặp này: mở cặp khác hoặc về danh sách, không được giữ nguyên cặp.
   * resolved: cặp này vừa được xử lý (bởi mình hoặc người khác) nên không còn trong danh sách.
   */
  onNext: (resolved: boolean) => void;
};

/** Hai câu của một cặp đặt cạnh nhau và các thao tác xử lý (D-105). Server kiểm tra lại quyền, phiên bản và trạng thái của cặp. */
export function SimilarPairPanel({ pairId, status, moving, onBack, onNext }: Props) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const canUpdate = useAuth().hasPermission(Permissions.QuestionUpdate);
  const pair = useQuery({
    queryKey: ["similar-pairs", "detail", pairId],
    queryFn: () => similarPairsApi.get(pairId),
    // Luôn lấy bản mới: thao tác gửi kèm rowVersion, và người dùng hay sửa câu ở tab khác rồi quay lại
    staleTime: 0,
    gcTime: 0,
    refetchOnWindowFocus: "always",
  });

  const heading = useRef<HTMLHeadingElement>(null);
  const loaded = !!pair.data;
  useEffect(() => {
    if (loaded) heading.current?.focus();
  }, [loaded]);

  // Giữ nội dung hộp thoại trong lúc nó mờ dần, chỉ đổi cờ mở
  const [dialog, setDialog] = useState<Dialog | null>(null);
  const [dialogOpen, setDialogOpen] = useState(false);
  const ask = (next: Dialog) => {
    setDialog(next);
    setDialogOpen(true);
  };

  // Cờ đồng bộ: hai lần bấm liền nhau tới trước khi nút kịp khóa ở lần vẽ sau
  const running = useRef(false);
  const once = (run: () => void) => {
    if (running.current) return;
    running.current = true;
    run();
  };
  /**
   * Sang cặp kế: không mở lại cờ `running`, vì `onNext` luôn thay khung này bằng khung của cặp khác hoặc danh sách.
   * Mở lại ở đây thì lần bấm thứ hai có thể lọt vào lúc khung cũ chưa kịp thay (BUG-04).
   */
  const leave = (resolved: boolean) => {
    running.current = true;
    onNext(resolved);
  };

  /** Chạy một thao tác; hàm trả về câu thông báo khi xong. */
  const action = useMutation({
    mutationFn: (run: () => Promise<string>) => run(),
    onSuccess: (message) => {
      setDialogOpen(false);
      toast.success(message);
      // Câu bị tắt hoặc đổi nhóm: danh sách câu, trang soạn câu và trang soạn đề phải tải lại
      ["questions", "question", "version"].forEach((key) => void queryClient.invalidateQueries({ queryKey: [key] }));
      leave(true);
    },
    onError: async (error) => {
      const { code } = toApiError(error);
      if (code === "VARIANT_GROUP_MERGE_REQUIRED") {
        // Có người vừa đưa một trong hai câu vào nhóm khác: tải lại để hỏi với số câu đúng
        await pair.refetch();
        running.current = false;
        ask({ type: "merge" });
        return;
      }
      setDialogOpen(false);
      toast.error(error);
      if (code === "PAIR_ALREADY_RESOLVED" || code === "SIMILAR_PAIR_NOT_FOUND") {
        leave(true);
        return;
      }
      running.current = false;
      if (code === "CONCURRENCY_CONFLICT") {
        void queryClient.invalidateQueries({ queryKey: ["similar-pairs"] });
      }
    },
  });
  const act = (run: () => Promise<string>) => once(() => action.mutate(run));
  const busy = moving || action.isPending;
  // Nội dung đang hiện: hai câu ở phiên bản nào, có hộp thoại hay không
  const settled = useSettled(
    pair.data ? [pair.data.left.question.rowVersion, pair.data.right.question.rowVersion, dialogOpen].join("|") : null,
  );
  const locked = busy || !settled;

  const caseOnly = pair.data?.kind === "CASE_ONLY";
  const left = pair.data?.left;
  const right = pair.data?.right;
  const marked = useMemo(() => {
    if (!caseOnly || !left || !right) return null;
    const text = ({ question }: SimilarPairSide) => ({ content: question.content, options: question.options.map((o) => o.content) });
    return markCaseDifferences(text(left), text(right));
  }, [caseOnly, left, right]);

  const gone = !!pair.error && toApiError(pair.error).status === 404;
  if (gone || !pair.data || !left || !right) {
    return (
      <>
        <BackButton onClick={onBack} />
        {gone ? (
          <Alert variant="warning" className="d-flex flex-wrap justify-content-between align-items-center gap-2">
            <span>{t("similarPairs.gone")}</span>
            <Button size="sm" variant="outline-dark" disabled={busy} onClick={() => once(() => leave(true))}>{t("similarPairs.nextPair")}</Button>
          </Alert>
        ) : pair.error ? (
          <ErrorAlert error={pair.error} onRetry={() => void pair.refetch()} />
        ) : (
          <Loading />
        )}
      </>
    );
  }

  const { kind, imageCheck, similarity } = pair.data;
  const rowVersions = { leftRowVersion: left.question.rowVersion, rightRowVersion: right.question.rowVersion };
  const leftGroup = left.question.variantGroupId ?? null;
  const rightGroup = right.question.variantGroupId ?? null;
  const sameGroup = leftGroup !== null && leftGroup === rightGroup;
  const dismissed = status === "NOT_DUPLICATE";
  const bothActive = left.question.isActive && right.question.isActive;
  const canResolve = canUpdate && !sameGroup && !dismissed && bothActive;

  const deactivate = ({ question }: SimilarPairSide) =>
    act(async () => {
      await similarPairsApi.deactivate(pairId, { questionId: question.id, ...rowVersions });
      return t("similarPairs.deactivated", { code: question.code });
    });
  const group = (merge: boolean) =>
    act(async () => {
      const { size } = await similarPairsApi.group([left.question.id, right.question.id], merge);
      return t("similarPairs.grouped", { value: size });
    });

  const column = (side: SimilarPairSide, texts: { content: string; options: readonly string[] } | undefined) => (
    <Col lg={6}>
      <PairSide
        side={side}
        texts={texts}
        action={
          canResolve && (
            <Button
              size="sm"
              variant="outline-danger"
              disabled={locked}
              aria-label={t("similarPairs.deactivateLabel", { code: side.question.code })}
              onClick={() => (caseOnly || side.usage.draftExamCount > 0 ? ask({ type: "deactivate", side }) : deactivate(side))}
            >
              {t("similarPairs.deactivate")}
            </Button>
          )
        }
      />
    </Col>
  );

  return (
    <>
      <BackButton onClick={onBack} />
      <div className="mb-3">
        <h1 ref={heading} tabIndex={-1} className="h4 mb-1 page-title">
          {t("similarPairs.pairTitle", { left: left.question.code, right: right.question.code })}
        </h1>
        <Badge {...KIND_VARIANT[kind]} className="text-wrap me-2">{t(`enums.questionPairKind.${kind}`)}</Badge>
        {kind === "SIMILAR" && <span className="small me-2">{t("similarPairs.similarity", { value: similarity })}</span>}
        <span className="small text-secondary">
          {t(`similarPairs.advice.${kind}`)}
          {(imageCheck === "DIFFERENT" || imageCheck === "UNKNOWN") && ` ${t(`similarPairs.image.${imageCheck}`)}`}
        </span>
      </div>

      <div className="d-flex flex-wrap gap-2 mb-2">
        {canResolve && (
          <>
            <Button
              size="sm"
              variant={kind === "SAME_FORM" ? "primary" : "outline-primary"}
              disabled={locked}
              onClick={() => (leftGroup && rightGroup ? ask({ type: "merge" }) : group(false))}
            >
              {t("similarPairs.group")}
            </Button>
            <Button
              size="sm"
              variant="outline-primary"
              disabled={locked}
              onClick={() =>
                act(async () => {
                  await similarPairsApi.markNotDuplicate(pairId, rowVersions);
                  return t("similarPairs.marked");
                })
              }
            >
              {t("similarPairs.notDuplicate")}
            </Button>
          </>
        )}
        {canUpdate && dismissed && (
          <Button
            size="sm"
            variant="outline-primary"
            disabled={locked}
            onClick={() =>
              act(async () => {
                await similarPairsApi.unmarkNotDuplicate(pairId);
                return t("similarPairs.unmarked");
              })
            }
          >
            {t("similarPairs.unmark")}
          </Button>
        )}
        <Button size="sm" variant="outline-secondary" disabled={locked} onClick={() => once(() => leave(false))}>{t("similarPairs.skip")}</Button>
      </div>
      <p className="small text-secondary">
        {sameGroup ? t("similarPairs.sameGroupHint") : canResolve ? t("similarPairs.actionsHint") : !bothActive && !dismissed ? t("similarPairs.inactiveHint") : null}
      </p>

      <Row className="g-3">
        {column(left, marked?.left)}
        {column(right, marked?.right)}
      </Row>

      <ConfirmDialog
        show={dialogOpen}
        title={dialog?.type === "deactivate" ? t("similarPairs.deactivateTitle", { code: dialog.side.question.code }) : t("similarPairs.mergeTitle")}
        confirmText={dialog?.type === "deactivate" ? t("similarPairs.deactivate") : t("similarPairs.merge")}
        variant={dialog?.type === "deactivate" ? "danger" : "primary"}
        busy={busy}
        confirmDisabled={!settled}
        onCancel={() => setDialogOpen(false)}
        onConfirm={() => {
          // Hộp thoại đang mờ dần vẫn nhận phím Enter
          if (!dialogOpen || !dialog) return;
          if (dialog.type === "deactivate") deactivate(dialog.side);
          else group(true);
        }}
      >
        {dialog?.type === "merge" && (
          <p className="mb-0">
            {t("similarPairs.mergeBody", { left: left.question.variantGroupSize ?? 1, right: right.question.variantGroupSize ?? 1 })}
          </p>
        )}
        {dialog?.type === "deactivate" && (
          <>
            {dialog.side.usage.draftExamCount > 0 && (
              <p>
                {t("similarPairs.deactivateDraft", {
                  code: dialog.side.question.code,
                  value: dialog.side.usage.draftExamCount,
                  names: draftNames(t, dialog.side.usage),
                })}
              </p>
            )}
            {caseOnly && <p className="mb-0">{t("similarPairs.deactivateCaseOnly", { code: dialog.side.question.code })}</p>}
          </>
        )}
      </ConfirmDialog>
    </>
  );
}

/** Tên các đề nháp; server chỉ trả một phần khi câu nằm trong nhiều đề. */
function draftNames(t: ReturnType<typeof useTranslation>["t"], { draftExams, draftExamCount }: SimilarPairSide["usage"]): string {
  const names = draftExams.map((e) => e.name).join(", ");
  return draftExamCount > draftExams.length ? t("similarPairs.andMore", { names, value: draftExamCount - draftExams.length }) : names;
}

function BackButton({ onClick }: { onClick: () => void }) {
  const { t } = useTranslation();
  return (
    <Button variant="link" size="sm" className="p-0 mb-2" onClick={onClick}>
      ← {t("similarPairs.backToList")}
    </Button>
  );
}

/** Một câu của cặp: đề, hình, đáp án, lời giải và thông tin để chọn giữ câu nào. */
function PairSide({ side, texts, action }: { side: SimilarPairSide; texts: { content: string; options: readonly string[] } | undefined; action: ReactNode }) {
  const { t } = useTranslation();
  const { question, createdByName, usage } = side;
  const facts: [string, ReactNode][] = [
    [t("similarPairs.category"), question.categoryName ?? t("similarPairs.noCategory")],
    [t("similarPairs.questionType"), t(`enums.questionType.${question.questionType}`)],
    [t("similarPairs.difficulty"), question.difficulty ? t(`enums.difficulty.${question.difficulty}`) : "—"],
    [t("similarPairs.tags"), question.tags.join(", ") || "—"],
    [t("similarPairs.createdBy"), createdByName ?? "—"],
    [t("similarPairs.createdAt"), formatDateTime(question.createdAt)],
    [
      t("similarPairs.usage"),
      <>
        {usage.draftExamCount > 0 && <div>{t("similarPairs.usageDraft", { value: usage.draftExamCount, names: draftNames(t, usage) })}</div>}
        {usage.publishedExamCount > 0 && <div>{t("similarPairs.usagePublished", { value: usage.publishedExamCount })}</div>}
        {usage.draftExamCount + usage.publishedExamCount === 0 && t("similarPairs.usageNone")}
      </>,
    ],
  ];
  return (
    <Card as="section" className="h-100" aria-label={question.code}>
      <Card.Header className="d-flex flex-wrap align-items-center gap-2">
        <a href={`/admin/questions/${question.id}/edit`} target="_blank" rel="noopener" title={t("similarPairs.openInTab", { code: question.code })}>
          {question.code}
        </a>
        <ActiveBadge active={question.isActive} />
        <span className="ms-auto">{action}</span>
      </Card.Header>
      <Card.Body>
        <MediaUrls value={question.media}>
          <MarkdownView content={texts?.content ?? question.content} format={question.contentFormat} marks={!!texts} />
          <div className="mt-3">
            {question.questionType === "ESSAY" ? (
              <p className="small text-secondary mb-0">{t("similarPairs.essay")}</p>
            ) : (
              <QuestionAnswers
                question={texts ? { ...question, options: question.options.map((o, i) => ({ ...o, content: texts.options[i] ?? o.content })) } : question}
                marks={!!texts}
              />
            )}
          </div>
          <TheoryBasisBox content={question.theoryBasis} className="mt-3" />
          <div className="mt-3 small">
            <div className="fw-semibold">{t("similarPairs.explanation")}</div>
            {question.explanation?.trim() ? <MarkdownView content={question.explanation} /> : <span className="text-secondary">{t("similarPairs.noExplanation")}</span>}
          </div>
        </MediaUrls>
        <dl className="row small mb-0 mt-3 pt-2 border-top">
          {facts.map(([name, value]) => (
            <div key={name} className="col-12 d-flex gap-2">
              <dt className="text-secondary fw-normal flex-shrink-0">{name}:</dt>
              <dd className="mb-1 min-w-0 text-break">{value}</dd>
            </div>
          ))}
        </dl>
      </Card.Body>
    </Card>
  );
}
