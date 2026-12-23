import { useMemo, useState } from "react";
import { Button, Form } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { attendanceApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import { useToast } from "../../components/common/toast";
import { formatScoreValue, parseScore } from "../attendance/attendanceLogic";
import {
  ReportFrame,
  RowMarkButton,
} from "../../components/report/ReportFrame";
import { useRowRange } from "../../components/report/rowRange";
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
  shortDate,
  sortStudents,
  topRank,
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
          variant="navy"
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
              Bảng điểm lớp {book.classroomName} · tháng {book.month}/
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
 * Báo cáo tháng (theo file thiết kế): ba thẻ hạng và bảng điểm từng buổi trong khung báo cáo dùng chung;
 * chọn đoạn dòng để chụp từng phần (xem trước rồi mới chụp), chụp toàn bộ hoặc tải PNG.
 */
function MonthReportModal({
  book,
  onHide,
}: {
  book: Gradebook;
  onHide: () => void;
}) {
  const { t } = useTranslation();
  const selection = useRowRange();
  const [byRank, setByRank] = useState(true);
  const [showFinal, setShowFinal] = useState(true);
  const rows = useMemo(
    () => sortStudents(book.students, byRank),
    [book.students, byRank],
  );
  const texts = {
    tiedText: t("monthReport.tiedAbove"),
    noRankText: t("monthReport.noRank"),
  };

  return (
    <ReportFrame
      title="Báo cáo tháng"
      onHide={onHide}
      selection={selection}
      rowCount={rows.length}
      captureDisabled={rows.length === 0}
      fileName={`bao-cao-thang-${book.classroomCode}-${book.month}-${book.year}`}
      render={(range) =>
        renderMonthReport(
          book,
          range ? rows.slice(range.from, range.to + 1) : rows,
          { showFinal, ...texts },
        )
      }
      options={
        <>
          <Form.Check
            id="mr-rank"
            label="Xếp theo hạng"
            checked={byRank}
            onChange={(e) => {
              setByRank(e.target.checked);
              selection.clear();
            }}
          />
          <Form.Check
            id="mr-final"
            label="Hiển thị cột điểm KT tháng"
            checked={showFinal}
            onChange={(e) => setShowFinal(e.target.checked)}
          />
        </>
      }
    >
      {({ preview }) => (
        <>
          <div className="gr-title">
            <h2>
              BÁO CÁO HỌC TẬP THÁNG {book.month}/{book.year}
            </h2>
            <div>
              Lớp {book.classroomName} · {book.sessions.length} buổi học ·{" "}
              {book.students.length} học sinh ·{" "}
              <b style={{ color: "#0c2363" }}>
                Điểm TB lớp: {score(book.classAverage, true)}
              </b>
            </div>
          </div>
          <div className="mr-top">
            {[1, 2, 3].map((k) => {
              const { winners, tied } = topRank(book.students, k);
              return (
                <div key={k} className={`mr-top-i t${k}`}>
                  <span className="md">{k}</span>
                  <div className="tx">
                    <div className="lb">TOP {k}</div>
                    {winners.length ? (
                      <div className="nm">
                        {winners.map((s) => s.fullName).join(", ")}
                      </div>
                    ) : (
                      <div className="nm none">
                        {tied ? texts.tiedText : texts.noRankText}
                      </div>
                    )}
                  </div>
                  <div className="sc">
                    {winners.length ? score(winners[0]!.monthScore, true) : "—"}
                    <small>ĐIỂM THÁNG</small>
                  </div>
                </div>
              );
            })}
          </div>
          <table className="rpt-t gr-t mr-t">
            <thead>
              <tr>
                <th className="mr-nm">HỌ VÀ TÊN</th>
                {book.sessions.map((s) => (
                  <th key={s.sessionDate} className="mr-d">
                    {shortDate(s.sessionDate)}
                  </th>
                ))}
                <th className="mr-s">ĐIỂM TB BUỔI</th>
                {showFinal && <th className="mr-s">ĐIỂM KT THÁNG</th>}
                <th className="mr-s">ĐIỂM THÁNG</th>
                <th className="mr-s">XẾP HẠNG</th>
                {!preview && (
                  <th style={{ width: 70 }}>
                    {t("report.select").toUpperCase()}
                  </th>
                )}
              </tr>
            </thead>
            <tbody>
              {(preview ? rows.slice(preview.from, preview.to + 1) : rows).map(
                (r, i) => (
                  <tr
                    key={r.userId}
                    className={
                      !preview && selection.contains(i) ? "gr-sel" : undefined
                    }
                  >
                    <td className="l">
                      <b>{r.fullName}</b>
                    </td>
                    {r.cells.map((c, j) => (
                      <SessionScore
                        key={book.sessions[j]?.sessionDate ?? j}
                        cell={c}
                      />
                    ))}
                    <td>
                      <b>{score(r.sessionAverage, true)}</b>
                    </td>
                    {showFinal && (
                      <td>
                        <b>{score(r.finalScore)}</b>
                      </td>
                    )}
                    <td>
                      <b
                        className={
                          r.monthScore == null
                            ? undefined
                            : low(r.monthScore) || "mr-month"
                        }
                      >
                        {score(r.monthScore, true)}
                      </b>
                    </td>
                    <td>
                      {r.rank ? (
                        <span
                          className={`mr-rank ${r.rank <= 3 ? `r${r.rank}` : ""}`}
                        >
                          {r.rank}
                        </span>
                      ) : (
                        "—"
                      )}
                    </td>
                    {!preview && (
                      <td>
                        <RowMarkButton selection={selection} row={i} />
                      </td>
                    )}
                  </tr>
                ),
              )}
            </tbody>
          </table>
          <div className="mr-note">
            Điểm từng buổi = (KTĐG + BTVN) / 2 · V = vắng · Điểm tháng = (Điểm
            TB buổi + Điểm KT tháng) / 2; chưa có KT tháng thì Điểm tháng = Điểm
            TB buổi và xếp sau các bạn đã có KT tháng.
          </div>
        </>
      )}
    </ReportFrame>
  );
}

/** Ô điểm một buổi trong báo cáo tháng: "V" khi vắng, "—" khi chưa có điểm. */
function SessionScore({ cell }: { cell: ClassGradebookCell | null }) {
  if (isAbsent(cell))
    return (
      <td>
        <span className="mr-v">V</span>
      </td>
    );
  const value = cellAverage(cell);
  return (
    <td className={value === null ? "mr-e" : low(value)}>{score(value)}</td>
  );
}
