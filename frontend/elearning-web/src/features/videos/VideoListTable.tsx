import type { ReactNode } from "react";
import { Badge, Button, Card } from "react-bootstrap";
import type { VideoLesson } from "../../types/api";
import { DrivePdfButton } from "./HomeworkButton";
import { LessonClassBadges } from "./LessonClassBadges";
import { parseDriveLink } from "./mediaLinks";
import { formatWeekdayDate } from "../../utils/format";

/** Số bài mỗi trang của danh sách video (quản trị và học viên). */
export const VIDEO_PAGE_SIZE = 20;

/** Ngày tạo bài, ghi đủ thứ (giờ Việt Nam). */
function LessonDate({ value }: { value: string }) {
  const { weekday, day } = formatWeekdayDate(value);
  return (
    <>
      <div className="fw-semibold">{weekday}</div>
      <div>{day}</div>
    </>
  );
}

/**
 * Danh sách video bài giảng dạng bảng: STT, thứ ngày, tên bài, xem video, tài liệu PDF, bài tập về nhà, đề luyện, ghi chú, cột thao tác.
 * Dùng chung cho trang quản trị và trang học viên; nội dung cột "Đề luyện" và cột thao tác do trang truyền vào.
 * Ba tùy chọn cuối (D-76) chỉ dành cho trang học viên; không truyền thì bảng giữ nguyên như trang quản trị.
 */
export function VideoListTable({
  videos,
  page,
  pageSize,
  totalCount,
  onWatch,
  actionsHeader,
  renderActions,
  showHidden = false,
  renderPractice,
  noteUnderTitle = false,
  onOpenDocument,
  stackOnMobile = false,
}: {
  videos: VideoLesson[];
  page: number;
  pageSize: number;
  totalCount: number;
  onWatch: (v: VideoLesson) => void;
  /** Cột thao tác cuối bảng (trang quản trị): bỏ trống thì không hiện cột. */
  actionsHeader?: string;
  renderActions?: (v: VideoLesson) => ReactNode;
  /** Quản trị: đánh dấu và làm mờ bài đang ẩn. */
  showHidden?: boolean;
  /** Cột "Đề luyện", đứng trước cột ghi chú: bỏ trống thì không hiện cột. */
  renderPractice?: (v: VideoLesson) => ReactNode;
  /** Ghi chú là dòng phụ dưới tên bài, không còn cột riêng. */
  noteUnderTitle?: boolean;
  /** Bấm "Tài liệu PDF" thì gọi hàm này (mở màn xem) thay cho hộp xem PDF; link không phải Google Drive thì ô ghi "—". */
  onOpenDocument?: (v: VideoLesson) => void;
  /** Điện thoại: mỗi video là một thẻ, trang không cuộn ngang. */
  stackOnMobile?: boolean;
}) {
  const offset = (page - 1) * pageSize;
  return (
    <Card className={`border-0 shadow-sm video-list-card${stackOnMobile ? " video-list-stack" : ""}`}>
      <div className="px-3 py-2 border-bottom small text-secondary">
        Hiển thị <strong className="text-dark">{offset + 1}–{offset + videos.length}</strong> trong tổng số{" "}
        <strong className="text-primary">{totalCount}</strong> video ({pageSize} video/trang)
      </div>
      <div className="table-responsive">
        <table className="table align-middle mb-0 video-list-table">
          <thead>
            <tr>
              <th className="text-center" style={{ width: 56 }}>STT</th>
              <th style={{ width: 110 }}>Ngày</th>
              <th>Tên bài</th>
              <th className="text-center">Xem video</th>
              <th className="text-center">Link tài liệu</th>
              <th className="text-center">Link BTVN</th>
              {renderPractice && <th className="text-center">Đề luyện</th>}
              {!noteUnderTitle && <th>Ghi chú</th>}
              {renderActions && <th className="text-end">{actionsHeader}</th>}
            </tr>
          </thead>
          <tbody>
            {videos.map((v, i) => (
              <tr key={v.id} className={showHidden && !v.isActive ? "video-row-hidden" : undefined}>
                <td className="text-center text-secondary">{offset + i + 1}</td>
                <td className="text-nowrap">
                  <LessonDate value={v.createdAt} />
                </td>
                <td className="video-title-cell">
                  <button
                    type="button"
                    className="btn btn-link p-0 text-start fw-semibold text-dark text-decoration-none video-title-link"
                    title={v.title}
                    onClick={() => onWatch(v)}
                  >
                    {v.title}
                  </button>
                  {noteUnderTitle && v.description && <div className="video-note-line">{v.description}</div>}
                  <div className="d-flex flex-wrap gap-1 mt-1">
                    <LessonClassBadges classrooms={v.classrooms} />
                    {v.categoryName && (
                      <Badge bg="light" className="text-secondary-emphasis border fw-normal">
                        {v.categoryName}
                      </Badge>
                    )}
                    {showHidden && !v.isActive && (
                      <Badge bg="secondary" className="fw-normal">
                        Đã ẩn
                      </Badge>
                    )}
                  </div>
                </td>
                <td className="text-center">
                  <Button size="sm" variant="outline-danger" className="video-link-btn" onClick={() => onWatch(v)}>
                    <i className="bi bi-play-fill me-1" aria-hidden="true" />
                    Xem video
                  </Button>
                </td>
                <td className="text-center">
                  {!v.documentUrl || (onOpenDocument && !parseDriveLink(v.documentUrl)) ? (
                    <span className="text-secondary">—</span>
                  ) : onOpenDocument ? (
                    <Button size="sm" variant="outline-primary" className="video-link-btn" onClick={() => onOpenDocument(v)}>
                      <i className="bi bi-file-earmark-text me-1" aria-hidden="true" />
                      Tài liệu PDF
                    </Button>
                  ) : (
                    <DrivePdfButton url={v.documentUrl} title={`Tài liệu — ${v.title}`} variant="outline-primary" className="video-link-btn" buttonTitle="Tài liệu PDF">
                      <i className="bi bi-file-earmark-text me-1" aria-hidden="true" />
                      Tài liệu PDF
                    </DrivePdfButton>
                  )}
                </td>
                <td className="text-center">
                  {v.homeworkUrl ? (
                    <DrivePdfButton url={v.homeworkUrl} title={`Bài tập về nhà — ${v.title}`} variant="outline-success" className="video-link-btn" buttonTitle="Bài tập về nhà (PDF)">
                      <i className="bi bi-link-45deg me-1" aria-hidden="true" />
                      Link BTVN
                    </DrivePdfButton>
                  ) : (
                    <span className="text-secondary">—</span>
                  )}
                </td>
                {renderPractice && <td className="text-center">{renderPractice(v)}</td>}
                {!noteUnderTitle && (
                  <td className="small text-secondary video-note-cell">
                    <span className="line-clamp-2" title={v.description ?? undefined}>
                      {v.description || "—"}
                    </span>
                  </td>
                )}
                {renderActions && <td className="text-end text-nowrap">{renderActions(v)}</td>}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  );
}
