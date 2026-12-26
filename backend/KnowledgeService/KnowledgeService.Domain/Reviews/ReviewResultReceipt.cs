using KnowledgeService.Domain.Common;

namespace KnowledgeService.Domain.Reviews;

public sealed record ReviewResultReceipt(
    Guid SubmissionId,
    Guid ReviewPlanId,
    bool Duplicate,
    IReadOnlyList<AppliedMasteryChange> Changes,
    DateTimeOffset AppliedAt,
    int IgnoredEvidenceCount = 0,
    string AlgorithmVersion = KnowledgeAlgorithmVersions.Mastery);
