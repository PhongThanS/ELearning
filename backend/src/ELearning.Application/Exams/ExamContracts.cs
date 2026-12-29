using ELearning.Domain.Enums;
using ELearning.Domain.Exams;
using ELearning.Domain.Questions;
using ELearning.Shared;
using ELearning.Shared.Paging;
using FluentValidation;

namespace ELearning.Application.Exams;

public sealed record ExamListQuery : PageRequest
{
    public ExamStatus? Status { get; init; }

    public string? Keyword { get; init; }

    /// <summary>Lọc theo chuyên đề của đề (D-30).</summary>
    public Guid? CategoryId { get; init; }

    /// <summary>Lọc theo loại đề (D-33), ví dụ chỉ đề luyện khi gắn vào video.</summary>
    public ExamKind? Kind { get; init; }
}

public sealed record ExamListItemDto(
    Guid Id,
    string Code,
    string Name,
    ExamStatus Status,
    DateTime? StartAt,
    DateTime? EndAt,
    int MaxAttempts,
    AccessMode AccessMode,
    int? PublishedVersionNumber,
    bool HasDraftVersion,
    int AttemptCount,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    Guid? CategoryId = null,
    string? CategoryName = null,
    ExamKind Kind = ExamKind.Graded,
    string? Slug = null);

public sealed record VersionSummaryDto(
    Guid Id,
    int VersionNumber,
    ExamVersionStatus Status,
    int QuestionCount,
    decimal MaxScore,
    DateTime? PublishedAt,
    DateTime? ArchivedAt,
    DateTime CreatedAt,
    ReviewPolicy? ReviewPolicy = null,
    EssayGradingMode EssayGradingMode = EssayGradingMode.None);

public sealed record ExamDetailDto(
    Guid Id,
    string Code,
    string Name,
    string? Description,
    string? Instructions,
    ExamStatus Status,
    DateTime? StartAt,
    DateTime? EndAt,
    int MaxAttempts,
    AccessMode AccessMode,
    RetakeScoringPolicy RetakeScoringPolicy,
    Guid? PublishedVersionId,
    Guid? DraftVersionId,
    int AssignmentCount,
    bool HasAttempts,
    IReadOnlyList<VersionSummaryDto> Versions,
    DateTime CreatedAt,
    DateTime? UpdatedAt,
    DateTime? ClosedAt,
    string RowVersion,
    ReviewPolicy? PublishedReviewPolicy = null,
    Guid? CategoryId = null,
    string? CategoryName = null,
    ExamKind Kind = ExamKind.Graded,
    string? Slug = null);

public sealed record VersionOptionDto(string OptionCode, string Content, bool IsCorrect, int DisplayOrder);

/// <summary>Câu hỏi trong version cho admin (đầy đủ đáp án). <c>Score</c> = 0: chưa có điểm (D-82).</summary>
public sealed record VersionQuestionDto(
    Guid Id,
    int Order,
    Guid? SourceQuestionId,
    string? SourceCode,
    bool SourceChanged,
    string Content,
    ContentFormat ContentFormat,
    QuestionType QuestionType,
    AnswerDataType? AnswerDataType,
    decimal Score,
    bool IsVoided,
    IReadOnlyList<VersionOptionDto> Options,
    IReadOnlyList<string> AcceptedAnswers,
    decimal? CorrectAnswerNumber,
    decimal? NumericTolerance,
    bool CaseSensitive,
    bool IgnoreAccent,
    string? Explanation,
    Guid? PoolRuleId = null,
    string? TheoryBasis = null,
    Guid? VariantGroupId = null);

/// <summary>Quy tắc pool ngẫu nhiên; CandidateCount = số câu ứng viên đã snapshot.</summary>
/// <param name="DistinctCandidateCount">Số câu khác nhóm biến thể còn dùng được, đã trừ nhóm của câu cố định (D-106).</param>
/// <param name="VariantGroupsChanged">Bản nháp: nhóm trong ngân hàng đã khác bản chụp, bấm "Làm mới" để lấy lại.</param>
public sealed record PoolRuleDto(
    Guid Id,
    int Order,
    IReadOnlyList<Guid> CategoryIds,
    IReadOnlyList<string> CategoryNames,
    IReadOnlyList<QuestionDifficulty> Difficulties,
    IReadOnlyList<string> Tags,
    QuestionType? QuestionType,
    int DrawCount,
    decimal ScorePerQuestion,
    int CandidateCount,
    Guid? QuestionSetId = null,
    string? QuestionSetName = null,
    int DistinctCandidateCount = 0,
    bool VariantGroupsChanged = false);

