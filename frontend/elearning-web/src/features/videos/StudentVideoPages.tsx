import { useState, useMemo } from "react";
import { Card, Col, Container, Form, Pagination, Row, Spinner } from "react-bootstrap";
import { useQuery } from "@tanstack/react-query";
import { videosApi, studentApi } from "../../services/api";
import { SearchableSelect, type SearchableOption } from "../../components/common/SearchableSelect";
import type { VideoLesson } from "../../types/api";
import { openLessonInNewTab } from "./VideoWatchPage";
import { PracticeButton } from "./PracticeButton";
import { VIDEO_PAGE_SIZE, VideoListTable } from "./VideoListTable";
import { pageWindow } from "../../components/common/DataTable";

export function StudentVideoPages() {
  const [keyword, setKeyword] = useState("");
  const [selectedCategory, setSelectedCategory] = useState<string>("");
  const [selectedClassroom, setSelectedClassroom] = useState<string>("");
  const [page, setPage] = useState(1);
  // Xem bài giảng: mở trang xem ở tab mới
  const watch = (v: VideoLesson) => openLessonInNewTab("/student/videos", v.id);

  // Danh mục chuyên đề (từ mục chuyên đề)
  const { data: categoriesData } = useQuery({
    queryKey: ["student-categories"],
    queryFn: () => studentApi.categories(),
    staleTime: 5 * 60_000,
  });

  // Lớp học của tôi (từ mục lớp học)
  const { data: myClassesData } = useQuery({
    queryKey: ["student-classes"],
    queryFn: () => studentApi.classes(),
    staleTime: 5 * 60_000,
  });

  // Danh sách video bài giảng cho học sinh
  const videosQuery = useQuery({
    queryKey: ["student-videos", page, keyword, selectedCategory, selectedClassroom],
    queryFn: () =>
      videosApi.listForStudent({
        page,
        pageSize: VIDEO_PAGE_SIZE,
        keyword: keyword || undefined,
        categoryId: selectedCategory || undefined,
        classroomId: selectedClassroom || undefined,
      }),
    placeholderData: (prev) => prev,
  });

  const categories = categoriesData ?? [];
  const myClasses = myClassesData ?? [];
  const isLoading = videosQuery.isLoading;
  const videosData = videosQuery.data;
  const videos: VideoLesson[] = videosData?.items ?? [];
  const totalPages = videosData?.totalPages ?? 1;

  const categoryOptions = useMemo<SearchableOption[]>(() => {
    return categories.map((c) => ({
      value: c.id,
      label: c.name,
      code: c.code,
    }));
  }, [categories]);

  const classOptions = useMemo<SearchableOption[]>(() => {
    return myClasses.map((c) => ({
      value: c.id,
      label: c.name + (c.schoolYear ? ` (${c.schoolYear})` : ""),
      code: c.code,
    }));
  }, [myClasses]);

  return (
    <Container className="py-4">
      {/* Header Banner */}
      <section className="sclass-hero mb-4">
        <div className="sclass-hero-body">
          <div className="sclass-hero-eyebrow">Học liệu trực tuyến</div>
          <h1 className="sclass-hero-title">
            Kho <span className="text-cyan">video bài giảng</span> & hướng dẫn
          </h1>
          <p className="sclass-hero-text mb-0">
            Xem lại các bài giảng, video hướng dẫn giải đề thi và tài liệu học tập của thầy cô mọi lúc, mọi nơi.
          </p>
          {videosData && (
            <div className="sclass-hero-stat mt-3">
              <i className="bi bi-collection-play-fill me-2" aria-hidden="true" />
              {videosData.totalCount} bài giảng
            </div>
          )}
        </div>
        <div className="sclass-hero-art d-none d-md-block" aria-hidden="true">
          <span className="hero-bubble hero-bubble-a"><i className="bi bi-play-btn-fill" /></span>
          <span className="hero-bubble hero-bubble-b"><i className="bi bi-file-earmark-text-fill" /></span>
          <span className="hero-bubble hero-bubble-c"><i className="bi bi-headphones" /></span>
        </div>
      </section>

      {/* Filter Toolbar */}
      <Card className="filter-bar mb-4">
        <Card.Body className="p-3">
          <Row className="g-2">
            <Col xs={12} md={5}>
              <Form.Control
                type="search"
                placeholder="Tìm kiếm video theo tiêu đề, nội dung..."
                value={keyword}
                onChange={(e) => {
                  setKeyword(e.target.value);
                  setPage(1);
                }}
              />
            </Col>
            <Col xs={12} sm={6} md={3}>
              <SearchableSelect
                value={selectedCategory}
                onChange={(val) => {
                  setSelectedCategory(val);
                  setPage(1);
                }}
                options={categoryOptions}
                placeholder="-- Tất cả chuyên đề --"
                searchPlaceholder="Tìm theo mã hoặc tên chuyên đề..."
                clearable={true}
              />
            </Col>
            <Col xs={12} sm={6} md={4}>
              <SearchableSelect
                value={selectedClassroom}
                onChange={(val) => {
                  setSelectedClassroom(val);
                  setPage(1);
                }}
                options={classOptions}
                placeholder="-- Tất cả lớp của tôi --"
                searchPlaceholder="Tìm theo mã hoặc tên lớp..."
                clearable={true}
              />
            </Col>
          </Row>
        </Card.Body>
      </Card>

      {/* Danh sách video dạng bảng */}
      {isLoading ? (
        <div className="text-center py-5">
          <Spinner animation="border" variant="primary" />
          <div className="text-secondary mt-2 small">Đang tải danh sách bài giảng...</div>
        </div>
      ) : videos.length === 0 ? (
        <Card className="border-0 shadow-sm text-center py-5 rounded-4">
          <Card.Body>
            <div className="display-4 text-muted mb-3"><i className="bi bi-camera-video" aria-hidden="true" /></div>
            <h5 className="fw-bold text-dark">Chưa có video bài giảng nào</h5>
            <p className="text-secondary small mb-0">
              Hiện tại chưa có video nào phù hợp với bộ lọc tìm kiếm. Hãy chọn chuyên đề khác hoặc thử lại sau!
            </p>
          </Card.Body>
        </Card>
      ) : (
        <VideoListTable
          videos={videos}
          page={page}
          pageSize={VIDEO_PAGE_SIZE}
          totalCount={videosData?.totalCount ?? videos.length}
          onWatch={watch}
          actionsHeader="Luyện đề"
          renderActions={(v) =>
            v.practiceExamId ? <PracticeButton video={v} variant="outline-warning" className="video-link-btn" /> : <span className="text-secondary">—</span>
          }
        />
      )}

      {totalPages > 1 && (
        <div className="d-flex justify-content-center mt-4">
          <Pagination className="sclass-pagination">
            <Pagination.Prev disabled={page === 1} onClick={() => setPage((p) => p - 1)} />
            {pageWindow(page, totalPages).map((p) => (
              <Pagination.Item key={p} active={p === page} onClick={() => setPage(p)}>
                {p}
              </Pagination.Item>
            ))}
            <Pagination.Next disabled={page === totalPages} onClick={() => setPage((p) => p + 1)} />
          </Pagination>
        </div>
      )}
    </Container>
  );
}
