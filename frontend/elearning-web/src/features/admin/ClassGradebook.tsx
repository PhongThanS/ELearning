import { useMemo, useState } from "react";
import { Button, Form, Modal, Spinner } from "react-bootstrap";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { attendanceApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { formatScoreValue, parseScore } from "../attendance/attendanceLogic";
import {
  canvasToBlob,
  copyImage,
  downloadImage,
} from "../attendance/dailyReport";
import type {
  ClassGradebook as Gradebook,
  ClassGradebookCell,
  ClassGradebookStudent,
} from "../../types/api";
import {
  GRADEBOOK_FILTERS,
  type GradebookFilter,
  cellAverage,
  filterStudents,
  isAbsent,
  monthLabel,
  recentMonths,
  renderMonthReport,
  score,
  sessionLabel,
  sortStudents,
} from "./gradebookLogic";
import "./gradebook.css";

const low = (v: number | null) => (v != null && v < 5 ? "cl-low" : "");

/**
 * Bảng điểm lớp theo tháng (D-74, theo file thiết kế): mỗi buổi hai cột KT (KTĐG) và BT (BTVN) lấy từ Điểm danh,
 * Điểm TB buổi, Điểm KT tháng (nhập ngay trong bảng), Điểm tháng, Hạng; nút "Báo cáo tháng" chụp ảnh gửi phụ huynh.
 */
export function ClassGradebook({ classId }: { classId: string }) {
  const months = useMemo(() => recentMonths(), []);
  const [month, setMonth] = useState(months[0]!);
  const [keyword, setKeyword] = useState("");
  const [filter, setFilter] = useState<GradebookFilter>("all");
  const [byRank, setByRank] = useState(true);
  const [reporting, setReporting] = useState(false);
  const toast = useToast();
  const queryClient = useQueryClient();
  const queryKey = ["gradebook", classId, month];
  const query = useQuery({
    queryKey,
    queryFn: () => attendanceApi.gradebook(classId, month),
  });
  const setFinal = useMutation({
    mutationFn: ({
      userId,
      value,
    }: {
      userId: string;
      value: number | null;
    }) => {
      const [y, m] = month.split("-").map(Number);
      return attendanceApi.setMonthlyScore(classId, y!, m!, userId, value);
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["gradebook", classId] });
      void queryClient.invalidateQueries({ queryKey: ["homework-report"] });
    },
    onError: (e) => toast.error(e),
  });

  const book = query.data;
  const rows = useMemo(
    () =>
      book
        ? sortStudents(filterStudents(book.students, keyword, filter), byRank)
        : [],
    [book, keyword, filter, byRank],
  );

  return (
    <>
      <div className="cl-bar">
        <Form.Control
          type="search"
          size="sm"
          style={{ maxWidth: 320 }}
          placeholder="Tìm học viên theo họ tên, tên đăng nhập…"
          aria-label="Tìm học viên"
          value={keyword}
          onChange={(e) => setKeyword(e.target.value)}
        />
        <Form.Select
          size="sm"
          style={{ width: "auto" }}
          aria-label="Lọc học viên"
          value={filter}
          onChange={(e) => setFilter(e.target.value as GradebookFilter)}
        >
          {GRADEBOOK_FILTERS.map(([v, l]) => (
            <option key={v} value={v}>
              {l}
            </option>
          ))}
        </Form.Select>
        <Form.Select
          size="sm"
          className="fw-semibold"
          style={{ width: "auto" }}
          aria-label="Chọn tháng"
          value={month}
          onChange={(e) => setMonth(e.target.value)}
        >
          {months.map((m) => (
            <option key={m} value={m}>
              Tháng {monthLabel(m)}
            </option>
          ))}
        </Form.Select>
        <Button
          size="sm"
          className="ms-auto cl-repbtn"
          disabled={!book?.students.length}
          onClick={() => setReporting(true)}
        >
          <i className="bi bi-file-earmark-bar-graph me-1" aria-hidden="true" />
          BÁO CÁO THÁNG
        </Button>
      </div>
      {query.error && (
        <ErrorAlert error={query.error} onRetry={() => void query.refetch()} />
      )}
      {query.isLoading && <Loading />}
      {book && (
        <div className="cl-card">
          <div className="cl-head">
            <h2>
              Bảng điểm lớp {book.classroomCode} · tháng {book.month}/
              {book.year}
            </h2>
            <span className="badge text-primary-emphasis bg-primary-subtle">
              {book.students.length} học viên
            </span>
            <span className="badge text-secondary-emphasis bg-secondary-subtle">
              {book.sessions.length} buổi
            </span>
            <span className="cl-legend ms-auto">
              KT = điểm KTĐG · BT = điểm BTVN · lấy từ trang Điểm danh
            </span>
          </div>
          {book.students.length === 0 ? (
            <div className="p-4 text-center text-secondary">
              Lớp chưa có học viên.
            </div>
          ) : (
            <div className="cl-wrap">
              <table className="cl-t">
                <thead>
                  <tr>
                    <th
                      rowSpan={2}
                      className="stt cl-sort"
                      title="Xếp theo STT"
                      onClick={() => setByRank(false)}
                    >
                      STT
                      {!byRank && (
                        <>
                          <br />
                          <small>▲</small>
                        </>
                      )}
                    </th>
                    <th rowSpan={2} className="nm">
                      Họ và tên
                    </th>
                    {book.sessions.map((s) => (
                      <th
                        key={s.sessionDate}
                        colSpan={2}
                        title={s.topic ?? undefined}
                      >
                        {sessionLabel(s.sessionDate)}
                      </th>
                    ))}
                    <th rowSpan={2} className="sum s1">
                      Điểm TB buổi<small>TB các đầu điểm KT, BT</small>
                    </th>
                    <th rowSpan={2} className="sum s2">
                      Điểm KT tháng<small>nhập tay</small>
                    </th>
                    <th rowSpan={2} className="sum s3">
                      Điểm tháng<small>(TB buổi + KT tháng) / 2</small>
                    </th>
                    <th
                      rowSpan={2}
                      className="sum s4 cl-sort"
                      title="Bấm để đổi cách sắp xếp"
                      onClick={() => setByRank((v) => !v)}
                    >
                      Hạng<small>{byRank ? "▲ đang xếp" : "bấm để xếp"}</small>
                    </th>
                  </tr>
                  <tr>
                    {book.sessions.map((s) => (
                      <SessionSubHeader key={s.sessionDate} />
                    ))}
                  </tr>
                </thead>
                <tbody>
                  {rows.length ? (
                    rows.map((r) => (
                      <tr key={r.userId}>
                        <td className="stt">{r.order}</td>
                        <td className="nm">
                          <b>{r.fullName}</b>
                          <small>{r.userName}</small>
                        </td>
                        {r.cells.map((c, i) => (
                          <Cells key={book.sessions[i]!.sessionDate} cell={c} />
                        ))}
                        <td className={`sum s1 ${low(r.sessionAverage)}`}>
                          {score(r.sessionAverage, true)}
                        </td>
                        <td className="sum s2">
                          <FinalScoreInput
                            student={r}
                            pending={
                              setFinal.isPending &&
                              setFinal.variables?.userId === r.userId
                            }
                            onSave={(value) =>
                              setFinal.mutate({ userId: r.userId, value })
                            }
                          />
                        </td>
                        <td className={`sum s3 final ${low(r.monthScore)}`}>
                          {score(r.monthScore, true)}
                        </td>
                        <td className="sum s4">
                          {r.rank ? (
                            <span
                              className={`cl-rank ${r.rank <= 3 ? `r${r.rank}` : ""}`}
                            >
                              {r.rank}
                            </span>
                          ) : (
                            "—"
                          )}
                        </td>
                      </tr>
                    ))
                  ) : (
                    <tr>
                      <td
                        colSpan={book.sessions.length * 2 + 6}
                        className="text-secondary py-4"
                      >
                        Không có học viên phù hợp
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>
          )}
          <div className="cl-foot">
            <span>
              Điểm TB buổi = trung bình tất cả đầu điểm KTĐG và BTVN trong tháng
              (bỏ qua buổi vắng). Chưa có điểm KT tháng thì Điểm tháng = Điểm TB
              buổi và xếp hạng sau các bạn đã có KT tháng.
            </span>
            <span>Điểm từng buổi cập nhật trực tiếp từ trang Điểm danh</span>
          </div>
        </div>
      )}
      {reporting && book && (
        <MonthReportModal book={book} onHide={() => setReporting(false)} />
      )}
    </>
  );
}

function SessionSubHeader() {
  return (
    <>
      <th title="Điểm kiểm tra đầu giờ">KT</th>
      <th title="Điểm bài tập về nhà">BT</th>
    </>
  );
}

function Cells({ cell }: { cell: ClassGradebookCell | null }) {
  if (isAbsent(cell)) {
    return (
      <td colSpan={2} className="absent">
        {cell!.status === "EXCUSED" ? "Vắng CP" : "Vắng KP"}
      </td>
    );
  }
  if (
    !cell ||
    (cell.status == null &&
      cell.assessmentScore == null &&
      cell.homeworkScore == null)
  ) {
    return (
      <>
        <td className="off">·</td>
        <td className="off">·</td>
      </>
    );
  }
  return (
    <>
      <td className={low(cell.assessmentScore)}>
        {score(cell.assessmentScore)}
      </td>
      <td className={low(cell.homeworkScore)}>{score(cell.homeworkScore)}</td>
    </>
  );
}

/** Ô nhập điểm KT tháng: lưu khi rời ô hoặc Enter (0–10, để trống = xóa). */
function FinalScoreInput({
  student,
  pending,
  onSave,
}: {
  student: ClassGradebookStudent;
  pending: boolean;
  onSave: (v: number | null) => void;
}) {
  const [draft, setDraft] = useState<string | null>(null);
  const commit = () => {
    if (draft === null) return;
    const value = parseScore(draft);
    setDraft(null);
    if (value !== student.finalScore) onSave(value);
  };
  return (
    <Form.Control
      size="sm"
      className="cl-kt"
      inputMode="decimal"
      placeholder="—"
      aria-label={`Điểm KT tháng ${student.fullName}`}
      title="Nhập điểm kiểm tra tháng (0–10)"
      disabled={pending}
      value={draft ?? formatScoreValue(student.finalScore)}
      onChange={(e) => setDraft(e.target.value)}
      onBlur={commit}
      onKeyDown={(e) => {
        if (e.key === "Enter") e.currentTarget.blur();
      }}
      onFocus={(e) => e.currentTarget.select()}
    />
  );
}

/**
 * Báo cáo tháng (theo file thiết kế): xem trước bảng, chọn đoạn dòng (bấm "Chọn" lần 1 = dòng đầu, lần 2 = dòng cuối)
 * để chụp từng phần, chụp toàn bộ hoặc tải PNG.
 */
function MonthReportModal({
  book,
  onHide,
}: {
  book: Gradebook;
  onHide: () => void;
}) {
  const toast = useToast();
  const [byRank, setByRank] = useState(true);
  const [showFinal, setShowFinal] = useState(true);
  const [range, setRange] = useState<{ a: number | null; b: number | null }>({
    a: null,
    b: null,
  });
  const [busy, setBusy] = useState<string | null>(null);
  const rows = useMemo(
    () => sortStudents(book.students, byRank),
    [book.students, byRank],
  );
  const { a, b } = range;
  const inRange = (i: number) =>
    a !== null && (b === null ? i === a : i >= a && i <= b);
  const mark = (i: number) =>
    setRange(({ a: pa, b: pb }) => {
      if (pa === null || pb !== null) return { a: i, b: null };
      if (i === pa) return { a: null, b: null };
      return i < pa ? { a: i, b: pa } : { a: pa, b: i };
    });
  const base = `bao-cao-thang-${book.classroomCode}-${book.month}-${book.year}`;

  const capture = async (part: boolean, mode: "copy" | "download") => {
    const id = `${mode}-${part}`;
    setBusy(id);
    try {
      const selected =
        part && a !== null && b !== null ? rows.slice(a, b + 1) : rows;
      const blob = await canvasToBlob(
        await renderMonthReport(book, selected, { showFinal }),
      );
      const name = `${base}${part && a !== null && b !== null ? `-dong-${a + 1}-${b + 1}` : ""}.png`;
      if (mode === "copy" && (await copyImage(blob))) {
        toast.success(
          "Đã chép ảnh vào bộ nhớ tạm: mở Zalo và nhấn Ctrl+V để gửi.",
        );
      } else {
        downloadImage(blob, name);
        if (mode === "copy")
          toast.info("Trình duyệt không cho chép ảnh, đã tải ảnh về máy.");
      }
    } catch (e) {
      toast.error(e);
    } finally {
      setBusy(null);
    }
  };
  const top = (k: number) => book.students.filter((s) => s.rank === k);

  return (
    <Modal show onHide={onHide} size="xl" centered scrollable>
      <Modal.Header closeButton>
        <Modal.Title as="h2" className="h5">
          <i className="bi bi-file-earmark-bar-graph me-2" aria-hidden="true" />
          Báo cáo tháng
        </Modal.Title>
      </Modal.Header>
      <Modal.Body className="bg-body-tertiary">
        <div className="d-flex flex-wrap gap-3 mb-2">
          <Form.Check
            id="mr-rank"
            label="Xếp theo hạng"
            checked={byRank}
            onChange={(e) => {
              setByRank(e.target.checked);
              setRange({ a: null, b: null });
            }}
          />
          <Form.Check
            id="mr-final"
            label="Hiển thị cột điểm KT tháng"
            checked={showFinal}
            onChange={(e) => setShowFinal(e.target.checked)}
          />
        </div>
        <div className="small text-secondary mb-2 d-flex flex-wrap gap-2 align-items-center">
          <span>
            <i className="bi bi-hand-index me-1" aria-hidden="true" />
            Bấm ô <b>Chọn</b> ở cột cuối: lần 1 đánh dấu dòng bắt đầu, lần 2
            đánh dấu dòng kết thúc, rồi bấm <b>Chụp đoạn đã chọn</b>.
          </span>
          {a !== null && (
            <span className="ms-auto fw-semibold text-body">
              {b !== null
                ? `Đã chọn dòng ${a + 1} → ${b + 1}`
                : `Đã chọn dòng ${a + 1}, chọn tiếp dòng kết thúc`}
              <Button
                size="sm"
                variant="link"
                onClick={() => setRange({ a: null, b: null })}
              >
                Bỏ chọn
              </Button>
            </span>
          )}
        </div>
        <div className="bg-white rounded border p-3">
          <div className="text-center mb-3">
            <div className="h5 fw-bold mb-1" style={{ color: "#0c2363" }}>
              BÁO CÁO HỌC TẬP THÁNG {book.month}/{book.year}
            </div>
            <div className="small text-secondary">
              Lớp {book.classroomCode} · {book.sessions.length} buổi học ·{" "}
              {book.students.length} học sinh ·{" "}
              <b style={{ color: "#0c2363" }}>
                Điểm TB lớp: {score(book.classAverage, true)}
              </b>
            </div>
          </div>
          <div className="row g-2 mb-3">
            {[1, 2, 3].map((k) => (
              <div key={k} className="col-md-4">
                <div className="border rounded p-2 d-flex align-items-center gap-2 h-100">
                  <span className={`cl-rank r${k}`}>{k}</span>
                  <div className="flex-grow-1 min-w-0">
                    <div className="small text-secondary fw-bold">TOP {k}</div>
                    <div className="fw-bold text-truncate">
                      {top(k)
                        .map((s) => s.fullName)
                        .join(", ") || "—"}
                    </div>
                  </div>
                  <b style={{ color: "#0c2363" }}>
                    {top(k).length ? score(top(k)[0]!.monthScore, true) : "—"}
                  </b>
                </div>
              </div>
            ))}
          </div>
          <div className="cl-wrap">
            <table className="cl-t">
              <thead>
                <tr>
                  <th className="nm">HỌ VÀ TÊN</th>
                  {book.sessions.map((s) => (
                    <th key={s.sessionDate}>
                      {sessionLabel(s.sessionDate).split(" ")[1]}
                    </th>
                  ))}
                  <th>ĐIỂM TB BUỔI</th>
                  {showFinal && <th>ĐIỂM KT THÁNG</th>}
                  <th>ĐIỂM THÁNG</th>
                  <th>XẾP HẠNG</th>
                  <th style={{ width: 60 }}>CHỌN</th>
                </tr>
              </thead>
              <tbody>
                {rows.map((r, i) => (
                  <tr
                    key={r.userId}
                    className={inRange(i) ? "table-warning" : ""}
                  >
                    <td className="nm">
                      <b>{r.fullName}</b>
                    </td>
                    {r.cells.map((c, j) => {
                      const v = cellAverage(c);
                      return (
                        <td key={j} className={isAbsent(c) ? "absent" : low(v)}>
                          {isAbsent(c) ? "V" : score(v)}
                        </td>
                      );
                    })}
                    <td>
                      <b>{score(r.sessionAverage, true)}</b>
                    </td>
                    {showFinal && (
                      <td>
                        <b>{score(r.finalScore)}</b>
                      </td>
                    )}
                    <td>
                      <b className={low(r.monthScore)}>
                        {score(r.monthScore, true)}
                      </b>
                    </td>
                    <td>
                      {r.rank ? (
                        <span
                          className={`cl-rank ${r.rank <= 3 ? `r${r.rank}` : ""}`}
                        >
                          {r.rank}
                        </span>
                      ) : (
                        "—"
                      )}
                    </td>
                    <td>
                      <Button
                        size="sm"
                        variant={
                          i === a
                            ? "primary"
                            : i === b
                              ? "success"
                              : "outline-secondary"
                        }
                        title="Đánh dấu dòng bắt đầu (1) và kết thúc (2)"
                        aria-label={`Chọn dòng ${i + 1}`}
                        onClick={() => mark(i)}
                      >
                        {i === a ? (
                          "1"
                        ) : i === b ? (
                          "2"
                        ) : (
                          <i className="bi bi-plus" aria-hidden="true" />
                        )}
                      </Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="small text-secondary fst-italic mt-2">
            Điểm từng buổi = (KTĐG + BTVN) / 2 · V = vắng · Điểm tháng = (Điểm
            TB buổi + Điểm KT tháng) / 2; chưa có KT tháng thì Điểm tháng = Điểm
            TB buổi và xếp sau các bạn đã có KT tháng.
          </div>
        </div>
      </Modal.Body>
      <Modal.Footer>
        <span className="small text-secondary me-auto">
          Ảnh được chép vào bộ nhớ tạm: mở Zalo và nhấn Ctrl+V để gửi.
        </span>
        <Button
          variant="outline-secondary"
          disabled={busy !== null}
          onClick={() => void capture(false, "download")}
        >
          {busy === "download-false" ? (
            <Spinner size="sm" />
          ) : (
            <i className="bi bi-download me-1" aria-hidden="true" />
          )}
          Tải ảnh PNG
        </Button>
        <Button
          variant="outline-primary"
          disabled={busy !== null || a === null || b === null}
          onClick={() => void capture(true, "copy")}
        >
          {busy === "copy-true" ? (
            <Spinner size="sm" />
          ) : (
            <i className="bi bi-crop me-1" aria-hidden="true" />
          )}
          Chụp đoạn đã chọn
          {a !== null && b !== null ? ` (${a + 1} → ${b + 1})` : ""}
        </Button>
        <Button
          variant="success"
          disabled={busy !== null}
          onClick={() => void capture(false, "copy")}
        >
          {busy === "copy-false" ? (
            <Spinner size="sm" />
          ) : (
            <i className="bi bi-camera me-1" aria-hidden="true" />
          )}
          Chụp toàn bộ
        </Button>
      </Modal.Footer>
    </Modal>
  );
}