/// <summary>
/// Bốc <paramref name="DrawCount"/> câu trong các câu thuộc một trong các chuyên đề, một trong các mức và mang một trong các tag đã chọn.
/// <paramref name="Tag"/> là trường cũ (một tag), vẫn nhận và gộp vào <paramref name="Tags"/>.
/// <paramref name="QuestionSetId"/>: chỉ lấy câu của ngân hàng nhỏ này (D-81); khi đó không đủ câu là lỗi ngay lúc thêm.
/// </summary>
public sealed record AddPoolRuleRequest(
    IReadOnlyList<Guid>? CategoryIds,
    IReadOnlyList<QuestionDifficulty>? Difficulties,
    IReadOnlyList<string>? Tags,
    QuestionType? QuestionType,
    int DrawCount,
    decimal ScorePerQuestion,
    string? Tag = null,
    Guid? QuestionSetId = null)
{
    public IReadOnlyList<string> AllTags => [.. (Tags ?? []).Append(Tag ?? string.Empty).Where(t => !string.IsNullOrWhiteSpace(t))];
}

public enum MatrixDrawMode
{
    Static = 1,
    Pool = 2
}

public sealed record MatrixStatsQuery(
    Guid? CategoryId = null,
    string? Tag = null,
    QuestionType? QuestionType = null);

public sealed record CategoryMatrixStatsDto(
    Guid? CategoryId,
    int TotalCandidates,
    int Level1Candidates,
    int Level2Candidates,
    int Level3Candidates,
    int Level4Candidates,
    int UnspecifiedCandidates,
    int Level5Candidates = 0,
    int Level6Candidates = 0,
    int Level7Candidates = 0,
    int Level8Candidates = 0,
    int Level9Candidates = 0,
    int Level10Candidates = 0);

public sealed record MatrixStatsDto(
    int TotalCandidates,
    int Level1Candidates,
    int Level2Candidates,
    int Level3Candidates,
    int Level4Candidates,
    int UnspecifiedCandidates,
    IReadOnlyList<CategoryMatrixStatsDto>? ByCategory = null,
    int Level5Candidates = 0,
    int Level6Candidates = 0,
    int Level7Candidates = 0,
    int Level8Candidates = 0,
    int Level9Candidates = 0,
    int Level10Candidates = 0);

/// <summary>Số câu bốc theo từng mức độ (Mức 1 … Mức 10) của một chuyên đề.</summary>
public sealed record MatrixTopicItem(
    Guid? CategoryId,
    int Level1Count,
    int Level2Count,
    int Level3Count,
    int Level4Count = 0,
    decimal? ScorePerQuestion = null,
    int Level5Count = 0,
    int Level6Count = 0,
    int Level7Count = 0,
    int Level8Count = 0,
    int Level9Count = 0,
    int Level10Count = 0)
{
    public int TotalCount => Level1Count + Level2Count + Level3Count + Level4Count + Level5Count
        + Level6Count + Level7Count + Level8Count + Level9Count + Level10Count;
}

public sealed record MatrixDrawRequest(
    Guid? CategoryId,
    string? Tag,
    QuestionType? QuestionType,
    int Level1Count,
    int Level2Count,
    int Level3Count,
    decimal? ScorePerQuestion,
    MatrixDrawMode Mode,
    IReadOnlyList<MatrixTopicItem>? Topics = null,
    int Level4Count = 0,
    int Level5Count = 0,
    int Level6Count = 0,
    int Level7Count = 0,
    int Level8Count = 0,
    int Level9Count = 0,
    int Level10Count = 0)
{
    public int TotalCount => Level1Count + Level2Count + Level3Count + Level4Count + Level5Count
        + Level6Count + Level7Count + Level8Count + Level9Count + Level10Count;
}

