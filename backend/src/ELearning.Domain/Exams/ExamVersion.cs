using ELearning.Domain.Common;
using ELearning.Domain.Enums;
using ELearning.Domain.Questions;

namespace ELearning.Domain.Exams;

/// <summary>Cấu hình chấm điểm / tính giờ / hiển thị của một version (D-03, D-09).</summary>
public sealed record VersionSettings(
    int DurationMinutes,
    decimal? PassPercentage,
    ScoreVisibility ScoreVisibility,
    ReviewPolicy ReviewPolicy,
    bool ShuffleQuestions = false,
    bool ShuffleOptions = false,
    bool HintsEnabled = true,
    int? MaxHints = null,
    EssayGradingMode EssayGradingMode = EssayGradingMode.None);

/// <summary>Một lỗi chặn publish; Field để UI dẫn tới đúng bước.</summary>
public sealed record PublishIssue(string Code, string Message, string? Field = null);

/// <summary>
/// Phiên bản đề: bất biến sau khi publish (D-03, D-04).
/// Câu hỏi được copy vào ExamQuestions ngay khi thêm vào bản nháp (D-02).
/// </summary>
public sealed class ExamVersion : Entity, IHasRowVersion
{
    public const int MinDuration = 0;
    public const int MaxDuration = 600;
    public const int MaxQuestions = 500;

    /// <summary>Số câu tối đa liệt kê trong lỗi SCORE_MISSING.</summary>
    private const int MaxListedQuestions = 10;

    private const string VariantShortageCode = "POOL_VARIANT_SHORTAGE";

    private readonly List<ExamQuestion> _questions = [];
    private readonly List<ExamPoolRule> _poolRules = [];

    private ExamVersion()
    {
    }

    public Guid ExamId { get; private set; }

    public int VersionNumber { get; private set; }

    public ExamVersionStatus Status { get; private set; }

    public int DurationMinutes { get; private set; }

    public decimal? PassPercentage { get; private set; }

    public ScoreVisibility ScoreVisibility { get; private set; }

    public ReviewPolicy ReviewPolicy { get; private set; }

    public bool ShuffleQuestions { get; private set; }

    public bool ShuffleOptions { get; private set; }

    /// <summary>Cho học viên xem gợi ý khi xem lại bài của đề luyện (D-62).</summary>
    public bool HintsEnabled { get; private set; }

    /// <summary>Số câu được mở gợi ý mỗi lượt thi (D-62); null = hiện hết, không cần mở.</summary>
    public int? MaxHints { get; private set; }

    /// <summary>Cách tính điểm câu tự luận (D-80), áp dụng cho cả đề luyện (D-93); đề luyện cá nhân luôn là NONE.</summary>
    public EssayGradingMode EssayGradingMode { get; private set; } = EssayGradingMode.None;

    public int? QuestionCount { get; private set; }

    public decimal? MaxScore { get; private set; }

    public DateTime? PublishedAt { get; private set; }

    public Guid? PublishedBy { get; private set; }

