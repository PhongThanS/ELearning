import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Badge, Button, ButtonGroup, Card, Col, Dropdown, Form, Modal, Row, Spinner, Table } from "react-bootstrap";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useSearchParams } from "react-router";
import { attendanceApi } from "../../services/api";
import { DailyReportModal } from "./DailyReportModal";
import { AttendanceReportModal } from "./AttendanceReportModal";
import { MonthlyReportDialog } from "./MonthlyReportDialog";
import { ZaloBroadcastModal } from "./ZaloBroadcastModal";
import { ZaloPerParentModal } from "./ZaloPerParentModal";
import { Features } from "../../constants/features";
import { useTranslation } from "react-i18next";
import type { AttendanceEntry, AttendanceSession, AttendanceStudent, StudentContact } from "../../types/api";
import { Permissions } from "../../constants/permissions";
import { useAuth } from "../auth/useAuth";
import { useToast } from "../../components/common/toast";
import { AutoGrowTextarea } from "../../components/common/AutoGrowTextarea";
import { ConfirmDialog, Empty, ErrorAlert, Loading } from "../../components/common/Feedback";
import { PageHeader } from "../../components/common/DataTable";
import { normalizeVietnamese } from "../../components/common/SearchableSelect";
import { formatDateOnly } from "../../utils/format";
import {
  buildZaloReport,
  computeStats,
  formatScoreValue,
  homeworkSummary,
  matchesFilter,
  parseScore,
  phoneDigits,
  scoreVariant,
  statusOptions,
  stepScore,
  studentComment,
  vnDate,
  type AttendanceFilter,
  LEVELS,
} from "./attendanceLogic";
import "./attendance.css";

const AUTOSAVE_DELAY_MS = 800;

/** Sao chép văn bản (báo cáo Zalo). */
function useCopy() {
  const toast = useToast();
  return async (text: string, done: string) => {
    try {
      await navigator.clipboard.writeText(text);
      toast.success(done);
    } catch {
      toast.info("Trình duyệt chặn sao chép tự động — hãy bôi đen và nhấn Ctrl+C.");
    }
  };
}

function ContactLinks({ phone }: { phone: string | null }) {
  const digits = phoneDigits(phone);
  if (!digits) {
    return null;
  }
  return (
    <>
      <a href={`tel:${digits}`} className="ms-2 text-success" title={`Gọi ${phone}`} aria-label={`Gọi ${phone}`}>
        <i className="bi bi-telephone-fill" />
      </a>
      <a href={`https://zalo.me/${digits}`} target="_blank" rel="noreferrer" className="ms-2 text-primary" title="Nhắn Zalo">
        <i className="bi bi-chat-dots-fill" />
      </a>
    </>
  );
}

/** Trang điểm danh + BTVN của giáo viên (D-31, docs/06-frontend.md mục 4.9). */
export function AttendancePage() {
  const [params, setParams] = useSearchParams();
  const today = vnDate();
  const date = params.get("date") && params.get("date")! <= today ? params.get("date")! : today;
  const classes = useQuery({ queryKey: ["attendance-classes"], queryFn: attendanceApi.classes, staleTime: 60_000 });
  const classId = params.get("class") ?? classes.data?.[0]?.id ?? null;

  const session = useQuery({
    queryKey: ["attendance-session", classId, date],
    queryFn: () => attendanceApi.session(classId!, date),
    enabled: classId !== null,
    // Dữ liệu đang sửa nằm ở trình soạn; không tải lại ngầm để khỏi ghi đè thao tác của giáo viên
    staleTime: Infinity,
    gcTime: 0,
    refetchOnWindowFocus: false,
  });

  const go = (next: { class?: string; date?: string }) => {
    const merged = new URLSearchParams(params);
    if (next.class) merged.set("class", next.class);
    if (next.date) merged.set("date", next.date);
    setParams(merged, { replace: true });
  };

  if (classes.isLoading) {
    return <Loading />;
  }
  if (classes.error) {
    return <ErrorAlert error={classes.error} onRetry={() => void classes.refetch()} />;
  }
  if (!classes.data?.length) {
    return (
      <>
        <PageHeader title="Điểm danh & BTVN" />
        <Empty text="Bạn chưa chủ nhiệm lớp nào đang hoạt động. Liên hệ quản trị viên để được phân công giáo viên chủ nhiệm." />
      </>
    );
  }

  return (
    <>
      <h1 className="visually-hidden">Điểm danh &amp; BTVN</h1>
      <div className="att-pick">
        <span className="att-lbl">Lớp</span>
        <div className="cls" role="group" aria-label="Chọn lớp">
          {classes.data.map((c) => (
            <Button
              key={c.id}
              size="sm"
              variant={c.id === classId ? "dark" : "light"}
              aria-pressed={c.id === classId}
              title={[c.schoolYear, `${c.studentCount} HS`, c.homeroomTeacherName && `GVCN: ${c.homeroomTeacherName}`].filter(Boolean).join(" · ")}
              onClick={() => go({ class: c.id })}
            >
              {c.name}
            </Button>
          ))}
        </div>
        <span className="att-sep" />
        <label className="att-lbl" htmlFor="attendance-date">
          Ngày học
        </label>
        <div className="dt">
          <Button size="sm" variant="outline-secondary" onClick={() => go({ date: vnDate(-1, date) })} aria-label="Ngày trước">
            <i className="bi bi-chevron-left" />
          </Button>
          <Form.Control id="attendance-date" type="date" size="sm" value={date} max={today} onChange={(e) => e.target.value && go({ date: e.target.value })} />
          <Button size="sm" variant="outline-secondary" disabled={date >= today} onClick={() => go({ date: vnDate(1, date) })} aria-label="Ngày sau">
            <i className="bi bi-chevron-right" />
          </Button>
          {date !== today && (
            <Button size="sm" variant="link" onClick={() => go({ date: today })}>
              Hôm nay
            </Button>
          )}
        </div>
      </div>

      {session.isLoading && <Loading />}
      {session.error && <ErrorAlert error={session.error} onRetry={() => void session.refetch()} />}
      {session.data && classId && <SessionEditor key={`${classId}|${date}|${session.dataUpdatedAt}`} classId={classId} date={date} initial={session.data} />}
    </>
  );
}

type SaveState = { kind: "idle" } | { kind: "pending" } | { kind: "saving" } | { kind: "saved"; at: string } | { kind: "error" };

type SortMode = "order" | "scoreDesc" | "group";

const WEEKDAYS = ["Chủ Nhật", "Thứ Hai", "Thứ Ba", "Thứ Tư", "Thứ Năm", "Thứ Sáu", "Thứ Bảy"];

const savedTimeFormatter = new Intl.DateTimeFormat("vi-VN", { timeZone: "Asia/Ho_Chi_Minh", hour: "2-digit", minute: "2-digit", hour12: false });