/// <param name="PoolVariantShortage">Số câu còn thiếu vì trùng nhóm biến thể khi xếp mọi quy tắc pool cùng lúc (D-106).</param>
public sealed record VersionDetailDto(
    Guid Id,
    Guid ExamId,
    int VersionNumber,
    ExamVersionStatus Status,
    int DurationMinutes,
    decimal? PassPercentage,
    ScoreVisibility ScoreVisibility,
    ReviewPolicy ReviewPolicy,
    bool ShuffleQuestions,
    bool ShuffleOptions,
    bool HintsEnabled,
    int? MaxHints,
    int QuestionCount,
    decimal MaxScore,
    DateTime? PublishedAt,
    DateTime? ArchivedAt,
    IReadOnlyList<VersionQuestionDto> Questions,
    string RowVersion,
    IReadOnlyList<PoolRuleDto> PoolRules,
    IReadOnlyDictionary<string, string>? Media = null,
    EssayGradingMode EssayGradingMode = EssayGradingMode.None,
    int MissingScoreCount = 0,
    int PoolVariantShortage = 0);

public sealed record PublishValidationDto(bool IsValid, IReadOnlyList<PublishIssue> Issues);

/// <summary>Option hiển thị cho học viên: không có IsCorrect (docs/07-bao-mat.md mục 6).</summary>
public sealed record PlayerOptionDto(string Code, string Content);

/// <summary>Câu hỏi hiển thị cho học viên / preview: không có đáp án, giải thích (docs/05-api.md mục 6.7).</summary>
public sealed record PlayerQuestionDto(
    Guid Id,
    int Order,
    string Content,
    ContentFormat ContentFormat,
    QuestionType Type,
    AnswerDataType? AnswerDataType,
    decimal Score,
    IReadOnlyList<PlayerOptionDto> Options,
    int? ExpectedLength = null);

public sealed record ExamPreviewDto(
    Guid ExamId,
    Guid VersionId,
    string ExamName,
    string? Instructions,
    int DurationMinutes,
    int QuestionCount,
    decimal MaxScore,
    IReadOnlyList<PlayerQuestionDto> Questions,
    IReadOnlyDictionary<string, string>? Media = null);

public sealed record AssignedGroupDto(Guid Id, string Code, string Name, int MemberCount);

/// <summary>
/// <c>ClassCodes</c>: mã các lớp đang hoạt động của học viên. <c>CloseAt</c>, <c>ReviewPolicy</c> null = theo lớp / theo đề (D-78).
/// </summary>
public sealed record AssignedUserDto(
    Guid Id,
    string UserName,
    string FullName,
    IReadOnlyList<string> ClassCodes,
    DateTime? CloseAt,
    ReviewPolicy? ReviewPolicy,
    string? Note,
    string RowVersion);

/// <summary><c>RowVersion</c> là của dòng gán, không phải của lớp.</summary>
public sealed record AssignedClassroomDto(
    Guid Id, string Code, string Name, string? SchoolYear, int StudentCount, ReviewPolicy? ReviewPolicy, DateTime? CloseAt, string RowVersion);

/// <summary>
/// <c>LastCloseAt</c>: giờ đóng cuối của đề, null = còn dòng không có giờ đóng. <c>InProgressCount</c>: số lượt đang làm ở mọi phiên bản.
/// "Xem sau khi đóng đề" mở khi giờ đóng cuối đã qua và không còn lượt đang làm (D-78).
/// </summary>
public sealed record AssignmentsDto(
    AccessMode AccessMode,
    IReadOnlyList<AssignedGroupDto> Groups,
    IReadOnlyList<AssignedUserDto> Users,
    IReadOnlyList<AssignedClassroomDto> Classrooms,
    DateTime? LastCloseAt,
    int InProgressCount);

public sealed record UserOverrideDto(Guid ExamId, Guid UserId, int ExtraAttempts, string? Note, DateTime UpdatedAt);

public sealed record UserOverrideListItemDto(
    Guid UserId, string UserName, string FullName, int ExtraAttempts, string? Note, DateTime UpdatedAt);

public record ExamDetailsInput
{
    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public string? Instructions { get; init; }

    public DateTime? StartAt { get; init; }

    public DateTime? EndAt { get; init; }

    public int MaxAttempts { get; init; } = 1;

    public AccessMode AccessMode { get; init; } = AccessMode.Assigned;

    public RetakeScoringPolicy RetakeScoringPolicy { get; init; } = RetakeScoringPolicy.Latest;

    /// <summary>Chuyên đề của đề (D-30); null = không gắn chuyên đề.</summary>
    public Guid? CategoryId { get; init; }

    /// <summary>GRADED (mặc định): đề tính điểm; PRACTICE: đề luyện, làm lại không giới hạn, không tính giờ (D-33).</summary>
    public ExamKind Kind { get; init; } = ExamKind.Graded;