    public DateTime? ArchivedAt { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTime CreatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<ExamQuestion> Questions => _questions;

    public IReadOnlyCollection<ExamPoolRule> PoolRules => _poolRules;

    /// <summary>Câu cố định: lượt thi nào cũng có.</summary>
    public IEnumerable<ExamQuestion> FixedQuestions => _questions.Where(q => q.PoolRuleId is null);

    /// <summary>Số câu mỗi lượt thi: câu cố định + số câu bốc của mọi quy tắc pool.</summary>
    public int EffectiveQuestionCount => FixedQuestions.Count() + _poolRules.Sum(r => r.DrawCount);

    /// <summary>
    /// Tổng điểm tối đa: câu tự luận, cố định hay bốc bằng quy tắc loại Tự luận, chỉ tính khi giáo viên chấm tay (D-70, D-80).
    /// </summary>
    public decimal EffectiveMaxScore =>
        FixedQuestions.Sum(q => q.CountedScore(EssayGradingMode))
        + _poolRules.Where(r => r.QuestionType != QuestionType.Essay || EssayGradingMode == EssayGradingMode.Manual).Sum(r => r.DrawCount * r.ScorePerQuestion);

    public IEnumerable<ExamQuestion> PoolCandidates(Guid poolRuleId) => _questions.Where(q => q.PoolRuleId == poolRuleId);

    /// <summary>
    /// Bộ câu cho một lượt thi: câu cố định theo thứ tự trong đề, sau đó với mỗi quy tắc pool (theo thứ tự
    /// quy tắc) bốc ngẫu nhiên DrawCount câu trong các câu ứng viên đã snapshot. Không có hai câu bốc cùng nhóm biến thể
    /// hoặc cùng nhóm với câu cố định (D-106); chỉ khi không xếp đủ mới bốc thêm câu cùng nhóm, để học viên luôn vào thi được.
    /// </summary>
    /// <param name="allowPartial">Xem trước bản nháp: pool thiếu câu thì bốc hết số đang có thay vì báo lỗi.</param>
    public IReadOnlyList<ExamQuestion> DrawQuestions(Random random, bool allowPartial = false)
    {
        ArgumentNullException.ThrowIfNull(random);
        var selected = FixedQuestions.OrderBy(q => q.QuestionOrder).ToList();
        var rules = _poolRules.OrderBy(r => r.RuleOrder).ToList();
        var picked = PickDistinctVariants(rules, random);
        for (var i = 0; i < rules.Count; i++)
        {
            var candidates = PoolCandidates(rules[i].Id).ToArray();
            if (candidates.Length < rules[i].DrawCount && !allowPartial)
            {
                throw new DomainException(DomainErrorCodes.InvalidExam, $"Quy tắc pool {rules[i].RuleOrder} không đủ câu ứng viên.");
            }

            selected.AddRange(picked[i]);
            var missing = rules[i].DrawCount - picked[i].Count;
            if (missing > 0)
            {
                var rest = candidates.Except(picked[i]).ToArray();
                random.Shuffle(rest);
                selected.AddRange(rest.Take(missing));
            }
        }

        return selected;
    }

    /// <summary>Số câu ứng viên khác nhóm biến thể mà quy tắc còn dùng được, đã trừ các nhóm có câu cố định (D-106).</summary>
    public int DistinctVariantCount(Guid poolRuleId) =>
        VariantGroupDraw.Pick([new DrawDemand<ExamQuestion>([.. PoolCandidates(poolRuleId)], int.MaxValue)], q => q.VariantGroupId, FixedVariantGroups(), random: null)[0].Count;

    /// <summary>
    /// Số câu còn thiếu vì trùng nhóm biến thể khi xếp mọi quy tắc pool cùng lúc (D-106). Không tính số câu ứng viên còn thiếu,
    /// lỗi đó báo riêng (POOL_TOO_SMALL).
    /// </summary>
    public int PoolVariantShortage()
    {
        var rules = _poolRules.OrderBy(r => r.RuleOrder).ToList();
        var picked = PickDistinctVariants(rules, random: null);
        return rules.Select((r, i) => Math.Min(r.DrawCount, PoolCandidates(r.Id).Count()) - picked[i].Count).Sum();
    }

    private IReadOnlyList<IReadOnlyList<ExamQuestion>> PickDistinctVariants(List<ExamPoolRule> rules, Random? random) =>
        VariantGroupDraw.Pick(
            rules.Select(r => new DrawDemand<ExamQuestion>([.. PoolCandidates(r.Id).OrderBy(q => q.QuestionOrder)], r.DrawCount)).ToList(),
            q => q.VariantGroupId,
            FixedVariantGroups(),
            random);

    /// <summary>Nhóm biến thể đã có câu cố định trong đề.</summary>
    public IReadOnlySet<Guid> FixedVariantGroups() => FixedQuestions.Select(q => q.VariantGroupId).OfType<Guid>().ToHashSet();

    public bool IsDraft => Status == ExamVersionStatus.Draft;

    public VersionSettings Settings => new(DurationMinutes, PassPercentage, ScoreVisibility, ReviewPolicy, ShuffleQuestions, ShuffleOptions, HintsEnabled, MaxHints, EssayGradingMode);

    public static ExamVersion CreateDraft(Guid examId, int versionNumber, VersionSettings settings, Guid createdBy, DateTime now)
    {
        var version = new ExamVersion
        {
            ExamId = examId,
            VersionNumber = versionNumber,
            Status = ExamVersionStatus.Draft,
            CreatedBy = createdBy,
            CreatedAt = now,
        };
        version.ApplySettings(settings);
        return version;
    }

    /// <summary>Tạo bản nháp mới copy cấu hình và câu hỏi của version này (cho version mới hoặc clone đề).</summary>
    public ExamVersion CopyAsDraft(Guid examId, int versionNumber, Guid createdBy, DateTime now)
    {
        var copy = CreateDraft(examId, versionNumber, Settings, createdBy, now);
        copy.CopyQuestionsFrom(this, now);
        return copy;
    }

    /// <summary>
    /// Sửa được chữ ở tab "Sửa nội dung" (D-79): chỉ khi mọi học viên gặp cùng bộ câu, cùng thứ tự (không xáo, không bốc ngẫu nhiên).
    /// </summary>
    public bool HasFixedLayout => !ShuffleQuestions && !ShuffleOptions && _poolRules.Count == 0;

    /// <summary>
    /// Sửa chữ của version đang publish (D-79): trả về bản nháp mới chép từ version này kèm chữ đã sửa. Version này không đổi (D-03).
    /// </summary>
    /// <param name="changes">Chữ mới theo Id câu của version này.</param>
    public ExamVersion ReviseText(int versionNumber, IReadOnlyDictionary<Guid, QuestionText> changes, Guid by, DateTime now)
    {
        if (Status != ExamVersionStatus.Published)
        {
            throw new DomainException(DomainErrorCodes.InvalidStateTransition, "Chỉ sửa được chữ của phiên bản đang dùng.");
        }

        if (!HasFixedLayout)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, "Không sửa được chữ khi đề có xáo câu, xáo đáp án hoặc câu bốc ngẫu nhiên.");
        }

