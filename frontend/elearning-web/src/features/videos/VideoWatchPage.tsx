import { useEffect, useState, type ReactNode } from "react";
import { Badge } from "react-bootstrap";
import { useTranslation } from "react-i18next";
import { useNavigate, useParams, useSearchParams } from "react-router";
import { useQuery } from "@tanstack/react-query";
import { studentApi, videosApi } from "../../services/api";
import { ErrorAlert, Loading } from "../../components/common/Feedback";
import type { VideoLesson } from "../../types/api";
import { useToast } from "../../components/common/toast";
import { formatNumber } from "../../utils/format";
import { EmbeddedExamPlayer } from "../attempts/ExamPlayerPage";
import { extractYoutubeId, isDirectVideo, parseDriveLink } from "./mediaLinks";
import { SplitView } from "./SplitView";
import { DriveFrame } from "./DriveFrame";
import { LessonClassBadges } from "./LessonClassBadges";
import { PracticeButton } from "./PracticeButton";

/**
 * Mở trang xem bài giảng ở tab mới (base: "/admin/videos" hoặc "/student/videos").
 * open = "document": chỉ mở khung tài liệu, video tắt (bật lại được ở thanh trên).
 */
export function openLessonInNewTab(base: string, id: string, open?: "document"): void {
  window.open(`${base}/${id}/watch${open ? `?open=${open}` : ""}`, "_blank", "noopener");
}

/** Video (YouTube / file trực tiếp) giữ tỉ lệ 16:9 và co vừa khung; tệp Drive lấp đầy khung. */
function LessonMedia({ video }: { video: VideoLesson }) {
  const ytId = video.youtubeVideoId || extractYoutubeId(video.videoUrl);
  const drive = parseDriveLink(video.videoUrl);
  if (ytId) {
    return (
      <div className="lesson-media-fit">
        <iframe
          src={`https://www.youtube-nocookie.com/embed/${ytId}?autoplay=1&rel=0`}
          title={video.title}
          className="border-0 d-block bg-black"
          allow="accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share"
          allowFullScreen
        ></iframe>
      </div>
    );
  }
  if (drive) {
    return (
      <DriveFrame
        src={drive.previewUrl}
        title={video.title}
        className="w-100 h-100 border-0 d-block bg-white"
        allow="autoplay; encrypted-media; fullscreen"
        allowFullScreen
      />
    );
  }
  if (isDirectVideo(video.videoUrl)) {
    return (
      <div className="lesson-media-fit">
        <video src={video.videoUrl} controls autoPlay className="d-block bg-black">
          Trình duyệt của bạn không hỗ trợ phát thẻ video trực tiếp.
        </video>
      </div>
    );
  }
  return (
    <div className="h-100 d-flex flex-column align-items-center justify-content-center text-white p-3 text-center">
      <p className="mb-3">Không thể nhúng video này trực tiếp.</p>
      <a href={video.videoUrl} target="_blank" rel="noreferrer" className="btn btn-primary">
        <i className="bi bi-box-arrow-up-right me-1"></i> Mở liên kết video
      </a>
    </div>
  );
}

/** Nội dung khung bên phải: tài liệu PDF, bài tập về nhà, hoặc làm đề luyện ngay cạnh video (D-75). */
type SidePane = "document" | "homework" | "practice";

/** Đóng trang xem (mở ở tab mới); trình duyệt không cho đóng thì quay về danh sách video. */
function closeWatch(fallback: string, navigate: (to: string) => void) {
  window.close();
  window.setTimeout(() => navigate(fallback), 150);
}

/**
 * Thanh trên theo file thiết kế: tiêu đề; cụm bật / tắt "Video" và "Tài liệu" (luôn còn ít nhất một khung);
 * "Luyện đề" (học viên: làm ngay trong khung bên phải; quản trị: mở đề); "Bài tập về nhà"; nút ✕ đóng.
 */