    internal ExamDetails ToDetails() =>
        new(Name, Description, Instructions, ToUtc(StartAt), ToUtc(EndAt), MaxAttempts, AccessMode, RetakeScoringPolicy, CategoryId, Kind);

    private static DateTime? ToUtc(DateTime? value) => value?.Kind switch
    {
        null => null,
        DateTimeKind.Local => value.Value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value!.Value, DateTimeKind.Utc),
    };
}

public sealed record CreateExamRequest : ExamDetailsInput
{
    public string Code { get; init; } = string.Empty;

    public int DurationMinutes { get; init; } = 60;

    public decimal? PassPercentage { get; init; }

    public ScoreVisibility ScoreVisibility { get; init; } = ScoreVisibility.Immediate;

    public ReviewPolicy ReviewPolicy { get; init; } = ReviewPolicy.Never;

    public bool ShuffleQuestions { get; init; }

    public bool ShuffleOptions { get; init; }

    public bool HintsEnabled { get; init; } = true;

    public int? MaxHints { get; init; }

    /// <summary>Cách tính điểm câu tự luận (D-80); null = MANUAL, cả đề tính điểm và đề luyện (D-93).</summary>
    public EssayGradingMode? EssayGradingMode { get; init; }
}

public sealed record SetReviewPolicyRequest(ReviewPolicy ReviewPolicy);

/// <summary>Chính sách xem lại riêng của một lớp được gán đề (D-65); null = theo đề.</summary>
public sealed record SetClassroomReviewPolicyRequest(ReviewPolicy? ReviewPolicy);

/// <summary>Cài đặt riêng của lớp được gán (D-78): gửi đủ mọi trường, null = theo đề.</summary>
public sealed record UpdateAssignedClassroomRequest(DateTime? CloseAt, ReviewPolicy? ReviewPolicy, string? RowVersion);

/// <summary>Cài đặt riêng của học viên được gán trực tiếp (D-78): gửi đủ mọi trường, null = theo lớp / theo đề.</summary>
public sealed record UpdateAssignedUserRequest(DateTime? CloseAt, ReviewPolicy? ReviewPolicy, string? Note, string? RowVersion);

/// <summary>Đổi "Người được thi" mà không đụng danh sách gán (D-78).</summary>
public sealed record SetAccessModeRequest(AccessMode? AccessMode);

public sealed record UpdateExamRequest : ExamDetailsInput
{
    /// <summary>Chỉ đổi được khi đề chưa từng publish.</summary>
    public string? Code { get; init; }

    public string RowVersion { get; init; } = string.Empty;
}

public sealed record UpdateVersionRequest(
    int DurationMinutes,
    decimal? PassPercentage,
    ScoreVisibility ScoreVisibility,
    ReviewPolicy ReviewPolicy,
    string RowVersion,
    bool ShuffleQuestions = false,
    bool ShuffleOptions = false,
    bool HintsEnabled = true,
    int? MaxHints = null,
    EssayGradingMode? EssayGradingMode = null);

public sealed record CreateVersionRequest(Guid? CopyFromVersionId);

/// <summary>Sửa chữ của phiên bản đang dùng (D-79): tạo bản nháp mới, phiên bản đang dùng giữ nguyên.</summary>
public sealed record ReviseContentRequest(IReadOnlyList<QuestionRevisionInput?>? Questions);

/// <summary><c>Content</c> luôn gửi đủ; phương án không gửi thì giữ chữ cũ.</summary>
public sealed record QuestionRevisionInput(Guid ExamQuestionId, string? Content, IReadOnlyList<OptionRevisionInput?>? Options);

public sealed record OptionRevisionInput(string? OptionCode, string? Content);

/// <summary>
/// Thêm câu từ ngân hàng, một trong hai dạng: <c>QuestionIds</c> kèm một <c>Score</c> chung, hoặc <c>Items</c> với điểm từng câu.
/// Không có điểm thì câu ở trạng thái chưa có điểm (D-82).
/// </summary>
public sealed record AddVersionQuestionsRequest(
    IReadOnlyList<Guid>? QuestionIds, decimal? Score, IReadOnlyList<AddVersionQuestionItem?>? Items = null);

public sealed record AddVersionQuestionItem(Guid QuestionId, decimal? Score = null);

/// <summary>Cân đối điểm cả đề trong một lần lưu (D-82); câu và quy tắc không gửi thì giữ nguyên.</summary>
public sealed record SetVersionScoresRequest(
    IReadOnlyList<VersionQuestionScoreInput?>? Questions, IReadOnlyList<PoolRuleScoreInput?>? PoolRules);