        var copy = CopyAsDraft(ExamId, versionNumber, by, now);
        // Bản sao giữ nguyên thứ tự câu nên câu thứ i của bản sao ứng với câu thứ i ở đây
        foreach (var (source, target) in _questions.OrderBy(q => q.QuestionOrder).Zip(copy._questions))
        {
            if (changes.TryGetValue(source.Id, out var text))
            {
                target.ReviseText(text);
            }
        }

        return copy;
    }

    /// <summary>Thay cấu hình và danh sách câu hỏi của bản nháp này bằng bản sao từ version khác.</summary>
    public void CopyFrom(ExamVersion source, DateTime now)
    {
        EnsureDraft();
        ApplySettings(source.Settings);
        _questions.Clear();
        CopyQuestionsFrom(source, now);
    }

    private void CopyQuestionsFrom(ExamVersion source, DateTime now)
    {
        _poolRules.Clear();
        var ruleMap = new Dictionary<Guid, Guid>();
        foreach (var rule in source._poolRules.OrderBy(r => r.RuleOrder))
        {
            var copy = rule.CopyTo(Id);
            ruleMap[rule.Id] = copy.Id;
            _poolRules.Add(copy);
        }

        foreach (var question in source._questions.OrderBy(q => q.QuestionOrder))
        {
            var poolRuleId = question.PoolRuleId is { } oldRule ? ruleMap[oldRule] : (Guid?)null;
            _questions.Add(question.CopyTo(Id, _questions.Count + 1, now, poolRuleId));
        }
    }

    /// <summary>
    /// Đặt lại thứ tự theo danh sách Id đầy đủ của câu cố định. Câu ứng viên pool không có thứ tự
    /// hiển thị riêng nên được xếp sau, giữ nguyên thứ tự tương đối.
    /// </summary>
    public void Reorder(IReadOnlyList<Guid> examQuestionIds)
    {
        EnsureDraft();
        var fixedQuestions = FixedQuestions.ToList();
        if (examQuestionIds.Count != fixedQuestions.Count
            || examQuestionIds.Distinct().Count() != fixedQuestions.Count
            || !examQuestionIds.All(id => fixedQuestions.Exists(q => q.Id == id)))
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, "Danh sách sắp xếp phải chứa đúng và đủ các câu hỏi cố định của phiên bản.");
        }

        for (var i = 0; i < examQuestionIds.Count; i++)
        {
            _questions.Find(q => q.Id == examQuestionIds[i])!.SetOrder(i + 1);
        }

        var order = examQuestionIds.Count;
        foreach (var candidate in _questions.Where(q => q.PoolRuleId is not null).OrderBy(q => q.QuestionOrder).ToList())
        {
            candidate.SetOrder(++order);
        }
    }

    /// <summary>Bước 1 của sắp xếp: dời mọi thứ tự ra xa để tránh vi phạm unique (docs/10-bay-ky-thuat.md mục 8).</summary>
    public void ShiftOrdersForReorder()
    {
        EnsureDraft();
        _questions.ForEach(q => q.SetOrder(q.QuestionOrder + 100_000));
    }

    public void UpdateSettings(VersionSettings settings)
    {
        EnsureDraft();
        ApplySettings(settings);
    }

    /// <summary>Cập nhật chính sách xem lại bài (có thể mở sau khi thi xong).</summary>
    public void SetReviewPolicy(ReviewPolicy policy)
    {
        ReviewPolicy = policy;
    }

    /// <summary>
    /// Snapshot câu hỏi ngân hàng vào bản nháp (D-02). Trả về null nếu câu đã có trong version. Ngân hàng không có điểm
    /// (D-82): <paramref name="score"/> null thì câu ở trạng thái chưa có điểm và chặn publish.
    /// </summary>
    public ExamQuestion? AddQuestion(Question source, decimal? score, DateTime now)
    {
        EnsureDraft();
        if (_questions.Exists(q => q.SourceQuestionId == source.Id))
        {
            return null;
        }

        if (EffectiveQuestionCount >= MaxQuestions)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, $"Mỗi đề tối đa {MaxQuestions} câu hỏi.");
        }

        var order = _questions.Count == 0 ? 1 : _questions.Max(q => q.QuestionOrder) + 1;
        var question = ExamQuestion.Snapshot(Id, source, order, score, now);
        _questions.Add(question);
        return question;
    }

    public bool RemoveQuestion(Guid examQuestionId)
    {
        EnsureDraft();
        EnsureNotPoolCandidate(examQuestionId);
        return _questions.RemoveAll(q => q.Id == examQuestionId) > 0;
    }

    public void SetQuestionScore(Guid examQuestionId, decimal score)
    {
        EnsureDraft();
        EnsureNotPoolCandidate(examQuestionId);
        var question = _questions.Find(q => q.Id == examQuestionId)
            ?? throw new DomainException(DomainErrorCodes.InvalidExam, "Câu hỏi không thuộc phiên bản này.");
        question.SetScore(score);
    }

    /// <summary>
    /// Cân đối điểm (D-82): đặt điểm nhiều câu cố định và nhiều quy tắc pool một lần. Kiểm tra hết rồi mới ghi nên có
    /// một điểm sai thì không câu nào đổi. Đổi điểm quy tắc thì đổi luôn mọi câu ứng viên của quy tắc.
    /// </summary>
    public void SetScores(IReadOnlyDictionary<Guid, decimal> questionScores, IReadOnlyDictionary<Guid, decimal> poolRuleScores)
    {
        EnsureDraft();
        if (!questionScores.Values.Concat(poolRuleScores.Values).All(ExamScore.IsValid))
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, $"Điểm phải {ExamScore.Rule}.");
        }

        var questions = FixedQuestions.Where(q => questionScores.ContainsKey(q.Id)).ToList();
        if (questions.Count != questionScores.Count)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, "Có câu hỏi không phải câu cố định của phiên bản này.");
        }

        var rules = poolRuleScores.Keys.Select(FindPoolRule).ToList();
        questions.ForEach(q => q.SetScore(questionScores[q.Id]));
        foreach (var rule in rules)
        {
            rule.SetScore(poolRuleScores[rule.Id]);
            foreach (var candidate in PoolCandidates(rule.Id))
            {
                candidate.SetScore(rule.ScorePerQuestion);
            }
        }
    }

    /// <summary>
    /// Vị trí (từ 1, tính trong các câu cố định như trang soạn đề) của những câu chưa có điểm (D-82).
    /// </summary>
    public IReadOnlyList<int> MissingScorePositions() =>
        [.. FixedQuestions.OrderBy(q => q.QuestionOrder)
            .Select((q, index) => (Question: q, Position: index + 1))
            .Where(x => x.Question.IsMissingScore(EssayGradingMode))
            .Select(x => x.Position)];

    /// <summary>
    /// Thêm quy tắc pool và snapshot câu ứng viên (D-01, D-02). Câu đã có trong version (cố định hoặc thuộc
    /// quy tắc khác) bị loại để một lượt thi không gặp trùng câu.
    /// </summary>
    public ExamPoolRule AddPoolRule(PoolRuleCriteria criteria, int drawCount, decimal scorePerQuestion, IReadOnlyList<Question> candidates, DateTime now)
    {
        EnsureDraft();
        if (EffectiveQuestionCount + drawCount > MaxQuestions)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, $"Mỗi đề tối đa {MaxQuestions} câu hỏi.");
        }

        var order = _poolRules.Count == 0 ? 1 : _poolRules.Max(r => r.RuleOrder) + 1;
        var rule = new ExamPoolRule(Id, order, criteria, drawCount, scorePerQuestion);
        _poolRules.Add(rule);
        SnapshotCandidates(rule, candidates, now);
        return rule;
    }

    /// <summary>Snapshot lại câu ứng viên theo ngân hàng hiện tại (câu mới thêm / đã sửa / đã tắt).</summary>
    /// <param name="fixedGroups">
    /// Nhóm biến thể hiện tại của các câu cố định, theo Id câu gốc: câu bốc không được cùng nhóm với chúng nên cũng phải lấy
    /// lại. Chỉ đổi mã nhóm, nội dung câu cố định giữ nguyên.
    /// </param>
    public void RefreshPoolRule(
        Guid poolRuleId, IReadOnlyList<Question> candidates, DateTime now, IReadOnlyDictionary<Guid, Guid?>? fixedGroups = null)
    {
        EnsureDraft();
        var rule = FindPoolRule(poolRuleId);
        _questions.RemoveAll(q => q.PoolRuleId == rule.Id);
        SnapshotCandidates(rule, candidates, now);
        foreach (var question in FixedQuestions)
        {
            if (question.SourceQuestionId is { } sourceId && fixedGroups?.TryGetValue(sourceId, out var group) == true)
            {
                question.SetVariantGroup(group);
            }
        }
    }

    public void RemovePoolRule(Guid poolRuleId)
    {
        EnsureDraft();
        var rule = FindPoolRule(poolRuleId);
        _questions.RemoveAll(q => q.PoolRuleId == rule.Id);
        _poolRules.Remove(rule);
    }

    private ExamPoolRule FindPoolRule(Guid poolRuleId) =>
        _poolRules.Find(r => r.Id == poolRuleId)
            ?? throw new DomainException(DomainErrorCodes.InvalidExam, "Quy tắc pool không thuộc phiên bản này.");

    private void SnapshotCandidates(ExamPoolRule rule, IReadOnlyList<Question> candidates, DateTime now)
    {
        var fresh = candidates.Where(c => !_questions.Exists(q => q.SourceQuestionId == c.Id)).ToList();
        if (fresh.Count > ExamPoolRule.MaxCandidates)
        {
            throw new DomainException(
                DomainErrorCodes.InvalidExam,
                $"Quy tắc khớp {fresh.Count} câu, vượt quá {ExamPoolRule.MaxCandidates}. Hãy lọc thêm theo độ khó, tag hoặc loại câu.");
        }

        var order = _questions.Count == 0 ? 0 : _questions.Max(q => q.QuestionOrder);
        foreach (var source in fresh)
        {
            var question = ExamQuestion.Snapshot(Id, source, ++order, rule.ScorePerQuestion, now);
            question.AssignToPool(rule.Id);
            _questions.Add(question);
        }
    }

    private void EnsureNotPoolCandidate(Guid examQuestionId)
    {
        if (_questions.Exists(q => q.Id == examQuestionId && q.PoolRuleId is not null))
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, "Câu thuộc pool ngẫu nhiên được quản lý qua quy tắc pool.");
        }
    }

    /// <summary>Đồng bộ lại nội dung từ ngân hàng (D-02); điểm trong đề được giữ nguyên.</summary>
    public void SyncQuestion(Guid examQuestionId, Question source, DateTime now)
    {
        EnsureDraft();
        var question = _questions.Find(q => q.Id == examQuestionId)
            ?? throw new DomainException(DomainErrorCodes.InvalidExam, "Câu hỏi không thuộc phiên bản này.");
        question.RefreshFrom(source, now);
    }

    public void EnsureDraft()
    {
        if (!IsDraft)
        {
            throw new DomainException(DomainErrorCodes.VersionImmutable, "Phiên bản đã publish không thể chỉnh sửa.");
        }
    }

    /// <summary>Toàn bộ lỗi chặn publish (docs/02-nghiep-vu.md mục 4.5), không dừng ở lỗi đầu tiên.</summary>
    public IReadOnlyList<PublishIssue> ValidateForPublish(Exam exam, bool hasAssignments, DateTime now)
    {
        var issues = new List<PublishIssue>();
        if (!IsDraft)
        {
            issues.Add(new PublishIssue("VERSION_NOT_DRAFT", "Chỉ publish được phiên bản nháp."));
        }

        if (DurationMinutes is < MinDuration or > MaxDuration)
        {
            issues.Add(new PublishIssue("DURATION_INVALID", $"Thời lượng phải từ {MinDuration} đến {MaxDuration} phút.", "durationMinutes"));
        }

        if (EffectiveQuestionCount == 0)
        {
            issues.Add(new PublishIssue("NO_QUESTIONS", "Đề thi chưa có câu hỏi.", "questions"));
        }
        else if (EffectiveQuestionCount > MaxQuestions)
        {
            issues.Add(new PublishIssue("TOO_MANY_QUESTIONS", $"Mỗi đề tối đa {MaxQuestions} câu hỏi.", "questions"));
        }

        AddPoolIssues(issues);

        foreach (var question in _questions.OrderBy(q => q.QuestionOrder))
        {
            foreach (var error in Question.Validate(question.ToData()))
            {
                issues.Add(new PublishIssue("QUESTION_INVALID", $"Câu {question.QuestionOrder}: {error}", $"questions[{question.Id}]"));
            }
        }

        var missing = MissingScorePositions();
        if (missing.Count > 0)
        {
            var listed = string.Join(", ", missing.Take(MaxListedQuestions)) + (missing.Count > MaxListedQuestions ? "…" : string.Empty);
            issues.Add(new PublishIssue("SCORE_MISSING", $"Còn {missing.Count} câu chưa có điểm (câu {listed}).", "questions"));
        }

        // Thiếu điểm đã báo ở trên, không báo thêm lỗi thứ hai cho cùng nguyên nhân
        if (EffectiveMaxScore <= 0 && EffectiveQuestionCount > 0 && missing.Count == 0)
        {
            issues.Add(new PublishIssue("MAX_SCORE_ZERO", "Tổng điểm của đề phải lớn hơn 0.", "questions"));
        }

        if (exam.StartAt is { } start && exam.EndAt is { } end && start >= end)
        {
            issues.Add(new PublishIssue("SCHEDULE_INVALID", "Thời điểm bắt đầu phải trước thời điểm kết thúc.", "startAt"));
        }

        if (exam.EndAt is { } endAt && endAt <= now)
        {
            issues.Add(new PublishIssue("END_AT_IN_PAST", "Thời điểm kết thúc đã ở quá khứ.", "endAt"));
        }

        if (PassPercentage is < 0 or > 100)
        {
            issues.Add(new PublishIssue("PASS_PERCENTAGE_INVALID", "Tỉ lệ đạt phải từ 0 đến 100.", "passPercentage"));
        }

        if (exam.EndAt is null && (ReviewPolicy == ReviewPolicy.AfterExamEnd || ScoreVisibility == ScoreVisibility.AfterExamEnd))
        {
            issues.Add(new PublishIssue(
                "END_AT_REQUIRED", "Chính sách hiển thị \"sau khi đề đóng\" cần có thời điểm kết thúc.", "endAt"));
        }

        // Đề luyện cho làm lại không giới hạn và được xem đáp án ngay sau khi nộp (D-33)
        if (ReviewPolicy == ReviewPolicy.AfterSubmit && exam.MaxAttempts > 1 && !exam.IsPractice)
        {
            issues.Add(new PublishIssue(
                "REVIEW_AFTER_SUBMIT_WITH_RETAKES",
                "Không cho xem đáp án ngay sau khi nộp khi đề cho thi nhiều lượt.",
                "reviewPolicy"));
        }

        if (exam.AccessMode == AccessMode.Assigned && !hasAssignments)
        {
            issues.Add(new PublishIssue("NO_ASSIGNMENTS", "Đề giới hạn người thi nhưng chưa gán cho nhóm hoặc người nào.", "assignments"));
        }

        return issues;
    }

    /// <summary>Mỗi quy tắc một lỗi; từng quy tắc đều đủ mà xếp cả đề vẫn thiếu câu khác nhóm thì báo một lỗi chung (D-106).</summary>
    private void AddPoolIssues(List<PublishIssue> issues)
    {
        var everyRuleIsEnough = true;
        foreach (var rule in _poolRules.OrderBy(r => r.RuleOrder))
        {
            var available = PoolCandidates(rule.Id).Count();
            var distinct = available < rule.DrawCount ? 0 : DistinctVariantCount(rule.Id);
            if (distinct >= rule.DrawCount)
            {
                continue;
            }

            everyRuleIsEnough = false;
            issues.Add(available < rule.DrawCount
                ? new PublishIssue(
                    "POOL_TOO_SMALL",
                    $"Quy tắc pool {rule.RuleOrder} cần bốc {rule.DrawCount} câu nhưng chỉ có {available} câu ứng viên.",
                    $"poolRules[{rule.Id}]")
                : new PublishIssue(
                    VariantShortageCode,
                    $"Quy tắc pool {rule.RuleOrder} cần bốc {rule.DrawCount} câu nhưng chỉ có {distinct} câu khác nhóm biến thể, thiếu {rule.DrawCount - distinct} câu.",
                    $"poolRules[{rule.Id}]"));
        }

        if (everyRuleIsEnough && PoolVariantShortage() is > 0 and var shortage)
        {
            var needed = _poolRules.Sum(r => r.DrawCount);
            issues.Add(new PublishIssue(
                VariantShortageCode,
                $"Các quy tắc pool dùng chung nhóm biến thể: cần {needed} câu nhưng chỉ xếp được {needed - shortage} câu khác nhóm, thiếu {shortage} câu.",
                "poolRules"));
        }
    }

    public void Publish(Guid publishedBy, DateTime now)
    {
        EnsureDraft();
        Status = ExamVersionStatus.Published;
        QuestionCount = EffectiveQuestionCount;
        MaxScore = EffectiveMaxScore;
        PublishedAt = now;
        PublishedBy = publishedBy;
    }

    public void Archive(DateTime now)
    {
        if (Status != ExamVersionStatus.Published)
        {
            throw new DomainException(DomainErrorCodes.InvalidStateTransition, "Chỉ lưu trữ được phiên bản đang publish.");
        }

        Status = ExamVersionStatus.Archived;
        ArchivedAt = now;
    }

    private void ApplySettings(VersionSettings settings)
    {
        if (settings.DurationMinutes is < MinDuration or > MaxDuration)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, $"Thời lượng phải từ {MinDuration} đến {MaxDuration} phút.");
        }

        if (settings.PassPercentage is < 0 or > 100)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, "Tỉ lệ đạt phải từ 0 đến 100.");
        }

        DurationMinutes = settings.DurationMinutes;
        PassPercentage = settings.PassPercentage;
        ScoreVisibility = settings.ScoreVisibility;
        ReviewPolicy = settings.ReviewPolicy;
        ShuffleQuestions = settings.ShuffleQuestions;
        ShuffleOptions = settings.ShuffleOptions;
        if (settings.MaxHints is < 1 or > MaxQuestions)
        {
            throw new DomainException(DomainErrorCodes.InvalidExam, $"Số câu được xem gợi ý phải từ 1 đến {MaxQuestions}, hoặc để trống.");
        }

        HintsEnabled = settings.HintsEnabled;
        MaxHints = settings.HintsEnabled ? settings.MaxHints : null;
        EssayGradingMode = settings.EssayGradingMode;
    }
}