function WatchHeader({ video, student, showVideo, showSide, hasSide, onToggleVideo, onToggleSide, practice, onHomework, homeworkActive, onClose }: {
  video: VideoLesson;
  student: boolean;
  showVideo: boolean;
  showSide: boolean;
  hasSide: boolean;
  onToggleVideo: () => void;
  onToggleSide: () => void;
  practice: ReactNode;
  onHomework: (() => void) | null;
  homeworkActive: boolean;
  onClose: () => void;
}) {
  const ytId = video.youtubeVideoId || extractYoutubeId(video.videoUrl);
  const drive = parseDriveLink(video.videoUrl);
  const attachment = video.documentUrl ? parseDriveLink(video.documentUrl) : null;
  const isDoc = !ytId && !!drive;
  return (
    <header className="lesson-watch-top">
      <h1 className="h6 mb-0 d-flex align-items-center gap-2 flex-grow-1 min-w-0">
        <i className={`bi ${attachment ? "bi-collection-play" : isDoc ? "bi-file-earmark-text" : "bi-camera-reels"}`} aria-hidden="true"></i>
        <span className="text-truncate" title={video.title}>{video.title}</span>
      </h1>
      {hasSide && (
        <div className="lesson-toggle" role="group" aria-label="Hiện / ẩn khung">
          <button type="button" className={showVideo ? "on" : ""} aria-pressed={showVideo} onClick={onToggleVideo}>
            <span className="dot" aria-hidden="true" />
            Video
          </button>
          <button type="button" className={showSide ? "on" : ""} aria-pressed={showSide} onClick={onToggleSide}>
            <span className="dot" aria-hidden="true" />
            Tài liệu
          </button>
        </div>
      )}
      {student && practice}
      {onHomework && (
        <button
          type="button"
          className={`btn btn-sm btn-success btn-strong fw-semibold text-nowrap ${homeworkActive ? "active" : ""}`}
          aria-pressed={homeworkActive}
          onClick={onHomework}
        >
          <i className="bi bi-file-earmark-pdf me-1" aria-hidden="true"></i>
          Bài tập về nhà
        </button>
      )}
      {!student && video.practiceExams?.map((exam) => (
        <a
          key={exam.id}
          href={`/admin/exams/${exam.id}`}
          target="_blank"
          rel="noreferrer"
          className="btn btn-sm btn-warning fw-semibold d-inline-flex align-items-center gap-1 text-nowrap"
          title={`Xem đề luyện: ${exam.name}`}
        >
          <i className="bi bi-pencil-square" aria-hidden="true"></i>
          <span>{video.practiceExams?.length === 1 ? "Xem đề luyện" : exam.code}</span>
        </a>
      ))}
      <button type="button" className="lesson-close" onClick={onClose} title="Đóng" aria-label="Đóng">
        <i className="bi bi-x-lg" aria-hidden="true" />
      </button>
    </header>
  );
}

/** Khung "Luyện đề" cạnh video (học viên, D-75): bắt đầu đề → làm bài ngay trong khung → nộp xong hiện điểm. */
function PracticePane({ video, attemptId, finished, onStart, onFinished, onBackToDocument }: {
  video: VideoLesson;
  attemptId: string | null;
  /** Lượt đang mở đã nộp. Trang giữ (không phải khung này) để đổi qua tài liệu rồi quay lại vẫn thấy kết quả. */
  finished: boolean;
  onStart: (examId: string) => void;
  onFinished: (attemptId: string) => void;
  /** null: bài không có tài liệu. */
  onBackToDocument: (() => void) | null;
}) {
  if (finished && attemptId) {
    return <PracticeDone attemptId={attemptId} video={video} onStart={onStart} onBackToDocument={onBackToDocument} />;
  }
  if (attemptId) {
    return <EmbeddedExamPlayer key={attemptId} attemptId={attemptId} onFinished={onFinished} />;
  }
  return (
    <div className="p-4 text-center">
      <div className="display-6 text-warning mb-2"><i className="bi bi-pencil-square" aria-hidden="true" /></div>
      <h2 className="h5">Luyện đề ngay cạnh video</h2>
      <p className="text-secondary small">Vừa xem bài giảng vừa làm đề; bài được tự lưu.</p>
      <PracticeButton video={video} size="lg" variant="warning" className="fw-semibold" label="Bắt đầu luyện đề" onReady={onStart} />
    </div>
  );
}