public sealed record VersionQuestionScoreInput(Guid ExamQuestionId, decimal? Score);

public sealed record PoolRuleScoreInput(Guid PoolRuleId, decimal? ScorePerQuestion);

public sealed record UpdateVersionQuestionRequest(decimal Score);

public sealed record ReorderQuestionsRequest(IReadOnlyList<Guid> ExamQuestionIds);

public sealed record SyncQuestionsRequest(IReadOnlyList<Guid>? ExamQuestionIds);

public sealed record CloseExamRequest(bool ForceSubmitInProgress);

public sealed record CloneExamRequest(string? Code, string? Name);

/// <summary>Xóa nhiều đề (D-54). <c>Force</c> = đồng ý xóa luôn kết quả của học sinh đã làm.</summary>
public sealed record BulkDeleteExamsRequest(IReadOnlyList<Guid> ExamIds, bool Force = false)
{
    public const int MaxExams = 100;
}

/// <summary>Kiểm tra trước khi xóa một đề: đã có bao nhiêu lượt / học sinh làm, bao nhiêu lượt đang làm.</summary>
public sealed record ExamDeleteCheckDto(
    Guid Id, string Code, string Name, ExamStatus Status, int AttemptCount, int StudentCount, int ActiveAttemptCount);

public sealed record BulkDeleteExamsResult(int Deleted, int DeletedAttempts);

/// <summary>
/// Danh sách gán; <c>AccessMode</c> (tùy chọn) đổi luôn chế độ người được thi trong cùng một lần lưu, để đề đang mở
/// chuyển sang "Chỉ người được gán" ngay khi gán người đầu tiên (không bao giờ ở trạng thái giới hạn mà chưa gán ai).
/// </summary>
public sealed record SetAssignmentsRequest(
    IReadOnlyList<Guid>? GroupIds, IReadOnlyList<Guid>? UserIds, IReadOnlyList<Guid>? ClassroomIds = null, AccessMode? AccessMode = null);

public sealed record SetUserOverrideRequest(int ExtraAttempts, string? Note);

internal static class ExamRules
{
    public const string ScoreMessage = $"Điểm phải {ExamScore.Rule}.";

    public const string CodePattern = "^[A-Za-z0-9._-]{2,100}$";

    public static void AddDetailsRules<T>(AbstractValidator<T> validator)
        where T : ExamDetailsInput
    {
        validator.RuleFor(r => r.Name).NotEmpty().WithErrorCode("NAME_REQUIRED").WithMessage("Vui lòng nhập tên đề thi.")
            .MaximumLength(300);
        validator.RuleFor(r => r.Description).MaximumLength(10_000);
        validator.RuleFor(r => r.Instructions).MaximumLength(10_000);
        validator.RuleFor(r => r.MaxAttempts).InclusiveBetween(Exam.MinAttempts, Exam.MaxAttemptsLimit)
            .WithErrorCode("MAX_ATTEMPTS_INVALID").WithMessage($"Số lượt thi phải từ {Exam.MinAttempts} đến {Exam.MaxAttemptsLimit}.");
        validator.RuleFor(r => r.AccessMode).IsInEnum();
        validator.RuleFor(r => r.RetakeScoringPolicy).IsInEnum();
        validator.RuleFor(r => r.Kind).IsInEnum();
        validator.RuleFor(r => r.EndAt).GreaterThan(r => r.StartAt).When(r => r.StartAt is not null && r.EndAt is not null)
            .WithErrorCode("SCHEDULE_INVALID").WithMessage("Thời điểm kết thúc phải sau thời điểm bắt đầu.");
    }

    public static void AddSettingsRules<T>(
        AbstractValidator<T> validator,
        System.Linq.Expressions.Expression<Func<T, int>> duration,
        System.Linq.Expressions.Expression<Func<T, decimal?>> pass)
    {
        validator.RuleFor(duration).InclusiveBetween(ExamVersion.MinDuration, ExamVersion.MaxDuration)
            .WithErrorCode("DURATION_INVALID")
            .WithMessage($"Thời lượng phải từ {ExamVersion.MinDuration} đến {ExamVersion.MaxDuration} phút.");
        validator.RuleFor(pass).InclusiveBetween(0m, 100m).WithErrorCode("PASS_PERCENTAGE_INVALID")
            .WithMessage("Tỉ lệ đạt phải từ 0 đến 100.");
    }
}

