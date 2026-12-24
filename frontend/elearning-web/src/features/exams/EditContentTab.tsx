import { memo, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Alert, Badge, Button, Form, Modal, Spinner } from "react-bootstrap";
import { Link, useBlocker } from "react-router";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { examsApi } from "../../services/api";
import { ConfirmDialog, Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { MarkdownView } from "../../components/common/MarkdownView";
import { MediaUrls } from "../../components/common/MediaUrls";
import { useToast } from "../../components/common/toast";
import { Permissions } from "../../constants/permissions";
import { describeError } from "../../utils/errors";
import { useAuth } from "../auth/useAuth";
import type { ContentFormat, ExamDetail, VersionDetail, VersionQuestion } from "../../types/api";
import { AnswerKeyFields } from "./AnswerKeyFields";
import { applyKey, initialKey, isClassic } from "./answerKey";
import { buildPlan, isEdited, isVoiding, revisionBlock, textLock, type EditErrorKey, type QuestionEdit, type RevisionBlock, type SavePlan } from "./contentEdit";
import "./examPages.css";

type Edits = Record<string, QuestionEdit>;

/** Phần còn lại chưa lưu được sau một lần bấm Lưu. `at`: số câu bị lỗi, hoặc "text" khi lỗi ở bước tạo bản nháp. */
interface SaveFailure {
  savedOrders: number[];
  at: number | "text";
  message: string;
}

/**
 * Tab "Sửa nội dung" (D-79). Sửa đáp án / hủy câu: lưu ngay trên phiên bản đang chọn và chấm lại (D-11).
 * Sửa chữ: tạo bản nháp mới chép từ phiên bản đang dùng, vì phiên bản đã phát hành là bất biến.
 */
export function EditContentTab({ exam }: { exam: ExamDetail }) {
  const { t } = useTranslation();
  const versions = exam.versions.filter((v) => v.status !== "DRAFT").sort((a, b) => b.versionNumber - a.versionNumber);
  const [picked, setPicked] = useState<string>();
  const versionId = versions.some((v) => v.id === picked) ? picked! : (exam.publishedVersionId ?? versions[0]?.id);
  // Giữ phần đang sửa theo mã câu nên đổi phiên bản rồi quay lại vẫn còn
  const [edits, setEdits] = useState<Edits>({});
  // Đã sửa thì giữ nguyên phiên bản đang xem: người khác phát hành bản mới không được đổi màn hình giữa chừng
  const changeEdits = useCallback(
    (update: (current: Edits) => Edits) => {
      setPicked(versionId);
      setEdits(update);
    },
    [versionId],
  );
  const version = useQuery({
    queryKey: ["version", versionId],
    queryFn: () => examsApi.version(exam.id, versionId!),
    enabled: !!versionId,
  });

  if (!versionId) {
    return <Empty text={t("answerEdit.noVersion")} />;
  }
  return (
    <>
      <div className="ed-cfg">
        <label className="fw-semibold" htmlFor="edit-version">{t("answerEdit.config")}</label>
        <Form.Select id="edit-version" size="sm" className="w-auto" value={versionId} onChange={(e) => setPicked(e.target.value)}>
          {versions.map((v) => (
            <option key={v.id} value={v.id}>v{v.versionNumber} · {t(`enums.versionStatus.${v.status}`)}</option>
          ))}
        </Form.Select>
        {version.data && (
          <>
            <Form.Check type="switch" id="edit-fixed-questions" disabled readOnly checked={!version.data.shuffleQuestions} label={t("answerEdit.fixedQuestions")} />
            <Form.Check type="switch" id="edit-fixed-options" disabled readOnly checked={!version.data.shuffleOptions} label={t("answerEdit.fixedOptions")} />
          </>
        )}
        <span className="small text-secondary ms-auto">{t("answerEdit.configReadOnly")}</span>
      </div>
      {version.error ? (
        <ErrorAlert error={version.error} onRetry={() => void version.refetch()} />
      ) : version.data ? (
        <VersionEditor
          key={version.data.id}
          exam={exam}
          version={version.data}
          edits={edits}
          setEdits={changeEdits}
        />
      ) : (
        <Loading />
      )}
    </>
  );
}

function VersionEditor({
  exam,
  version,
  edits,
  setEdits,
}: {
  exam: ExamDetail;
  version: VersionDetail;
  edits: Edits;
  setEdits: (update: (current: Edits) => Edits) => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();
  const canKey = hasPermission(Permissions.ExamRegrade);
  const lock = textLock(version, hasPermission(Permissions.ExamUpdate));
  const questions = useMemo(() => [...version.questions].sort((a, b) => a.order - b.order), [version.questions]);
  const changed = questions.filter((q) => isEdited(q, edits[q.id]));
  const [errors, setErrors] = useState<Record<string, EditErrorKey>>({});
  const [plan, setPlan] = useState<SavePlan | null>(null);
  const [block, setBlock] = useState<RevisionBlock | null>(null);
  const [failure, setFailure] = useState<SaveFailure | null>(null);
  const [created, setCreated] = useState<VersionDetail | null>(null);
  const draft = exam.versions.find((v) => v.id === exam.draftVersionId);
  // isPending chỉ đổi ở lần vẽ sau nên bấm đúp thật nhanh vẫn lọt; ref chặn ngay lần bấm thứ hai
  const saving = useRef(false);

  const edit = useCallback(
    (id: string, patch: QuestionEdit) => {
      setEdits((current) => ({ ...current, [id]: { ...current[id], ...patch } }));
      setErrors((current) => {
        if (!(id in current)) return current;
        const { [id]: _removed, ...rest } = current;
        return rest;
      });
    },
    [setEdits],
  );

  // Kiểm tra bản nháp TRƯỚC khi mở hộp xác nhận: đã có nháp khác thì chưa chấm lại gì
  const prepare = useMutation({
    mutationFn: async () => {
      const next = buildPlan(questions, edits);
      const firstError = questions.find((q) => next.errors[q.id]);
      setErrors(next.errors);
      if (firstError) {
        document.getElementById(`edit-q-${firstError.id}`)?.scrollIntoView({ block: "center" });
        return;
      }
      if (next.texts.length > 0) {
        const fresh = await queryClient.fetchQuery({ queryKey: ["exam", exam.id], queryFn: () => examsApi.get(exam.id), staleTime: 0 });
        const blocked = revisionBlock(fresh, version.id);
        if (blocked) {
          setBlock(blocked);
          return;
        }
      }
      setPlan(next);
    },
    onError: (e) => toast.error(e),
  });

  /** Server đã nhận: cập nhật ngay phiên bản đang giữ và bỏ phần sửa tương ứng, để bấm Lưu lại không chấm lại lần nữa. */
  const markSaved = (id: string, update: (q: VersionQuestion) => VersionQuestion, saved: (keyof QuestionEdit)[]) => {
    queryClient.setQueryData<VersionDetail>(["version", version.id], (v) => v && { ...v, questions: v.questions.map((q) => (q.id === id ? update(q) : q)) });
    setEdits((current) => {
      const rest = { ...current[id] };
      saved.forEach((k) => delete rest[k]);
      return { ...current, [id]: rest };
    });
  };

  const save = useMutation({
    mutationFn: async ({ plan: todo, reason }: { plan: SavePlan; reason: string }) => {
      const savedOrders: number[] = [];
      let regraded = 0;
      for (const { question, body, void: voiding } of todo.keys) {
        try {
          if (body) {
            const summary = await examsApi.correctAnswerKey(exam.id, version.id, question.id, { ...body, reason });
            regraded = Math.max(regraded, summary.affectedAttempts);
            markSaved(question.id, (q) => applyKey(q, body), ["key"]);
          }
          if (voiding) {
            const summary = await examsApi.voidQuestion(exam.id, version.id, question.id, reason);
            regraded = Math.max(regraded, summary.affectedAttempts);
            markSaved(question.id, (q) => ({ ...q, isVoided: true }), ["void", "key"]);
          }
          savedOrders.push(question.order);
        } catch (e) {
          return { failure: { savedOrders, at: question.order, message: describeError(e) } };
        }
      }
      if (todo.texts.length === 0) {
        return { savedOrders, regraded };
      }
      try {
        const revised = await examsApi.reviseContent(exam.id, version.id, todo.texts.map((x) => x.revision));
        setEdits((current) => {
          const next = { ...current };
          todo.texts.forEach(({ question }) => delete next[question.id]);
          return next;
        });
        return { savedOrders, regraded, revised };
      } catch (e) {
        return { failure: { savedOrders, at: "text" as const, message: describeError(e) } };
      }
    },
    onSuccess: (result) => {
      if (result.failure) {
        setFailure(result.failure);
        return;
      }
      if (result.revised) setCreated(result.revised);
      if (result.savedOrders.length > 0) toast.success(t("answerEdit.regraded", { count: result.savedOrders.length, attempts: result.regraded }));
    },
    onSettled: () => {
      saving.current = false;
      setPlan(null);
      for (const key of ["version", "exam", "answer-key-corrections"]) {
        void queryClient.invalidateQueries({ queryKey: [key, key === "version" ? version.id : exam.id] });
      }
      // essay-grading, manual-grading: hủy câu tự luận làm đổi số bài chờ chấm (D-90)
      for (const key of ["results", "attempts", "result-matrix", "question-stats", "admin-attempt", "question-report", "essay-grading", "manual-grading"]) {
        void queryClient.invalidateQueries({ queryKey: [key] });
      }
    },
  });

  const openSave = () => {
    setFailure(null);
    setCreated(null);
    prepare.mutate();
  };

  const totalEdited = useUnsavedGuard(edits, queryClient.getQueriesData<VersionDetail>({ queryKey: ["version"] }).flatMap(([, v]) => v?.questions ?? []));

  return (
    <MediaUrls value={version.media}>
      {lock === null ? (
        <Alert variant="info" className="small py-2">
          <i className="bi bi-pencil-square me-1" aria-hidden="true" />
          {t("answerEdit.textOpen", { version: version.versionNumber })}
        </Alert>
      ) : (
        <Alert variant="warning" className="small py-2">
          <i className="bi bi-lock-fill me-1" aria-hidden="true" />
          {t(`answerEdit.lock.${lock}`)}
        </Alert>
      )}
      {lock === null && draft && (
        <Alert variant="warning" className="small py-2">
          {t("answerEdit.draftNotice", { version: draft.versionNumber })}{" "}
          <Link to={`/admin/exams/${exam.id}/versions/${draft.id}`}>{t("answerEdit.openDraft", { version: draft.versionNumber })}</Link>
        </Alert>
      )}
      {!canKey && <Alert variant="secondary" className="small py-2">{t("answerEdit.keyLocked")}</Alert>}

      {questions.map((q) => (
        <QuestionEditor
          key={q.id}
          question={q}
          edit={edits[q.id]}
          canKey={canKey && !save.isPending}
          canText={lock === null && !save.isPending}
          error={errors[q.id]}
          onEdit={edit}
        />
      ))}

      {failure && (
        <Alert variant="danger" dismissible onClose={() => setFailure(null)}>
          {failure.savedOrders.length > 0 && <div>{t("answerEdit.partSaved", { orders: failure.savedOrders.join(", ") })}</div>}
          <div>{failure.at === "text" ? t("answerEdit.textFailed", { message: failure.message }) : t("answerEdit.keyFailed", { order: failure.at, message: failure.message })}</div>
        </Alert>
      )}
      {created && (
        <Alert variant="success" dismissible onClose={() => setCreated(null)}>
          {t("answerEdit.draftCreated", { version: created.versionNumber })}{" "}
          <Link to={`/admin/exams/${exam.id}/versions/${created.id}`}>{t("answerEdit.openDraft", { version: created.versionNumber })}</Link>
        </Alert>
      )}
      <div className="ed-foot">
        <span className="small text-secondary" role="status">
          {changed.length > 0 ? t("answerEdit.changedCount", { count: changed.length }) : t("answerEdit.noChange")}
          {totalEdited > changed.length && <> · {t("answerEdit.otherVersions", { count: totalEdited - changed.length })}</>}
        </span>
        <Button className="ms-auto" disabled={changed.length === 0 || prepare.isPending || save.isPending} onClick={openSave}>
          {prepare.isPending ? <Spinner animation="border" size="sm" className="me-1" /> : <i className="bi bi-check2-circle me-1" aria-hidden="true" />}
          {t("answerEdit.save")}
        </Button>
      </div>

      <ConfirmDialog
        show={plan !== null}
        title={t("answerEdit.confirmTitle")}
        confirmText={t(plan?.keys.length === 0 ? "answerEdit.saveDraft" : "answerEdit.save")}
        requireReason={(plan?.keys.length ?? 0) > 0}
        busy={save.isPending}
        onCancel={() => !save.isPending && setPlan(null)}
        onConfirm={(reason) => {
          if (!plan || saving.current) return;
          saving.current = true;
          save.mutate({ plan, reason });
        }}
      >
        {plan && <PlanSummary plan={plan} version={version.versionNumber} />}
      </ConfirmDialog>
      <Modal show={block !== null} onHide={() => setBlock(null)} centered>
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">{t("answerEdit.blockedTitle")}</Modal.Title>
        </Modal.Header>
        <Modal.Body>
          <p className="mb-2">{t(block?.reason === "versionReplaced" ? "answerEdit.versionReplaced" : "answerEdit.draftExists")}</p>
          <p className="mb-0">{t("answerEdit.nothingSaved")}</p>
        </Modal.Body>
        <Modal.Footer>
          <Button variant="secondary" onClick={() => setBlock(null)}>{t("common.close")}</Button>
          {block?.reason === "draftExists" && (
            // Mở thẻ mới để phần đang sửa ở đây không mất
            <Link className="btn btn-primary" target="_blank" rel="noopener" to={`/admin/exams/${exam.id}/versions/${block.draftVersionId}`}>
              {t("answerEdit.openOtherDraft")}
            </Link>
          )}
        </Modal.Footer>
      </Modal>
    </MediaUrls>
  );
}

/** Nói rõ việc sẽ xảy ra trước khi lưu (AC-225). */
function PlanSummary({ plan, version }: { plan: SavePlan; version: number }) {
  const { t } = useTranslation();
  const corrected = plan.keys.filter((k) => k.body).length;
  const voided = plan.keys.filter((k) => k.void).length;
  return (
    <ul className="mb-0 ps-3">
      {plan.keys.length > 0 && <li>{t("answerEdit.willRegrade", { corrected, voided, version })}</li>}
      {plan.texts.length > 0 && (
        <>
          <li>{t("answerEdit.willDraft", { count: plan.texts.length, version })}</li>
          <li>{t("answerEdit.retakeWarningDraft")}</li>
          {plan.voidedOrders.length > 0 && <li>{t("answerEdit.voidedReturn", { orders: plan.voidedOrders.join(", ") })}</li>}
        </>
      )}
    </ul>
  );
}

/** Rời trang khi còn phần chưa lưu thì hỏi lại. Trả về tổng số câu đang sửa ở mọi phiên bản. */
function useUnsavedGuard(edits: Edits, questions: VersionQuestion[]): number {
  const { t } = useTranslation();
  const count = questions.filter((q) => isEdited(q, edits[q.id])).length;
  const dirty = count > 0;
  const blocker = useBlocker(({ currentLocation, nextLocation }) => dirty && currentLocation.pathname !== nextLocation.pathname);
  const message = t("answerEdit.leaveConfirm", { count });
  const asked = useRef(false);
  useEffect(() => {
    if (blocker.state !== "blocked") {
      asked.current = false;
      return;
    }
    if (asked.current) return;
    asked.current = true;
    if (window.confirm(message)) blocker.proceed();
    else blocker.reset();
  }, [blocker, message]);
  useEffect(() => {
    if (!dirty) return;
    const warn = (e: BeforeUnloadEvent) => e.preventDefault();
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [dirty]);
  return count;
}

const QuestionEditor = memo(function QuestionEditor({
  question: q,
  edit,
  canKey,
  canText,
  error,
  onEdit,
}: {
  question: VersionQuestion;
  edit: QuestionEdit | undefined;
  canKey: boolean;
  canText: boolean;
  error: EditErrorKey | undefined;
  onEdit: (id: string, patch: QuestionEdit) => void;
}) {
  const { t } = useTranslation();
  const voiding = isVoiding(q, edit);
  const voided = q.isVoided || voiding;
  const content = edit?.content ?? q.content;
  const classic = isClassic(q);
  return (
    <article id={`edit-q-${q.id}`} className={`ed-q ${voided ? "cancel" : ""} ${error ? "has-error" : ""}`} aria-label={t("resultMatrix.question", { order: q.order })}>
      <div className="ed-hd">
        <b>{t("resultMatrix.question", { order: q.order })}</b>
        <Badge bg="light" text="dark">{t(`enums.questionType.${q.questionType}`)}</Badge>
        {isEdited(q, edit) && <Badge bg="warning" text="dark">{t("answerEdit.changed")}</Badge>}
        {voided && <Badge bg="danger">{t(voiding ? "answerEdit.voiding" : "answerEdit.voided")}</Badge>}
        {!q.isVoided && canKey && (
          <Button size="sm" className="ms-auto py-0" variant={voiding ? "outline-secondary" : "outline-danger"} onClick={() => onEdit(q.id, { void: !voiding })}>
            {t(voiding ? "answerEdit.undoVoid" : "answerEdit.void")}
          </Button>
        )}
      </div>
      <Form.Control as="textarea" className="ed-text" rows={Math.min(8, Math.max(2, content.split("\n").length))} disabled={!canText} value={content}
        aria-label={t("answerEdit.contentLabel", { order: q.order })} onChange={(e) => onEdit(q.id, { content: e.target.value })} />
      <Preview content={content} format={q.contentFormat} />
      <AnswerKeyFields
        question={q}
        value={edit?.key ?? initialKey(q)}
        disabled={!canKey || q.isVoided}
        onChange={(key) => onEdit(q.id, { key })}
        renderOption={
          classic
            ? undefined
            : (o) => {
                const text = edit?.options?.[o.optionCode] ?? o.content;
                return (
                  <>
                    <Form.Control as="textarea" size="sm" rows={Math.min(5, text.split("\n").length)} disabled={!canText} value={text}
                      aria-label={t("answerEdit.optionLabel", { order: q.order, code: o.optionCode })}
                      onChange={(e) => onEdit(q.id, { options: { ...edit?.options, [o.optionCode]: e.target.value } })} />
                    <Preview content={text} format={q.contentFormat} />
                  </>
                );
              }
        }
      />
      {error && <div className="small text-danger mt-1" role="alert">{t(`answerEdit.errors.${error}`)}</div>}
    </article>
  );
});

/** Công thức, ảnh, bảng, chữ đậm: ô nhập chỉ hiện mã nguồn nên hiện thêm bản vẽ bên dưới. */
function Preview({ content, format }: { content: string; format: ContentFormat }) {
  if (format !== "MARKDOWN" || !/\$|!\[|\*\*|^\s*\|/m.test(content)) return null;
  return (
    <div className="ed-preview">
      <MarkdownView content={content} format={format} />
    </div>
  );
}