function PracticeDone({ attemptId, video, onStart, onBackToDocument }: {
  attemptId: string;
  video: VideoLesson;
  onStart: (examId: string) => void;
  onBackToDocument: (() => void) | null;
}) {
  const { t } = useTranslation();
  const result = useQuery({ queryKey: ["result", attemptId], queryFn: () => studentApi.result(attemptId) });
  const r = result.data;
  return (
    <div className="p-4 text-center">
      <div className="display-6 text-success mb-2"><i className="bi bi-check2-circle" aria-hidden="true" /></div>
      <h2 className="h5">Đã nộp bài</h2>
      {result.isLoading && <Loading />}
      {r && r.scoreVisible && (
        <p className="mb-1">
          Điểm: <b>{formatNumber(r.totalScore)}</b> / {formatNumber(r.maxScore)}
          {r.correctCount != null && <> • Đúng {r.correctCount}/{r.totalQuestion} câu</>}
        </p>
      )}
      {r && !r.scoreVisible && (
        <p className="text-secondary small mb-1">
          {r.pendingManualGrading ? t("result.pendingManual") : "Điểm sẽ hiện khi giáo viên cho phép xem."}
        </p>
      )}
      <div className="d-flex flex-wrap gap-2 justify-content-center mt-3">
        <a className="btn btn-outline-primary" href={`/student/results/${attemptId}`} target="_blank" rel="noreferrer">
          <i className="bi bi-box-arrow-up-right me-1" aria-hidden="true" />
          Xem kết quả chi tiết
        </a>
        <PracticeButton video={video} variant="warning" className="fw-semibold" label="Làm lại" onReady={onStart} />
        {onBackToDocument && (
          <button type="button" className="btn btn-primary" onClick={onBackToDocument}>
            <i className="bi bi-file-earmark-text me-1" aria-hidden="true" />
            {t("player.backToDocument")}
          </button>
        )}
      </div>
    </div>
  );
}

/** Thông tin bài giảng dưới video (chỉ khi xem video một mình). */
function WatchInfo({ video }: { video: VideoLesson }) {
  return (
    <div className="bg-light p-3 border-top">
      <div className="d-flex flex-wrap gap-2 align-items-center">
        {video.categoryName && (
          <Badge bg="primary-subtle" className="text-primary border border-primary-subtle">
            <i className="bi bi-folder2 me-1" aria-hidden="true" />{video.categoryName}
          </Badge>
        )}
        <LessonClassBadges classrooms={video.classrooms} max={10} />
        {video.durationMinutes && <span className="text-muted small">⏱️ Thời lượng: {video.durationMinutes} phút</span>}
      </div>
      {video.description && (
        <div className="text-secondary small mt-2" style={{ whiteSpace: "pre-line" }}>
          {video.description}
        </div>
      )}
    </div>
  );
}

/**
 * Trang xem bài giảng toàn màn hình (theo file thiết kế, D-75): video + khung bên phải song song (kéo thanh giữa).
 * Khung bên phải có các thẻ Tài liệu PDF / Bài tập về nhà / Luyện đề; bật / tắt từng khung ở thanh trên.
 * documentOnly: lúc mở chỉ hiện tài liệu; bài không có tài liệu thì mở video như thường.
 */