internal sealed class CreateExamRequestValidator : AbstractValidator<CreateExamRequest>
{
    public CreateExamRequestValidator()
    {
        RuleFor(r => r.Code).NotEmpty().WithErrorCode("CODE_REQUIRED").WithMessage("Vui lòng nhập mã đề.")
            .Matches(ExamRules.CodePattern).WithErrorCode("CODE_INVALID")
            .WithMessage("Mã đề gồm 2–100 ký tự: chữ không dấu, số, dấu chấm, gạch dưới, gạch ngang.");
        ExamRules.AddDetailsRules(this);
        ExamRules.AddSettingsRules(this, r => r.DurationMinutes, r => r.PassPercentage);
        RuleFor(r => r.ScoreVisibility).IsInEnum();
        RuleFor(r => r.ReviewPolicy).IsInEnum();
        RuleFor(r => r.EssayGradingMode).IsInEnum();
    }
}

internal sealed class UpdateExamRequestValidator : AbstractValidator<UpdateExamRequest>
{
    public UpdateExamRequestValidator()
    {
        RuleFor(r => r.Code).Matches(ExamRules.CodePattern).When(r => !string.IsNullOrWhiteSpace(r.Code))
            .WithErrorCode("CODE_INVALID").WithMessage("Mã đề không hợp lệ.");
        ExamRules.AddDetailsRules(this);
        RuleFor(r => r.RowVersion).NotEmpty().WithErrorCode("ROWVERSION_REQUIRED").WithMessage("Thiếu rowVersion.");
    }
}

internal sealed class UpdateVersionRequestValidator : AbstractValidator<UpdateVersionRequest>
{
    public UpdateVersionRequestValidator()
    {
        ExamRules.AddSettingsRules(this, r => r.DurationMinutes, r => r.PassPercentage);
        RuleFor(r => r.ScoreVisibility).IsInEnum();
        RuleFor(r => r.ReviewPolicy).IsInEnum();
        RuleFor(r => r.EssayGradingMode).IsInEnum();
        RuleFor(r => r.RowVersion).NotEmpty().WithErrorCode("ROWVERSION_REQUIRED").WithMessage("Thiếu rowVersion.");
    }
}

internal sealed class AddVersionQuestionsRequestValidator : AbstractValidator<AddVersionQuestionsRequest>
{
    public AddVersionQuestionsRequestValidator()
    {
        RuleFor(r => r.QuestionIds).NotEmpty().When(r => r.Items is not { Count: > 0 })
            .WithErrorCode("QUESTION_IDS_REQUIRED").WithMessage("Vui lòng chọn câu hỏi.");
        RuleFor(r => r.QuestionIds).Must(ids => ids is null || ids.Count <= ExamVersion.MaxQuestions)
            .WithErrorCode("TOO_MANY_QUESTIONS").WithMessage($"Tối đa {ExamVersion.MaxQuestions} câu mỗi lần.");
        RuleFor(r => r.Score).Must(s => s is null || ExamScore.IsValid(s.Value))
            .WithErrorCode(ErrorCodes.ScoreInvalid).WithMessage(ExamRules.ScoreMessage);

        When(r => r.Items is { Count: > 0 }, () =>
        {
            RuleFor(r => r.Items).Must((r, _) => r.QuestionIds is not { Count: > 0 } && r.Score is null)
                .WithErrorCode(ErrorCodes.ValidationFailed)
                .WithMessage("Chỉ gửi một trong hai dạng: questionIds kèm score chung, hoặc items với điểm từng câu.");
            RuleFor(r => r.Items).Must(items => items!.Count <= ExamVersion.MaxQuestions)
                .WithErrorCode("TOO_MANY_QUESTIONS").WithMessage($"Tối đa {ExamVersion.MaxQuestions} câu mỗi lần.");
            RuleFor(r => r.Items).Must(items => items!.OfType<AddVersionQuestionItem>().Select(i => i.QuestionId).Distinct().Count() == items!.Count)
                .WithErrorCode(ErrorCodes.ValidationFailed).WithMessage("Danh sách câu bị trống hoặc trùng.");
            RuleForEach(r => r.Items).ChildRules(item =>
                item.RuleFor(i => i!.Score).Must(s => s is null || ExamScore.IsValid(s.Value))
                    .WithErrorCode(ErrorCodes.ScoreInvalid).WithMessage(ExamRules.ScoreMessage));
        });
    }
}

