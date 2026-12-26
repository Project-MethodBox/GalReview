namespace PracticeService.Domain;

public enum PracticeQuestionKind { SingleChoice, FillBlank, TrueFalse, TermDefinition, Essay, Cloze }
public enum ProjectStatus { Active, Archived }
// PendingReview 追加在末尾：枚举在 Mongo 中按序号存储，插入中间会让历史数据的 Deleted 变成 PendingReview。
public enum QuestionStatus { Draft, Ready, Deleted, PendingReview }
// 复核状态：自动成题先落在待复核，接受后才进入正式题库。
public enum ReviewStatus { None, Pending, Accepted, Rejected }
// 研习册级复核策略：Auto 只拦门禁失败的题，Manual 让全部自动成题先进待复核。
public enum ProjectReviewMode { Auto, Manual }
public enum PracticeSessionMode { Random, SmartReview, Exam }
public enum PracticeSessionStatus { Created, Active, Completed, Abandoned }
public enum PracticeJobKind { QuestionGeneration, ExamImport }
public enum PracticeJobStatus { Queued, Running, Succeeded, PartiallySucceeded, Failed }
public enum PackageVisibility { Private, Unlisted, Public }
public enum GradingStatus { Decided, Abstained }
public enum RecallOutcome { Perfect, Correct, Partial, WrongRelated, NoRecall, Abstained }
public enum FacetVerdict { Entailed, Omitted, Contradicted, Indeterminate }

public sealed record StudyProject(
    Guid ProjectId, Guid OwnerUserId, string Name, string? SubjectCode,
    IReadOnlyList<Guid> MaterialIds, Guid? GraphId, Guid QuestionBankId,
    ProjectStatus Status, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    // 资料内容哈希（sha256，直接复用资料服务返回的校验值）：资料改版后据此判断旧题是否过期。
    public IReadOnlyList<MaterialSourceBinding> SourceBindings { get; init; } = [];
    public ProjectReviewMode ReviewMode { get; init; } = ProjectReviewMode.Auto;
}

/// <summary>研习册与资料的绑定：记录该资料当前的内容哈希与来源文件。</summary>
public sealed record MaterialSourceBinding(Guid MaterialId, string SourceHash, string? SourceFile, DateTimeOffset BoundAt);

public sealed record SourceReference(
    Guid MaterialId, long StartOffset, long EndOffset,
    string SourceMapVersion, string ExcerptChecksum);

public sealed record QuestionOption(string Id, string Text);

public sealed record PracticeQuestion(
    Guid QuestionId, Guid ProjectId, Guid QuestionBankId, PracticeQuestionKind Kind,
    string Prompt, IReadOnlyList<QuestionOption> Options, IReadOnlyList<string> CorrectAnswers,
    string? Explanation, decimal Score, int Difficulty, Guid? KnowledgePointId,
    IReadOnlyList<SourceReference> SourceReferences, QuestionStatus Status, int Version,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    // 引用三要素：渲染端只展示检索到的原文片段，不展示模型写的引用句。
    public CitationRef? Citation { get; init; }
    // 生成该题时资料的内容哈希；与当前哈希不一致时该题被标记为 stale。
    public string? SourceHash { get; init; }
    // 题目标记：evidence_warning（证据不足）、stale（资料已改版）、validator:<class>（校验器命中）等。
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public string? StaleReason { get; init; }
    // kind: "combination" 之类的题目标签，以及所在分区（"challenge" 为挑战分区）。
    public string? Tag { get; init; }
    public string? Partition { get; init; }
    public IReadOnlyList<Guid> CombinedKnowledgePointIds { get; init; } = [];
    // 数值题的可验算表达式，只允许安全文法的四则运算。
    public string? VerifyExpression { get; init; }
    public ReviewStatus ReviewStatus { get; init; } = ReviewStatus.None;
    public string? ReviewReason { get; init; }
    public DateTimeOffset? ReviewedAt { get; init; }
}

public sealed record FacetAssessment(string Claim, FacetVerdict Verdict, double EntailmentProbability,
    double NeutralProbability, double ContradictionProbability);