export function LessonWatchView({ video, student = false, documentOnly = false }: { video: VideoLesson; student?: boolean; documentOnly?: boolean }) {
  const navigate = useNavigate();
  const toast = useToast();
  const attachment = video.documentUrl ? parseDriveLink(video.documentUrl) : null;
  const homework = video.homeworkUrl ? parseDriveLink(video.homeworkUrl) : null;
  const canPractice = student && (video.practiceExams?.length ?? 0) > 0;
  const panes: { key: SidePane; label: string }[] = [
    ...(attachment ? [{ key: "document" as const, label: "Tài liệu PDF" }] : []),
    ...(homework ? [{ key: "homework" as const, label: "Bài tập về nhà" }] : []),
    ...(canPractice ? [{ key: "practice" as const, label: "Luyện đề" }] : []),
  ];
  const [pane, setPane] = useState<SidePane>(panes[0]?.key ?? "document");
  const [showVideo, setShowVideo] = useState(!(documentOnly && attachment));
  const [showSide, setShowSide] = useState(!!attachment);
  const [attemptId, setAttemptId] = useState<string | null>(null);
  const [finishedId, setFinishedId] = useState<string | null>(null);
  const [starting, setStarting] = useState(false);
  const hasSide = panes.length > 0;
  const sideVisible = hasSide && showSide;
  const videoVisible = showVideo || !sideVisible;

  const openPane = (key: SidePane) => {
    setPane(key);
    setShowSide(true);
  };
  const startPractice = async (examId: string) => {
    openPane("practice");
    setStarting(true);
    try {
      // Mở (hoặc tiếp tục) lượt làm đề rồi làm ngay trong khung, không rời trang video
      const attempt = await studentApi.start(examId);
      setAttemptId(attempt.attemptId);
    } catch (e) {
      toast.error(e);
    } finally {
      setStarting(false);
    }
  };

  useEffect(() => {
    const previous = document.title;
    document.title = video.title;
    return () => {
      document.title = previous;
    };
  }, [video.title]);

  const doc = pane === "homework" ? homework : pane === "document" ? attachment : null;
  const sideContent = (
    <div className="lesson-side">
      {panes.length > 1 && (
        <div className="lesson-side-tabs" role="tablist" aria-label="Nội dung khung bên phải">
          {panes.map((p) => (
            <button key={p.key} type="button" role="tab" aria-selected={pane === p.key} className={pane === p.key ? "on" : ""} onClick={() => setPane(p.key)}>
              {p.label}
            </button>
          ))}
        </div>
      )}
      {pane === "practice" ? (
        <div className="lesson-side-practice">
          {starting ? (
            <Loading />
          ) : (
            <PracticePane
              video={video}
              attemptId={attemptId}
              finished={finishedId === attemptId}
              onStart={(id) => void startPractice(id)}
              onFinished={setFinishedId}
              onBackToDocument={attachment ? () => openPane("document") : null}
            />
          )}
        </div>
      ) : (
        doc && (
          <>
            {/* Điện thoại / máy tính bảng có thể không nhúng được bản xem trước của Drive: luôn có lối mở trực tiếp */}
            <a className="lesson-side-open" href={doc.openUrl} target="_blank" rel="noreferrer">
              <i className="bi bi-box-arrow-up-right me-2" aria-hidden="true"></i>
              {pane === "homework" ? "Mở bài tập trong tab mới" : "Mở tài liệu trong tab mới"}
            </a>
            <DriveFrame
              key={doc.previewUrl}
              src={doc.previewUrl}
              title={pane === "homework" ? `Bài tập về nhà: ${video.title}` : `Tài liệu: ${video.title}`}
              className="w-100 border-0 d-block bg-white"
              allow="autoplay; encrypted-media; fullscreen"
              allowFullScreen
            />
          </>
        )
      )}
    </div>
  );

  return (
    <div className="lesson-watch">
      <WatchHeader
        video={video}
        student={student}
        showVideo={videoVisible}
        showSide={sideVisible}
        hasSide={hasSide}
        // Luôn còn ít nhất một khung: tắt khung này khi khung kia đang ẩn thì bật khung kia lên
        onToggleVideo={() => {
          if (videoVisible && !sideVisible) setShowSide(true);
          setShowVideo(!videoVisible);
        }}
        onToggleSide={() => {
          if (sideVisible && !videoVisible) setShowVideo(true);
          setShowSide(!sideVisible);
        }}
        practice={
          canPractice && (
            <PracticeButton
              video={video}
              variant="warning"
              className="fw-semibold text-nowrap"
              onReady={(id) => void startPractice(id)}
            />
          )
        }
        onHomework={homework ? () => (pane === "homework" && sideVisible ? openPane(panes[0]!.key) : openPane("homework")) : null}
        homeworkActive={pane === "homework" && sideVisible}
        onClose={() => closeWatch(student ? "/student/videos" : "/admin/videos", navigate)}
      />
      <div className="lesson-watch-body">
        {sideVisible && videoVisible ? (
          <SplitView label="Thanh chia giữa video và tài liệu" first={<LessonMedia video={video} />} second={sideContent} />
        ) : sideVisible ? (
          <div className="w-100 h-100">{sideContent}</div>
        ) : (
          <div className="w-100">
            <LessonMedia video={video} />
          </div>
        )}
      </div>
      {!sideVisible && <WatchInfo video={video} />}
    </div>
  );
}

function WatchPage({ load, scope }: { load: (id: string) => Promise<VideoLesson>; scope: string }) {
  const { id = "" } = useParams();
  const [params] = useSearchParams();
  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ["video-watch", scope, id],
    queryFn: () => load(id),
    enabled: !!id,
  });
  if (isLoading) return <Loading />;
  if (error || !data) {
    return (
      <div className="container py-4">
        <ErrorAlert error={error ?? new Error("Không tìm thấy bài giảng.")} onRetry={() => void refetch()} />
      </div>
    );
  }
  return <LessonWatchView video={data} student={scope === "student"} documentOnly={params.get("open") === "document"} />;
}

export function AdminVideoWatchPage() {
  return <WatchPage load={videosApi.get} scope="admin" />;
}

export function StudentVideoWatchPage() {
  return <WatchPage load={videosApi.getForStudent} scope="student" />;
}