internal sealed class SetVersionScoresRequestValidator : AbstractValidator<SetVersionScoresRequest>
{
    public SetVersionScoresRequestValidator()
    {
        RuleFor(r => r.Questions).Must((r, _) => r.Questions is { Count: > 0 } || r.PoolRules is { Count: > 0 })
            .WithErrorCode(ErrorCodes.ValidationFailed).WithMessage("Chưa có điểm nào để lưu.");
        RuleFor(r => r.Questions).Must(q => q is null || q.OfType<VersionQuestionScoreInput>().Select(x => x.ExamQuestionId).Distinct().Count() == q.Count)
            .WithErrorCode(ErrorCodes.ValidationFailed).WithMessage("Danh sách câu bị trống hoặc trùng.");
        RuleFor(r => r.PoolRules).Must(p => p is null || p.OfType<PoolRuleScoreInput>().Select(x => x.PoolRuleId).Distinct().Count() == p.Count)
            .WithErrorCode(ErrorCodes.ValidationFailed).WithMessage("Danh sách quy tắc pool bị trống hoặc trùng.");
        RuleForEach(r => r.Questions).ChildRules(question =>
            question.RuleFor(q => q!.Score).Must(s => s is { } score && ExamScore.IsValid(score))
                .WithErrorCode(ErrorCodes.ScoreInvalid).WithMessage(ExamRules.ScoreMessage));
        RuleForEach(r => r.PoolRules).ChildRules(rule =>
            rule.RuleFor(p => p!.ScorePerQuestion).Must(s => s is { } score && ExamScore.IsValid(score))
                .WithErrorCode(ErrorCodes.ScoreInvalid).WithMessage(ExamRules.ScoreMessage));
    }
}