public sealed record PracticeAnswer(
    Guid AttemptId, Guid QuestionId, Guid IdempotencyKey, IReadOnlyList<string> Answer,
    bool? Correct, double? Similarity, int? Quality, decimal? AwardedScore,
    int ResponseTimeMs, int AttemptNumber, string AnswerJudgeVersion, DateTimeOffset AnsweredAt)
{
    public GradingStatus GradingStatus { get; init; } = GradingStatus.Decided;
    public RecallOutcome Outcome { get; init; } = RecallOutcome.NoRecall;
    public string? AbstainReason { get; init; }
    public IReadOnlyList<FacetAssessment> Facets { get; init; } = [];
}

public sealed record PracticeSession(
    Guid SessionId, Guid OwnerUserId, Guid ProjectId, Guid QuestionBankId,
    PracticeSessionMode Mode, Guid? ReviewPlanId, string? SnapshotVersion, Guid? ExamPaperId,
    IReadOnlyList<Guid> QuestionIds, IReadOnlyList<PracticeAnswer> Answers,
    int? DurationSeconds, int Seed, PracticeSessionStatus Status,
    Guid? CompletionIdempotencyKey, Guid? ResultId,
    DateTimeOffset CreatedAt, DateTimeOffset? StartedAt, DateTimeOffset? CompletedAt)
{
    // 被跳过的题目：跳过后同一知识点可以再次请求新会话。
    public IReadOnlyList<Guid> SkippedQuestionIds { get; init; } = [];
    // 证据类型：review 计入掌握度，extra 是额外练习（如错题轮），不改难度与稳定度。
    public string EvidenceKind { get; init; } = "review";
    // 所属错题轮；错题轮会话的证据一律按 extra 提交。
    public Guid? WrongQuestionRoundId { get; init; }
}

public sealed record ExamPaper(
    Guid ExamPaperId, Guid OwnerUserId, Guid ProjectId, string Title,
    IReadOnlyList<Guid> QuestionIds, int DurationSeconds, int Seed,
    decimal TotalScore, DateTimeOffset CreatedAt);

public sealed record PlanGraphPoint(
    Guid KnowledgePointId,
    Guid ChapterId,
    string Title,
    string Summary,
    IReadOnlyList<string> Tags,
    double Weight,
    IReadOnlyList<Guid> CoversPointIds,
    IReadOnlyList<KnowledgePointSource>? SourceReferences = null);
public sealed record KnowledgePointSource(Guid MaterialId, long StartOffset, long EndOffset);
public sealed record PlanGraphSnapshot(
    Guid ReviewPlanId,
    string SnapshotVersion,
    Guid GraphId,
    Guid OwnerUserId,
    string Status,
    string AlgorithmVersion,
    IReadOnlyList<PlanGraphPoint> Points);
public sealed record PracticeJobDiagnostic(Guid? MaterialId, string Code, string Message, bool Retryable);
public sealed record PracticeJob(
    Guid JobId, Guid OwnerUserId, Guid ProjectId, Guid IdempotencyKey, string PayloadHash, PracticeJobKind Kind,
    PracticeJobStatus Status, double Progress, int CreatedCount, IReadOnlyList<PracticeJobDiagnostic> Diagnostics,
    DateTimeOffset CreatedAt, DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt)
{
    // 成题任务阶段：parsed → grounded → generated → verified → published；门禁不过不会到 published。
    public QuestionTaskStage Stage { get; init; } = QuestionTaskStage.Parsed;
}
public sealed record MaterialText(Guid MaterialId, Guid OwnerUserId, string Text, string TextChecksum, string SourceMapVersion)
{
    // 规范化文本对应的来源片段，用于页级覆盖审计与引用页码。
    public IReadOnlyList<MaterialTextSpan> Spans { get; init; } = [];
    // 文档块（段落/图片等），用于判断某页是纯图还是无文字层。
    public IReadOnlyList<MaterialTextBlock> Blocks { get; init; } = [];
    // 资料原始文件名；内部契约未提供时为空。
    public string? SourceFile { get; init; }
}
public sealed record MaterialTextSpan(long StartOffset, long EndOffset, int? PageNumber, string? SourceLabel);
public sealed record MaterialTextBlock(string Kind, long StartOffset, long EndOffset, int? PageNumber);
public sealed record SharedPracticePackage(
    Guid PackageId, Guid OwnerUserId, Guid SourceProjectId, string Version, string Title, string? SubjectCode,
    PackageVisibility Visibility, string ContentSha256, long SizeBytes, long DownloadCount,
    DateTimeOffset CreatedAt, DateTimeOffset? WithdrawnAt);

public sealed class PracticeDomainException(int statusCode, string code, string message, object? details = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
    public object Details { get; } = details ?? new { };
}
