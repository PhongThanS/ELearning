using ELearning.Domain.Common;
using ELearning.Domain.Enums;

namespace ELearning.Domain.Exams;

/// <summary>
/// Tiêu chí chọn câu ứng viên từ ngân hàng; tiêu chí để trống thì không lọc theo tiêu chí đó. Có
/// <paramref name="QuestionSetId"/> (ngân hàng nhỏ, D-81) mà không chọn loại câu thì bỏ qua câu tự luận.
/// </summary>
public sealed record PoolRuleCriteria(
    IReadOnlyList<Guid> CategoryIds,
    IReadOnlyList<QuestionDifficulty> Difficulties,
    IReadOnlyList<string> Tags,
    QuestionType? QuestionType,
    Guid? QuestionSetId = null);

/// <summary>
/// Quy tắc pool ngẫu nhiên của một version (docs/02-nghiep-vu.md mục 4.8): mỗi lượt thi bốc ngẫu nhiên
/// <see cref="DrawCount"/> câu trong các câu ứng viên đã snapshot (ExamQuestions có PoolRuleId = Id).
/// </summary>
public sealed class ExamPoolRule : Entity
{
    /// <summary>Số câu ứng viên tối đa được snapshot cho một quy tắc.</summary>
    public const int MaxCandidates = 500;

    private ExamPoolRule()
    {
    }

    internal ExamPoolRule(Guid versionId, int ruleOrder, PoolRuleCriteria criteria, int drawCount, decimal scorePerQuestion)
    {
        // Id sinh ngay để câu ứng viên tham chiếu được trước khi EF theo dõi entity
        Id = Guid.CreateVersion7();
        ExamVersionId = versionId;
        RuleOrder = ruleOrder;
        CategoryIds = [.. criteria.CategoryIds.Distinct()];
        Difficulties = [.. criteria.Difficulties.Distinct().Order()];
        Tags = [.. Questions.Question.NormalizeTags(criteria.Tags).Order(StringComparer.Ordinal)];
        if (Tags.Length > Questions.Question.MaxTags || Array.Exists(Tags, t => t.Length > Questions.Question.MaxTagLength))
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, $"Tối đa {Questions.Question.MaxTags} tag, mỗi tag tối đa {Questions.Question.MaxTagLength} ký tự.");
        }

        QuestionType = criteria.QuestionType;
        QuestionSetId = criteria.QuestionSetId;

        if (drawCount is < 1 or > ExamVersion.MaxQuestions)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, $"Số câu bốc phải từ 1 đến {ExamVersion.MaxQuestions}.");
        }

        DrawCount = drawCount;
        SetScore(scorePerQuestion);
    }

    public Guid ExamVersionId { get; private set; }

    public int RuleOrder { get; private set; }

    /// <summary>Chuyên đề được lấy (D-61), kể cả chuyên đề con; rỗng = mọi chuyên đề.</summary>
    public Guid[] CategoryIds { get; private set; } = [];

    /// <summary>Mức độ được lấy (D-61); rỗng = mọi mức.</summary>
    public QuestionDifficulty[] Difficulties { get; private set; } = [];

    /// <summary>Tag được lấy (câu mang một trong các tag); rỗng = không lọc theo tag.</summary>
    public string[] Tags { get; private set; } = [];

    public QuestionType? QuestionType { get; private set; }

    /// <summary>Chỉ lấy câu của ngân hàng nhỏ này (D-81); null = cả ngân hàng.</summary>
    public Guid? QuestionSetId { get; private set; }

    public int DrawCount { get; private set; }

    public decimal ScorePerQuestion { get; private set; }

    public PoolRuleCriteria Criteria => new(CategoryIds, Difficulties, Tags, QuestionType, QuestionSetId);

    internal void SetScore(decimal scorePerQuestion)
    {
        if (!ExamScore.IsValid(scorePerQuestion))
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, $"Điểm mỗi câu phải {ExamScore.Rule}.");
        }

        ScorePerQuestion = scorePerQuestion;
    }

    internal ExamPoolRule CopyTo(Guid versionId) => new(versionId, RuleOrder, Criteria, DrawCount, ScorePerQuestion);
}