public sealed class MatrixDrawRequestValidator : AbstractValidator<MatrixDrawRequest>
{
    public MatrixDrawRequestValidator()
    {
        RuleFor(r => r.Mode).IsInEnum()
            .WithErrorCode("MODE_INVALID").WithMessage("Chế độ bốc không hợp lệ.");

        When(r => r.Topics != null && r.Topics.Count > 0, () =>
        {
            RuleForEach(r => r.Topics!).ChildRules(topic =>
            {
                topic.RuleFor(t => t.Level1Count).GreaterThanOrEqualTo(0)
                    .WithErrorCode("LEVEL1_COUNT_INVALID").WithMessage("Số câu Mức 1 không được âm.");
                topic.RuleFor(t => t.Level2Count).GreaterThanOrEqualTo(0)
                    .WithErrorCode("LEVEL2_COUNT_INVALID").WithMessage("Số câu Mức 2 không được âm.");
                topic.RuleFor(t => t.Level3Count).GreaterThanOrEqualTo(0)
                    .WithErrorCode("LEVEL3_COUNT_INVALID").WithMessage("Số câu Mức 3 không được âm.");
                topic.RuleFor(t => t.Level4Count).GreaterThanOrEqualTo(0)
                    .WithErrorCode("LEVEL4_COUNT_INVALID").WithMessage("Số câu Mức 4 không được âm.");
                topic.RuleFor(t => t.Level5Count).GreaterThanOrEqualTo(0)
                    .WithErrorCode("LEVEL5_COUNT_INVALID").WithMessage("Số câu Mức 5 không được âm.");
                topic.RuleFor(t => t.Level6Count).GreaterThanOrEqualTo(0)
                    .WithErrorCode("LEVEL6_COUNT_INVALID").WithMessage("Số câu Mức 6 không được âm.");
                topic.RuleFor(t => t.Level7Count).GreaterThanOrEqualTo(0)
                    .WithErrorCode("LEVEL7_COUNT_INVALID").WithMessage("Số câu Mức 7 không được âm.");
                topic.RuleFor(t => t.Level8Count).GreaterThanOrEqualTo(0)
                    .WithErrorCode("LEVEL8_COUNT_INVALID").WithMessage("Số câu Mức 8 không được âm.");
                topic.RuleFor(t => t.Level9Count).GreaterThanOrEqualTo(0)
                    .WithErrorCode("LEVEL9_COUNT_INVALID").WithMessage("Số câu Mức 9 không được âm.");
                topic.RuleFor(t => t.Level10Count).GreaterThanOrEqualTo(0)
                    .WithErrorCode("LEVEL10_COUNT_INVALID").WithMessage("Số câu Mức 10 không được âm.");
                topic.RuleFor(t => t.ScorePerQuestion).Must(s => s is null || ExamScore.IsValid(s.Value))
                    .WithErrorCode(ErrorCodes.ScoreInvalid).WithMessage(ExamRules.ScoreMessage);
            });

            RuleFor(r => r).Must(r => r.Topics!.Sum(t => t.TotalCount) > 0)
                .WithErrorCode("TOTAL_COUNT_ZERO").WithMessage("Vui lòng chọn ít nhất 1 câu hỏi.")
                .WithName("totalCount");

            RuleFor(r => r).Must(r => r.Topics!.Sum(t => t.TotalCount) <= ExamVersion.MaxQuestions)
                .WithErrorCode("TOTAL_COUNT_EXCEEDED").WithMessage($"Tổng số câu bốc tối đa {ExamVersion.MaxQuestions}.")
                .WithName("totalCount");
        });

        When(r => r.Topics == null || r.Topics.Count == 0, () =>
        {
            RuleFor(r => r.Level1Count).GreaterThanOrEqualTo(0)
                .WithErrorCode("LEVEL1_COUNT_INVALID").WithMessage("Số câu Mức 1 không được âm.");
            RuleFor(r => r.Level2Count).GreaterThanOrEqualTo(0)
                .WithErrorCode("LEVEL2_COUNT_INVALID").WithMessage("Số câu Mức 2 không được âm.");
            RuleFor(r => r.Level3Count).GreaterThanOrEqualTo(0)
                .WithErrorCode("LEVEL3_COUNT_INVALID").WithMessage("Số câu Mức 3 không được âm.");
            RuleFor(r => r.Level4Count).GreaterThanOrEqualTo(0)
                .WithErrorCode("LEVEL4_COUNT_INVALID").WithMessage("Số câu Mức 4 không được âm.");
            RuleFor(r => r.Level5Count).GreaterThanOrEqualTo(0)
                .WithErrorCode("LEVEL5_COUNT_INVALID").WithMessage("Số câu Mức 5 không được âm.");
            RuleFor(r => r.Level6Count).GreaterThanOrEqualTo(0)
                .WithErrorCode("LEVEL6_COUNT_INVALID").WithMessage("Số câu Mức 6 không được âm.");
            RuleFor(r => r.Level7Count).GreaterThanOrEqualTo(0)
                .WithErrorCode("LEVEL7_COUNT_INVALID").WithMessage("Số câu Mức 7 không được âm.");
            RuleFor(r => r.Level8Count).GreaterThanOrEqualTo(0)
                .WithErrorCode("LEVEL8_COUNT_INVALID").WithMessage("Số câu Mức 8 không được âm.");
            RuleFor(r => r.Level9Count).GreaterThanOrEqualTo(0)
                .WithErrorCode("LEVEL9_COUNT_INVALID").WithMessage("Số câu Mức 9 không được âm.");
            RuleFor(r => r.Level10Count).GreaterThanOrEqualTo(0)
                .WithErrorCode("LEVEL10_COUNT_INVALID").WithMessage("Số câu Mức 10 không được âm.");

            RuleFor(r => r).Must(r => r.TotalCount > 0)
                .WithErrorCode("TOTAL_COUNT_ZERO").WithMessage("Vui lòng chọn ít nhất 1 câu hỏi.")
                .WithName("totalCount");

            RuleFor(r => r).Must(r => r.TotalCount <= ExamVersion.MaxQuestions)
                .WithErrorCode("TOTAL_COUNT_EXCEEDED").WithMessage($"Tổng số câu bốc tối đa {ExamVersion.MaxQuestions}.")
                .WithName("totalCount");
        });

        RuleFor(r => r.ScorePerQuestion)
            .Must(s => s is null || ExamScore.IsValid(s.Value))
            .WithErrorCode(ErrorCodes.ScoreInvalid).WithMessage(ExamRules.ScoreMessage);

        RuleFor(r => r.ScorePerQuestion).NotNull()
            .When(r => r.Mode == MatrixDrawMode.Pool)
            .WithErrorCode("SCORE_REQUIRED_FOR_POOL").WithMessage("Quy tắc pool yêu cầu nhập điểm mỗi câu.");

        RuleFor(r => r.Tag).MaximumLength(Question.MaxTagLength)
            .When(r => !string.IsNullOrEmpty(r.Tag))
            .WithErrorCode("TAG_TOO_LONG").WithMessage($"Tag tối đa {Question.MaxTagLength} ký tự.");
    }
}
