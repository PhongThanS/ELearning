namespace ELearning.Domain.Videos;

/// <summary>Đề luyện gắn với video bài giảng (D-66); một video có nhiều đề, sắp theo <see cref="SortOrder"/>.</summary>
public sealed class VideoLessonPracticeExam
{
    private VideoLessonPracticeExam()
    {
    }

    internal VideoLessonPracticeExam(Guid videoLessonId, Guid examId, int sortOrder)
    {
        VideoLessonId = videoLessonId;
        ExamId = examId;
        SortOrder = sortOrder;
    }

    public Guid VideoLessonId { get; private set; }

    public Guid ExamId { get; private set; }

    public int SortOrder { get; private set; }

    internal void MoveTo(int sortOrder) => SortOrder = sortOrder;
}