/** "Thứ Ba, 01/12/2026" từ ngày yyyy-MM-dd. */
function vnLongDate(iso: string): string {
  const d = new Date(`${iso}T00:00:00Z`);
  return `${WEEKDAYS[d.getUTCDay()]}, ${formatDateOnly(iso)}`;
}

function SessionEditor({ classId, date, initial }: { classId: string; date: string; initial: AttendanceSession }) {
  const toast = useToast();
  const { t } = useTranslation();
  const copy = useCopy();
  const queryClient = useQueryClient();
  const { hasPermission } = useAuth();

  const toEntries = (s: AttendanceSession) =>
    Object.fromEntries(
      s.students.map((st) => [
        st.studentId,
        { status: st.status, homeworkStatus: st.homeworkStatus, homeworkScore: st.homeworkScore, assessmentScore: st.assessmentScore ?? null, note: st.note, level: st.level ?? null },
      ]),
    ) as Record<string, AttendanceEntry>;

  const [students, setStudents] = useState<AttendanceStudent[]>(initial.students);
  const [rows, setRows] = useState<Record<string, AttendanceEntry>>(() => toEntries(initial));
  const [notes, setNotes] = useState({
    topic: initial.topic ?? "",
    nextHomework: initial.nextHomework ?? "",
    deadline: initial.homeworkDeadline ?? "",
    parentNote: initial.parentNote ?? "",
    levelComments: LEVELS.map((_, i) => initial.levelComments?.[i] ?? ""),
  });
  const [saveState, setSaveState] = useState<SaveState>(initial.updatedAt ? { kind: "saved", at: initial.updatedAt } : { kind: "idle" });
  const [scoreDrafts, setScoreDrafts] = useState<Record<string, string>>({});
  const [assessmentDrafts, setAssessmentDrafts] = useState<Record<string, string>>({});
  const [search, setSearch] = useState("");
  const [filter, setFilter] = useState<AttendanceFilter>("ALL");
  const [sort, setSort] = useState<SortMode>("order");
  const [showZalo, setShowZalo] = useState(false);
  const [showPerParent, setShowPerParent] = useState(false);
  const [showAutoZalo, setShowAutoZalo] = useState(false);
  const [showReport, setShowReport] = useState(false);
  const [showAttendanceReport, setShowAttendanceReport] = useState(false);
  const [showShortcuts, setShowShortcuts] = useState(false);
  // Hạn nộp và Chú ý (D-51) nằm trong phần mở thêm, tự mở khi buổi đang có dữ liệu
  const [showExtra, setShowExtra] = useState(Boolean(initial.homeworkDeadline?.trim() || initial.parentNote?.trim()));
  const [confirmReset, setConfirmReset] = useState(false);
  const [resetting, setResetting] = useState(false);
  const [exporting, setExporting] = useState(false);
  const [contactFor, setContactFor] = useState<AttendanceStudent | null>(null);
  const [historyFor, setHistoryFor] = useState<AttendanceStudent | null>(null);
  const searchRef = useRef<HTMLInputElement>(null);

  // ----- Tự động lưu: gom thay đổi, gửi sau 0,8 giây; khi rời buổi (đổi lớp / ngày) gửi ngay -----
  const rowsRef = useRef(rows);
  const notesRef = useRef(notes);
  const pending = useRef({ ids: new Set<string>(), notes: false });
  const timer = useRef<number | undefined>(undefined);
  const saving = useRef(false);
  const again = useRef(false);
  // useToast trả object mới mỗi lần render → giữ qua ref để flush ổn định (cleanup chỉ chạy khi rời buổi)
  const toastRef = useRef(toast);
  useEffect(() => {
    toastRef.current = toast;
  });

  const flush = useCallback(async () => {
    window.clearTimeout(timer.current);
    if (saving.current) {
      again.current = true;
      return;
    }
    const { ids, notes: notesChanged } = pending.current;
    if (ids.size === 0 && !notesChanged) {
      return;
    }
    pending.current = { ids: new Set(), notes: false };
    saving.current = true;
    setSaveState({ kind: "saving" });
    try {
      const result = await attendanceApi.save(classId, date, {
        topic: notesRef.current.topic.trim() || null,
        homeworkDeadline: notesRef.current.deadline.trim() || null,
        parentNote: notesRef.current.parentNote.trim() || null,
        nextHomework: notesRef.current.nextHomework.trim() || null,
        records: [...ids].map((id) => ({ studentId: id, ...rowsRef.current[id]! })),
        levelComments: notesRef.current.levelComments.map((c) => c.trim() || null),
      });
      setSaveState({ kind: "saved", at: result.updatedAt });
      void queryClient.invalidateQueries({ queryKey: ["attendance-history"] });
      void queryClient.invalidateQueries({ queryKey: ["gradebook", classId] });
    } catch (error) {
      ids.forEach((id) => pending.current.ids.add(id));
      pending.current.notes ||= notesChanged;
      setSaveState({ kind: "error" });
      toastRef.current.error(error);
    } finally {
      saving.current = false;
      if (again.current) {
        again.current = false;
        void flush();
      }
    }
  }, [classId, date, queryClient]);

  const schedule = useCallback(() => {
    setSaveState({ kind: "pending" });
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => void flush(), AUTOSAVE_DELAY_MS);
  }, [flush]);

  useEffect(() => {
    const warn = (e: BeforeUnloadEvent) => {
      if (pending.current.ids.size > 0 || pending.current.notes || saving.current) {
        e.preventDefault();
      }
    };
    window.addEventListener("beforeunload", warn);
    return () => {
      window.removeEventListener("beforeunload", warn);
      void flush();
    };
  }, [flush]);

  const update = useCallback(
    (changes: Record<string, Partial<AttendanceEntry>>) => {
      const next = { ...rowsRef.current };
      for (const [id, patch] of Object.entries(changes)) {
        next[id] = { ...next[id]!, ...patch };
        pending.current.ids.add(id);
      }
      rowsRef.current = next;
      setRows(next);
      schedule();
    },
    [schedule],
  );

  const updateNotes = (patch: Partial<typeof notes>) => {
    const next = { ...notesRef.current, ...patch };
    notesRef.current = next;
    setNotes(next);
    pending.current.notes = true;
    schedule();
  };

  // Phím "/" để tìm học sinh
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      const target = e.target as HTMLElement;
      if (e.key === "/" && !["INPUT", "TEXTAREA", "SELECT"].includes(target.tagName)) {
        e.preventDefault();
        searchRef.current?.focus();
      }
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, []);

  const entries = students.map((s) => rows[s.studentId]!);
  const levelCounts = LEVELS.map((l) => students.filter((s) => s.inClass && rows[s.studentId]!.level === l).length);
  // Buổi mới (D-77): học sinh đã chọn nhóm vẫn có nhận xét riêng. Server quyết định, ở đây chỉ đọc cờ.
  const combines = initial.combinesComments;
  const stats = computeStats(entries);
  const homework = homeworkSummary(entries);
  const order = useMemo(() => new Map(students.map((s, i) => [s.studentId, i + 1])), [students]);

  const visible = useMemo(() => {
    const keyword = normalizeVietnamese(search);
    const list = students.filter(
      (s) =>
        matchesFilter(rows[s.studentId]!, filter) &&
        (!keyword || normalizeVietnamese(`${s.fullName} ${s.userName} ${s.parentName ?? ""} ${s.parentPhone ?? ""}`).includes(keyword)),
    );
    if (sort === "group") {
      // Cùng phân loại đứng cạnh nhau (D-47); trong một loại giữ thứ tự STT
      const rank = (id: string) => rows[id]!.level ?? LEVELS.length + 1;
      list.sort((a, b) => rank(a.studentId) - rank(b.studentId));
    } else if (sort === "scoreDesc") {
      list.sort((a, b) => {
        const sa = rows[a.studentId]!.homeworkScore;
        const sb = rows[b.studentId]!.homeworkScore;
        if (sa === null || sb === null) return sa === sb ? 0 : sa === null ? 1 : -1;
        return sb - sa;
      });
    }
    return list;
  }, [students, rows, filter, search, sort]);

  const setLevelComment = (level: number, value: string) =>
    updateNotes({ levelComments: notesRef.current.levelComments.map((c, j) => (j === level - 1 ? value : c)) });

  const setScore = (id: string, score: number | null) => {
    const current = rowsRef.current[id]!;
    // Nhập điểm khi chưa chọn mức BTVN → gợi ý mức theo điểm (giáo viên vẫn đổi được)
    const homeworkStatus =
      current.homeworkStatus ?? (score === null ? null : score >= 8.5 ? "EXCELLENT" : score >= 5 ? "DONE" : "PARTIAL");
    update({ [id]: { homeworkScore: score, homeworkStatus } });
  };

  const commitDraft = (id: string) => {
    const draft = scoreDrafts[id];
    if (draft === undefined) return;
    setScoreDrafts((drafts) => {
      const rest = { ...drafts };
      delete rest[id];
      return rest;
    });
    const score = parseScore(draft);
    if (score !== rowsRef.current[id]!.homeworkScore) {
      setScore(id, score);
    }
  };

  const onScoreKey = (e: React.KeyboardEvent<HTMLInputElement>, id: string) => {
    if (e.key !== "Enter" && e.key !== "ArrowDown" && e.key !== "ArrowUp") return;
    e.preventDefault();
    commitDraft(id);
    const inputs = Array.from(document.querySelectorAll<HTMLInputElement>("input[data-score-input]"));
    const index = inputs.findIndex((el) => el.dataset.scoreInput === id);
    const target = inputs[e.key === "ArrowUp" ? index - 1 : index + 1];
    target?.focus();
    target?.select();
  };

  // Điểm KTĐG: nhập tay giống điểm BTVN, không gợi ý mức BTVN
  const setAssessment = (id: string, score: number | null) => update({ [id]: { assessmentScore: score } });

  const commitAssessmentDraft = (id: string) => {
    const draft = assessmentDrafts[id];
    if (draft === undefined) return;
    setAssessmentDrafts((drafts) => {
      const rest = { ...drafts };
      delete rest[id];
      return rest;
    });
    const score = parseScore(draft);
    if (score !== (rowsRef.current[id]!.assessmentScore ?? null)) {
      setAssessment(id, score);
    }
  };

  const onAssessmentKey = (e: React.KeyboardEvent<HTMLInputElement>, id: string) => {
    if (e.key !== "Enter" && e.key !== "ArrowDown" && e.key !== "ArrowUp") return;
    e.preventDefault();
    commitAssessmentDraft(id);
    const inputs = Array.from(document.querySelectorAll<HTMLInputElement>("input[data-assessment-input]"));
    const index = inputs.findIndex((el) => el.dataset.assessmentInput === id);
    const target = inputs[e.key === "ArrowUp" ? index - 1 : index + 1];
    target?.focus();
    target?.select();
  };

  const markAll = (field: "status" | "homeworkStatus") => {
    const changes: Record<string, Partial<AttendanceEntry>> = {};
    for (const s of students) {
      if (s.inClass && rowsRef.current[s.studentId]![field] === null) {
        changes[s.studentId] = field === "status" ? { status: "PRESENT" } : { homeworkStatus: "DONE" };
      }
    }
    if (Object.keys(changes).length === 0) {
      toast.info(field === "status" ? "Mọi học sinh đã được điểm danh." : "Mọi học sinh đã có mức BTVN.");
      return;
    }
    update(changes);
    toast.success(
      field === "status"
        ? `Đã đánh dấu có mặt ${Object.keys(changes).length} học sinh chưa điểm danh.`
        : `Đã đánh dấu Đạt BTVN ${Object.keys(changes).length} học sinh chưa chấm.`,
    );
  };

  const reset = async () => {
    setResetting(true);
    try {
      window.clearTimeout(timer.current);
      pending.current = { ids: new Set(), notes: false };
      const fresh = await attendanceApi.reset(classId, date);
      rowsRef.current = toEntries(fresh);
      notesRef.current = { topic: "", nextHomework: "", deadline: "", parentNote: "", levelComments: LEVELS.map(() => "") };
      setRows(rowsRef.current);
      setNotes(notesRef.current);
      setStudents(fresh.students);
      setScoreDrafts({});
      setSaveState(fresh.updatedAt ? { kind: "saved", at: fresh.updatedAt } : { kind: "idle" });
      toast.success("Đã làm mới buổi học: mọi học sinh về chưa điểm danh.");
      setConfirmReset(false);
    } catch (error) {
      toast.error(error);
    } finally {
      setResetting(false);
    }
  };

  const exportExcel = async () => {
    setExporting(true);
    try {
      await flush();
      await attendanceApi.export(classId, date);
    } catch (error) {
      toast.error(error);
    } finally {
      setExporting(false);
    }
  };

  const statCards: { filter: AttendanceFilter; label: string; value: string; sub: string; color: string }[] = [
    {
      filter: "ALL",
      label: "Sĩ số",
      value: `${stats.attended}/${stats.total}`,
      sub: stats.online > 0 ? `Trực tiếp: ${stats.present + stats.late} • Online: ${stats.online}` : "Tham gia buổi học",
      color: "#334155",
    },
    { filter: "LATE", label: "Đi muộn", value: String(stats.late), sub: "Học sinh vào muộn", color: "#d97706" },
    { filter: "EXCUSED", label: "Vắng có phép", value: String(stats.excused), sub: "Phụ huynh đã xin phép", color: "#0284c7" },
    { filter: "UNEXCUSED", label: "Vắng không phép", value: String(stats.unexcused), sub: "Cần liên hệ phụ huynh", color: "#e11d48" },
  ];

  const filterPills: { value: AttendanceFilter; label: string }[] = [
    { value: "ALL", label: `Tất cả (${stats.total})` },
    { value: "UNMARKED", label: `Chưa điểm danh (${stats.unmarked})` },
    ...statusOptions.map((o) => ({
      value: o.value as AttendanceFilter,
      label: `${o.label} (${entries.filter((e) => e.status === o.value).length})`,
    })),
    { value: "HW_ISSUE", label: "BTVN cần lưu ý" },
  ];

  return (
    <>
      {/* KHỐI 1: tiêu đề buổi, ba nút chính, thống kê, nội dung buổi học */}
      <Card className="mb-3 att-card">
        <Card.Body>
          <div className="d-flex flex-wrap gap-2 align-items-center justify-content-between">
            <div className="d-flex flex-wrap align-items-center gap-2">
              <h2 className="h5 fw-bold mb-0">{initial.classroomName}</h2>
              <span className="text-secondary">•</span>
              <span className="fw-semibold text-secondary">{vnLongDate(date)}</span>
              <SaveIndicator state={saveState} onRetry={() => void flush()} />
            </div>
            <div className="d-flex flex-wrap gap-2">
              <Link to={`/admin/live/${initial.classroomId}`} className="btn btn-sm btn-primary fw-bold">
                <i className="bi bi-camera-video me-1" aria-hidden="true" />
                {t("liveRoom.name")}
              </Link>
              <Button size="sm" variant="outline-success" className="fw-bold" onClick={() => setShowAttendanceReport(true)}>
                <i className="bi bi-pin-angle me-1" aria-hidden="true" />
                Báo cáo điểm danh
              </Button>
              <Button size="sm" variant="outline-primary" className="fw-bold" onClick={() => setShowReport(true)}>
                <i className="bi bi-file-earmark-image me-1" aria-hidden="true" />
                Báo cáo học tập (Gộp nhóm)
              </Button>
              <Button size="sm" variant="outline-danger" onClick={() => setConfirmReset(true)}>
                <i className="bi bi-arrow-counterclockwise me-1" aria-hidden="true" />
                Làm mới ngày này
              </Button>
              <Dropdown align="end">
                <Dropdown.Toggle size="sm" variant="outline-secondary" id="attendance-more">
                  {exporting && <Spinner size="sm" className="me-1" />}
                  {t("attendancePage.moreActions")}
                </Dropdown.Toggle>
                <Dropdown.Menu>
                  <Dropdown.Item as="button" type="button" onClick={() => markAll("status")}>
                    <i className="bi bi-check2-all me-2" aria-hidden="true" />
                    Tất cả có mặt
                  </Dropdown.Item>
                  <Dropdown.Item as="button" type="button" onClick={() => markAll("homeworkStatus")}>
                    <i className="bi bi-journal-check me-2" aria-hidden="true" />
                    100% Đạt BTVN
                  </Dropdown.Item>
                  <Dropdown.Divider />
                  <Dropdown.Item as="button" type="button" onClick={() => setShowZalo(true)}>
                    <i className="bi bi-send me-2" aria-hidden="true" />
                    Báo cáo Zalo PH
                  </Dropdown.Item>
                  {Features.zaloPerParent && (
                    <Dropdown.Item as="button" type="button" onClick={() => setShowPerParent(true)} title="Nhắn riêng từng phụ huynh qua Zalo (miễn phí)">
                      <i className="bi bi-chat-dots me-2" aria-hidden="true" />
                      Nhắn từng PH
                    </Dropdown.Item>
                  )}
                  {hasPermission(Permissions.ZaloSend) && (
                    <Dropdown.Item
                      as="button"
                      type="button"
                      // Chờ lưu xong để tin gửi đi dùng đúng điểm danh, điểm và nội dung buổi học vừa nhập
                      disabled={saveState.kind === "pending" || saveState.kind === "saving" || saveState.kind === "error"}
                      onClick={() => void flush().then(() => setShowAutoZalo(true))}
                    >
                      <i className="bi bi-send-check me-2" aria-hidden="true" />
                      {t("zalo.open")}
                    </Dropdown.Item>
                  )}
                  <Dropdown.Divider />
                  <Dropdown.Item as="button" type="button" disabled={exporting} onClick={() => void exportExcel()}>
                    <i className="bi bi-file-earmark-excel me-2" aria-hidden="true" />
                    Xuất Excel
                  </Dropdown.Item>
                  {hasPermission(Permissions.ClassManage) && (
                    <Dropdown.Item as={Link} to={`/admin/classes/${classId}`}>
                      <i className="bi bi-person-plus me-2" aria-hidden="true" />
                      Thêm học sinh
                    </Dropdown.Item>
                  )}
                  <Dropdown.Item as="button" type="button" onClick={() => setShowShortcuts(true)}>
                    <i className="bi bi-keyboard me-2" aria-hidden="true" />
                    Phím tắt
                  </Dropdown.Item>
                </Dropdown.Menu>
              </Dropdown>
            </div>
          </div>

          {/* Thống kê một thanh chia 4 (bấm để lọc) */}
          <div className="att-stats mt-3">
            {statCards.map((c) => (
              <button key={c.filter} type="button" className={`att-stat ${filter === c.filter ? "on" : ""}`} aria-pressed={filter === c.filter} onClick={() => setFilter(c.filter)}>
                <span className="l">{c.label}</span>
                <span className="v" style={{ color: c.color }}>
                  {c.value}
                </span>
                <span className="s">{c.sub}</span>
              </button>
            ))}
          </div>

          {/* Thông tin buổi học (lưu tự động) */}
          <Row className="g-2 mt-2">
            <Col md={6}>
              <Form.Group controlId="attendance-topic">
                <Form.Label className="small fw-bold mb-1">Nội dung buổi học</Form.Label>
                <Form.Control
                  size="sm"
                  value={notes.topic}
                  maxLength={500}
                  placeholder="VD: Khảo sát hàm số & cực trị"
                  onChange={(e) => updateNotes({ topic: e.target.value })}
                />
              </Form.Group>
            </Col>
            <Col md={6}>
              <Form.Group controlId="attendance-next-homework">
                <Form.Label className="small fw-bold mb-1">BTVN</Form.Label>
                <Form.Control
                  size="sm"
                  value={notes.nextHomework}
                  maxLength={1000}
                  placeholder="VD: Hoàn thành phiếu bài tập số 05"
                  onChange={(e) => updateNotes({ nextHomework: e.target.value })}
                />
              </Form.Group>
            </Col>
            {showExtra && (
              <>
                <Col md={6}>
                  <Form.Group controlId="attendance-deadline">
                    <Form.Label className="small fw-bold mb-1">Hạn nộp BTVN</Form.Label>
                    <Form.Control
                      size="sm"
                      value={notes.deadline}
                      maxLength={200}
                      placeholder="VD: 18h30 Thứ 7 tuần sau"
                      onChange={(e) => updateNotes({ deadline: e.target.value })}
                    />
                  </Form.Group>
                </Col>
                <Col md={6}>
                  <Form.Group controlId="attendance-parent-note">
                    <Form.Label className="small fw-bold mb-1">Chú ý gửi phụ huynh</Form.Label>
                    <Form.Control
                      size="sm"
                      value={notes.parentNote}
                      maxLength={1000}
                      placeholder="Ghi chú chung cho phụ huynh (nếu có)"
                      onChange={(e) => updateNotes({ parentNote: e.target.value })}
                    />
                  </Form.Group>
                </Col>
              </>
            )}
          </Row>
          <Button size="sm" variant="link" className="p-0 mt-2" aria-expanded={showExtra} onClick={() => setShowExtra((v) => !v)}>
            <i className={`bi ${showExtra ? "bi-chevron-up" : "bi-plus-lg"} me-1`} aria-hidden="true" />
            {t(showExtra ? "attendancePage.hideExtra" : "attendancePage.showExtra")}
          </Button>
        </Card.Body>
      </Card>

      {/* KHỐI 2: bảng điểm danh, BTVN & phân loại */}
      <Card className="data-card mb-3 overflow-hidden">
        <Card.Header className="data-card-header d-flex flex-wrap gap-2 align-items-center">
          <Form.Control
            ref={searchRef}
            size="sm"
            type="search"
            placeholder="Tìm học sinh, phụ huynh, SĐT… (phím /)"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            style={{ maxWidth: 300 }}
            aria-label="Tìm học sinh"
          />
          <div className="d-flex flex-wrap gap-1">
            {filterPills.map((p) => (
              <Button
                key={p.value}
                size="sm"
                className="filter-pill"
                variant={filter === p.value ? "dark" : "outline-secondary"}
                onClick={() => setFilter(p.value)}
              >
                {p.label}
              </Button>
            ))}
          </div>
          <Form.Select size="sm" value={sort} onChange={(e) => setSort(e.target.value as SortMode)} style={{ width: "auto" }} className="ms-auto" aria-label="Sắp xếp">
            <option value="order">Theo STT</option>
            <option value="scoreDesc">Điểm cao → thấp</option>
            <option value="group">Theo phân loại nhóm</option>
          </Form.Select>
        </Card.Header>
        <Card.Body className="py-2 small border-bottom d-flex flex-wrap gap-2 align-items-center justify-content-between">
          <div className="d-flex flex-wrap gap-2 align-items-center">
            <span className="fw-bold">BTVN:</span>
            <Badge pill bg={scoreVariant(homework.average)}>
              TB lớp {homework.average === null ? "—" : formatScoreValue(homework.average)}
            </Badge>
            <Badge pill bg="success-subtle" text="success-emphasis">Xuất sắc {homework.excellent}</Badge>
            <Badge pill bg="primary-subtle" text="primary-emphasis">Đạt {homework.done}</Badge>
            <Badge pill bg="warning-subtle" text="warning-emphasis">Thiếu {homework.partial + homework.missing}</Badge>
            <Badge pill bg="secondary-subtle" text="secondary-emphasis">Chưa chấm {homework.unrated}</Badge>
          </div>
          <div className="d-flex flex-wrap gap-1">
            {LEVELS.map((l) => (
              <Badge key={l} pill bg="light" text="dark" className="border">
                Nhóm {l}: {levelCounts[l - 1]}
              </Badge>
            ))}
          </div>
        </Card.Body>

        {visible.length === 0 ? (
          <Card.Body>
            <Empty text={students.length === 0 ? "Lớp chưa có học sinh." : "Không có học sinh khớp bộ lọc."} />
          </Card.Body>
        ) : (
          <Table responsive hover className="mb-0 align-middle attendance-table">
            <thead className="table-light">
              <tr className="small text-uppercase text-secondary">
                <th className="text-center" style={{ width: 48 }}>
                  STT
                </th>
                <th style={{ width: 260, minWidth: 224 }}>Học sinh</th>
                <th style={{ width: 175 }}>Điểm danh</th>
                <th style={{ width: 150 }}>Điểm KTĐG</th>
                <th style={{ width: 130 }}>Điểm BTVN</th>
                <th className="text-center" style={{ width: 104, minWidth: 104 }}>Phân loại</th>
                <th className="text-center" style={{ width: 110 }} title="Đưa học sinh vào danh sách Cần chú ý ở trang Tổng quan">
                  Cần chú ý
                </th>
                {/* Nhận xét chiếm phần còn lại của bảng */}
                <th className="attendance-col-note" style={{ minWidth: 320 }}>Nhận xét</th>
              </tr>
            </thead>
            <tbody>
              {visible.map((s) => {
                const r = rows[s.studentId]!;
                const draft = scoreDrafts[s.studentId];
                const assessmentDraft = assessmentDrafts[s.studentId];
                const assessment = r.assessmentScore ?? null;
                return (
                  <tr key={s.studentId}>
                    <td className="text-center text-secondary fw-semibold attendance-order">{order.get(s.studentId)}</td>
                    <td>
                      <div className="fw-bold">
                        <button type="button" className="btn btn-link p-0 text-start fw-bold text-body text-decoration-none" onClick={() => setHistoryFor(s)}>
                          {s.fullName}
                        </button>
                        {!s.inClass && (
                          <Badge bg="secondary" className="ms-2">
                            Đã rời lớp
                          </Badge>
                        )}
                      </div>
                      <div className="small text-secondary fst-italic">
                        {s.studentPhone && (
                          <>
                            HS: {s.studentPhone}
                            <ContactLinks phone={s.studentPhone} />
                            {" · "}
                          </>
                        )}
                        {s.parentName || s.parentPhone ? (
                          <>
                            PH: {s.parentName ?? "—"}
                            {s.parentPhone && <> · {s.parentPhone}</>}
                            <ContactLinks phone={s.parentPhone} />
                          </>
                        ) : (
                          <span>Chưa có liên hệ phụ huynh</span>
                        )}
                        {s.inClass && (
                          <Button variant="link" size="sm" className="p-0 ms-2 align-baseline" onClick={() => setContactFor(s)} title="Sửa họ tên, liên hệ học sinh và phụ huynh">
                            <i className="bi bi-pencil-square" />
                          </Button>
                        )}
                      </div>
                      <Button variant="link" size="sm" className="p-0 small fw-semibold" onClick={() => setHistoryFor(s)}>
                        <i className="bi bi-graph-up me-1" />
                        Điểm &amp; nhận xét theo tháng
                      </Button>
                    </td>
                    <td data-label="Điểm danh">
                      <Form.Select
                        size="sm"
                        value={r.status ?? ""}
                        aria-label={`Điểm danh ${s.fullName}`}
                        className={`attendance-status-select ${r.status ? `is-${r.status.toLowerCase()}` : "is-unmarked"}`}
                        onChange={(e) => update({ [s.studentId]: { status: (e.target.value || null) as AttendanceEntry["status"] } })}
                      >
                        <option value="">— Chưa điểm danh —</option>
                        {statusOptions.map((o) => (
                          <option key={o.value} value={o.value}>
                            {o.label}
                          </option>
                        ))}
                      </Form.Select>
                    </td>
                    <td data-label="Điểm KTĐG">
                      <div className="d-flex align-items-center justify-content-center gap-1">
                        <Button size="sm" variant="outline-secondary" aria-label="Giảm 0,5 điểm KTĐG" onClick={() => setAssessment(s.studentId, stepScore(assessment, -0.5))}>
                          −
                        </Button>
                        <Form.Control
                          size="sm"
                          inputMode="decimal"
                          className={`text-center fw-semibold border-${scoreVariant(assessment)}`}
                          style={{ width: 64 }}
                          data-assessment-input={s.studentId}
                          aria-label={`Điểm KTĐG ${s.fullName}`}
                          placeholder="—"
                          value={assessmentDraft ?? formatScoreValue(assessment)}
                          onChange={(e) => setAssessmentDrafts((d) => ({ ...d, [s.studentId]: e.target.value }))}
                          onBlur={() => commitAssessmentDraft(s.studentId)}
                          onKeyDown={(e: React.KeyboardEvent<HTMLInputElement>) => onAssessmentKey(e, s.studentId)}
                          onFocus={(e) => e.currentTarget.select()}
                        />
                        <Button size="sm" variant="outline-secondary" aria-label="Tăng 0,5 điểm KTĐG" onClick={() => setAssessment(s.studentId, stepScore(assessment, 0.5))}>
                          +
                        </Button>
                      </div>
                    </td>
                    <td data-label="Điểm BTVN">
                      <div className="d-flex align-items-center justify-content-center gap-1">
                        <Button size="sm" variant="outline-secondary" aria-label="Giảm 0,5 điểm" onClick={() => setScore(s.studentId, stepScore(r.homeworkScore, -0.5))}>
                          −
                        </Button>
                        <Form.Control
                          size="sm"
                          inputMode="decimal"
                          className={`text-center fw-semibold border-${scoreVariant(r.homeworkScore)}`}
                          style={{ width: 64 }}
                          data-score-input={s.studentId}
                          aria-label={`Điểm BTVN ${s.fullName}`}
                          placeholder="—"
                          value={draft ?? formatScoreValue(r.homeworkScore)}
                          onChange={(e) => setScoreDrafts((d) => ({ ...d, [s.studentId]: e.target.value }))}
                          onBlur={() => commitDraft(s.studentId)}
                          onKeyDown={(e: React.KeyboardEvent<HTMLInputElement>) => onScoreKey(e, s.studentId)}
                          onFocus={(e) => e.currentTarget.select()}
                        />
                        <Button size="sm" variant="outline-secondary" aria-label="Tăng 0,5 điểm" onClick={() => setScore(s.studentId, stepScore(r.homeworkScore, 0.5))}>
                          +
                        </Button>
                      </div>
                    </td>
                    <td className="text-center" data-label="Phân loại">
                      <Form.Select
                        size="sm"
                        value={r.level ?? ""}
                        aria-label={`Phân loại ${s.fullName}`}
                        title={r.level ? `Nhóm ${r.level}` : "Chưa phân loại"}
                        className="att-grp"
                        onChange={(e) => update({ [s.studentId]: { level: e.target.value ? Number(e.target.value) : null } })}
                      >
                        <option value="">—</option>
                        {LEVELS.map((l) => (
                          <option key={l} value={l}>
                            Nhóm {l}
                          </option>
                        ))}
                      </Form.Select>
                    </td>
                    <td className="text-center" data-label="Cần chú ý">
                      {s.inClass && <AttentionToggle classId={classId} student={s} />}
                    </td>
                    <td data-label="Nhận xét">
                      {r.level && !combines ? (
                        // Buổi cũ, đã chọn nhóm (D-55): dùng nhận xét chung của nhóm, không nhập nhận xét riêng
                        <AutoGrowTextarea
                          rows={2}
                          disabled
                          value={notes.levelComments[r.level - 1] ?? ""}
                          placeholder={`Dùng nhận xét chung của Nhóm ${r.level}`}
                          title={`Học sinh thuộc Nhóm ${r.level}: nhận xét lấy theo nhận xét chung của nhóm. Bỏ chọn nhóm để nhập nhận xét riêng.`}
                          aria-label={`Nhận xét ${s.fullName} (theo Nhóm ${r.level})`}
                        />
                      ) : (
                        <AutoGrowTextarea
                          rows={2}
                          maxLength={5000}
                          value={r.note ?? ""}
                          placeholder="Nhận xét…"
                          aria-label={`Nhận xét ${s.fullName}`}
                          onChange={(e) => update({ [s.studentId]: { note: e.target.value || null } })}
                        />
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </Table>
        )}
      </Card>

      {/* KHỐI 3: nhận xét chung từng nhóm */}
      <Card className="mb-3">
        <Card.Body>
          <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 pb-3 border-bottom">
            <div>
              <h3 className="h6 fw-bold mb-0">
                <span className="d-inline-block rounded-circle bg-primary me-2" style={{ width: 10, height: 10 }} />
                Nhận xét chung từng nhóm
              </h3>
              <div className="small text-secondary">
                Nội dung nhận xét chung tự động gắn vào cột nhận xét của từng nhóm khi bấm <strong>“Báo cáo học tập”</strong>.
              </div>
            </div>
            <Button size="sm" variant="primary" className="fw-bold" onClick={() => setShowReport(true)}>
              <i className="bi bi-file-earmark-image me-1" />
              Xem trước Báo cáo gộp nhóm
            </Button>
          </div>
          <Row xs={1} md={2} className="g-3 mt-0">
            {LEVELS.map((l) => {
              const members = students.filter((s) => s.inClass && rows[s.studentId]!.level === l);
              return (
                <Col key={l}>
                  <div className="rounded-3 border p-3 h-100 bg-body-tertiary">
                    <div className="d-flex align-items-center justify-content-between gap-2 mb-2">
                      <div className="d-flex align-items-center gap-2">
                        <Badge pill bg="primary-subtle" text="primary-emphasis" className="border">
                          Nhóm {l}
                        </Badge>
                        <span className="small fw-bold text-secondary">{members.length} học sinh</span>
                      </div>
                      {members.length > 0 && (
                        <span className="small text-secondary text-truncate" style={{ maxWidth: 200 }} title={members.map((m) => m.fullName).join(", ")}>
                          ({members.map((m) => m.fullName.split(" ").pop()).join(", ")})
                        </span>
                      )}
                    </div>
                    <AutoGrowTextarea
                      rows={2}
                      maxLength={5000}
                      value={notes.levelComments[l - 1] ?? ""}
                      placeholder={`Nhập nhận xét chung cho toàn bộ Nhóm ${l}…`}
                      aria-label={`Nhận xét chung Nhóm ${l}`}
                      onChange={(e) => setLevelComment(l, e.target.value)}
                    />
                  </div>
                </Col>
              );
            })}
          </Row>
        </Card.Body>
      </Card>

      <AttendanceReportModal
        show={showAttendanceReport}
        onHide={() => setShowAttendanceReport(false)}
        className={initial.classroomName}
        date={date}
        dateLabel={vnLongDate(date)}
        students={students
          .filter((s) => s.inClass)
          .map((s) => ({ order: order.get(s.studentId) ?? 0, fullName: s.fullName, status: rows[s.studentId]!.status }))}
      />

      <DailyReportModal
        show={showReport}
        onHide={() => setShowReport(false)}
        className={initial.classroomName}
        date={date}
        notes={notes}
        onNotes={updateNotes}
        students={students.map((s) => ({
          studentId: s.studentId,
          fullName: s.fullName,
          inClass: s.inClass,
          status: rows[s.studentId]!.status,
          homeworkScore: rows[s.studentId]!.homeworkScore,
          assessmentScore: rows[s.studentId]!.assessmentScore ?? null,
          // Nhận xét riêng của học sinh đã chọn nhóm chỉ in ở buổi mới (D-77); buổi cũ chỉ in nhận xét chung của nhóm
          groupComment: rows[s.studentId]!.level ? notes.levelComments[rows[s.studentId]!.level! - 1] || null : null,
          note: rows[s.studentId]!.level && !combines ? null : rows[s.studentId]!.note,
          level: rows[s.studentId]!.level ?? null,
        }))}
      />

      <ZaloReportModal
        show={showZalo}
        onHide={() => setShowZalo(false)}
        className={initial.classroomName}
        date={date}
        notes={notes}
        onNotes={updateNotes}
        // Tin chung cả lớp: mỗi học sinh một dòng nên hai phần nhận xét cách nhau bằng dấu cách
        students={students.map((s) => ({ ...rows[s.studentId]!, note: studentComment(rows[s.studentId]!, notes.levelComments, combines, " "), fullName: s.fullName }))}
        onCopy={(text) => void copy(text, "Đã sao chép tin nhắn Zalo.")}
      />

      <ZaloPerParentModal
        show={showPerParent}
        onHide={() => setShowPerParent(false)}
        classId={classId}
        context={{ className: initial.classroomName, date, topic: notes.topic, nextHomework: notes.nextHomework }}
        students={students.map((s) => ({ ...s, ...rows[s.studentId]!, note: studentComment(rows[s.studentId]!, notes.levelComments, combines) }))}
      />

      {hasPermission(Permissions.ZaloSend) && (
        <ZaloBroadcastModal
          show={showAutoZalo}
          onHide={() => setShowAutoZalo(false)}
          classId={classId}
          className={initial.classroomName}
          date={date}
        />
      )}

      <ContactModal
        student={contactFor}
        classId={classId}
        onHide={() => setContactFor(null)}
        onSaved={(c) =>
          setStudents((list) =>
            list.map((s) =>
              s.studentId === c.studentId
                ? { ...s, parentName: c.parentName, parentPhone: c.parentPhone, studentPhone: c.studentPhone, fullName: c.fullName || s.fullName }
                : s,
            ),
          )
        }
      />

      {historyFor && (
        <MonthlyReportDialog
          classId={classId}
          studentId={historyFor.studentId}
          initialMonth={date.slice(0, 7)}
          toolbar={<ContactLinks phone={historyFor.parentPhone} />}
          onHide={() => setHistoryFor(null)}
        />
      )}

      <ConfirmDialog
        show={confirmReset}
        title="Làm mới buổi học?"
        body="Mọi học sinh về trạng thái chưa điểm danh; điểm, BTVN, nhận xét, nội dung buổi học bị xóa. Thao tác được ghi nhật ký."
        confirmText="Làm mới"
        variant="danger"
        busy={resetting}
        onConfirm={() => void reset()}
        onCancel={() => setConfirmReset(false)}
      />

      <Modal show={showShortcuts} onHide={() => setShowShortcuts(false)} centered>
        <Modal.Header closeButton>
          <Modal.Title as="h2" className="h5">
            <i className="bi bi-keyboard me-2" />
            Mẹo & phím tắt
          </Modal.Title>
        </Modal.Header>
        <Modal.Body>
          <ul className="list-unstyled mb-0 d-grid gap-2">
            <li className="d-flex justify-content-between">
              Tìm nhanh học sinh <kbd>/</kbd>
            </li>
            <li className="d-flex justify-content-between">
              Chấm điểm liên tục (sang dòng dưới / trên)
              <span>
                <kbd>Enter</kbd> <kbd>↓</kbd> <kbd>↑</kbd>
              </span>
            </li>
            <li className="d-flex justify-content-between">
              Điểm nhận cả dấu phẩy, tối đa 2 chữ số thập phân <kbd>7,25</kbd>
            </li>
            <li className="d-flex justify-content-between">
              Lọc nhanh theo trạng thái <span className="text-secondary">bấm vào ô thống kê</span>
            </li>
            <li className="d-flex justify-content-between">
              Bỏ điểm danh <span className="text-secondary">bấm lại nút đang chọn</span>
            </li>
          </ul>
        </Modal.Body>
      </Modal>
    </>
  );
}

function SaveIndicator({ state, onRetry }: { state: SaveState; onRetry: () => void }) {
  const { t } = useTranslation();
  switch (state.kind) {
    case "pending":
    case "saving":
      return (
        <span className="small text-secondary">
          <Spinner size="sm" className="me-1" />
          Đang lưu…
        </span>
      );
    case "saved":
      return (
        <>
          <Badge bg="success-subtle" text="success-emphasis">
            {t("attendancePage.saved")}
          </Badge>
          <span className="small text-secondary">{t("attendancePage.autoSavedAt", { time: savedTimeFormatter.format(new Date(state.at)) })}</span>
        </>
      );
    case "error":
      return (
        <span className="small text-danger">
          <i className="bi bi-exclamation-triangle me-1" />
          Chưa lưu được
          <Button size="sm" variant="link" className="py-0" onClick={onRetry}>
            Thử lại
          </Button>
        </span>
      );
    default:
      return (
        <Badge bg="secondary-subtle" text="secondary-emphasis">
          Chưa có dữ liệu buổi này
        </Badge>
      );
  }
}

function ZaloReportModal({
  show,
  onHide,
  className,
  date,
  notes,
  onNotes,
  students,
  onCopy,
}: {
  show: boolean;
  onHide: () => void;
  className: string;
  date: string;
  notes: { topic: string; nextHomework: string; deadline: string; parentNote: string };
  onNotes: (patch: Partial<{ topic: string; nextHomework: string; deadline: string; parentNote: string }>) => void;
  students: Parameters<typeof buildZaloReport>[0];
  onCopy: (text: string) => void;
}) {
  const [style, setStyle] = useState<"detailed" | "compact">("detailed");
  const [includeScoreList, setIncludeScoreList] = useState(true);
  const [sortByScore, setSortByScore] = useState(true);
  const text = show
    ? buildZaloReport(students, { className, date, topic: notes.topic, nextHomework: notes.nextHomework, deadline: notes.deadline, parentNote: notes.parentNote, style, includeScoreList, sortByScore })
    : "";

  return (
    <Modal show={show} onHide={onHide} size="lg" centered scrollable>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          <i className="bi bi-send me-2" />
          Báo cáo buổi học gửi nhóm Zalo phụ huynh
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        <ButtonGroup size="sm" className="mb-3">
          <Button variant={style === "detailed" ? "primary" : "outline-primary"} onClick={() => setStyle("detailed")}>
            Chi tiết
          </Button>
          <Button variant={style === "compact" ? "primary" : "outline-primary"} onClick={() => setStyle("compact")}>
            Ngắn gọn
          </Button>
        </ButtonGroup>
        <Row className="g-2 mb-2">
          <Col md={6}>
            <Form.Control size="sm" placeholder="Nội dung buổi học" value={notes.topic} onChange={(e) => onNotes({ topic: e.target.value })} aria-label="Nội dung buổi học" />
          </Col>
          <Col md={6}>
            <Form.Control
              size="sm"
              placeholder="BTVN buổi sau"
              value={notes.nextHomework}
              onChange={(e) => onNotes({ nextHomework: e.target.value })}
              aria-label="BTVN buổi sau"
            />
          </Col>
        </Row>
        <div className="d-flex flex-wrap gap-3 mb-2 small">
          <Form.Check id="zalo-score-list" label="Kèm bảng điểm cả lớp" checked={includeScoreList} onChange={(e) => setIncludeScoreList(e.target.checked)} />
          <Form.Check id="zalo-sort" label="Xếp điểm cao → thấp" checked={sortByScore} onChange={(e) => setSortByScore(e.target.checked)} />
        </div>
        <Form.Control as="textarea" rows={14} readOnly value={text} className="font-monospace small" aria-label="Nội dung tin nhắn" />
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>
          Đóng
        </Button>
        <Button variant="primary" onClick={() => onCopy(text)}>
          <i className="bi bi-clipboard me-1" />
          Sao chép tin nhắn
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

function ContactModal({
  student,
  classId,
  onHide,
  onSaved,
}: {
  student: AttendanceStudent | null;
  classId: string;
  onHide: () => void;
  onSaved: (c: StudentContact) => void;
}) {
  const toast = useToast();
  const [form, setForm] = useState({ fullName: "", parentName: "", parentPhone: "", studentPhone: "" });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  const save = async () => {
    if (!student) return;
    if (!form.fullName.trim()) {
      setError(new Error("Vui lòng nhập họ tên học sinh."));
      return;
    }
    setBusy(true);
    setError(null);
    try {
      const saved = await attendanceApi.updateContact(classId, student.studentId, {
        parentName: form.parentName.trim() || null,
        parentPhone: form.parentPhone.trim() || null,
        studentPhone: form.studentPhone.trim() || null,
        fullName: form.fullName.trim(),
      });
      onSaved(saved);
      toast.success("Đã lưu thông tin học sinh.");
      onHide();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Modal
      show={student !== null}
      onHide={onHide}
      centered
      onShow={() => {
        setForm({
          fullName: student?.fullName ?? "",
          parentName: student?.parentName ?? "",
          parentPhone: student?.parentPhone ?? "",
          studentPhone: student?.studentPhone ?? "",
        });
        setError(null);
      }}
    >
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          Thông tin học sinh — {student?.fullName}
        </Modal.Title>
      </Modal.Header>
      <Modal.Body>
        {error !== null && <ErrorAlert error={error} />}
        <Form.Group className="mb-3" controlId="contact-full-name">
          <Form.Label>Họ tên học sinh</Form.Label>
          <Form.Control value={form.fullName} maxLength={200} onChange={(e) => setForm((f) => ({ ...f, fullName: e.target.value }))} />
          <Form.Text>Học sinh không tự đổi được họ tên; chỉ giáo viên của lớp hoặc quản trị đổi.</Form.Text>
        </Form.Group>
        <Form.Group className="mb-3" controlId="contact-student-phone">
          <Form.Label>SĐT học sinh</Form.Label>
          <Form.Control
            value={form.studentPhone}
            maxLength={20}
            inputMode="tel"
            placeholder="VD: 0912 345 678"
            onChange={(e) => setForm((f) => ({ ...f, studentPhone: e.target.value }))}
          />
        </Form.Group>
        <Form.Group className="mb-3" controlId="contact-parent-name">
          <Form.Label>Tên phụ huynh</Form.Label>
          <Form.Control value={form.parentName} maxLength={200} onChange={(e) => setForm((f) => ({ ...f, parentName: e.target.value }))} />
        </Form.Group>
        <Form.Group controlId="contact-parent-phone">
          <Form.Label>SĐT phụ huynh (dùng cho nút gọi / Zalo)</Form.Label>
          <Form.Control
            value={form.parentPhone}
            maxLength={20}
            inputMode="tel"
            placeholder="VD: 0912 345 678"
            onChange={(e) => setForm((f) => ({ ...f, parentPhone: e.target.value }))}
          />
        </Form.Group>
      </Modal.Body>
      <Modal.Footer>
        <Button variant="secondary" onClick={onHide}>
          Hủy
        </Button>
        <Button disabled={busy} onClick={() => void save()}>
          {busy && <Spinner size="sm" className="me-1" />}
          Lưu
        </Button>
      </Modal.Footer>
    </Modal>
  );
}

/** Ô "Cần chú ý" (D-73): lưu ngay khi tick; học sinh được đánh dấu hiện ở danh sách trang Tổng quan. */
function AttentionToggle({ classId, student }: { classId: string; student: AttendanceStudent }) {
  const toast = useToast();
  const [on, setOn] = useState(student.needsAttention === true);
  const [busy, setBusy] = useState(false);
  const toggle = async (next: boolean) => {
    setOn(next);
    setBusy(true);
    try {
      await attendanceApi.setAttention(classId, student.studentId, next);
      toast.success(next ? "Đã thêm vào danh sách Cần chú ý (trang Tổng quan)" : "Đã bỏ khỏi danh sách Cần chú ý");
    } catch (e) {
      setOn(!next);
      toast.error(e);
    } finally {
      setBusy(false);
    }
  };
  return (
    <label className={`att-flag ${on ? "on" : ""}`} title="Đưa học sinh vào danh sách Cần chú ý ở trang Tổng quan">
      <input
        type="checkbox"
        className="form-check-input m-0"
        checked={on}
        disabled={busy}
        aria-label={`Cần chú ý: ${student.fullName}`}
        onChange={(e) => void toggle(e.target.checked)}
      />
    </label>
  );
}
