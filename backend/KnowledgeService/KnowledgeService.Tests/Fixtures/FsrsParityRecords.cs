namespace KnowledgeService.Tests.Fixtures;

/// <summary>
/// 一条对拍用例：初始卡 + 固定评分下的三次连续复习。
/// 由 scripts/fsrs-reference/fsrs_reference.py 生成，字段顺序必须与生成器一致。
/// </summary>
internal sealed record FsrsParityCase(
    string Card,
    string Rating,
    double Stability,
    double Difficulty,
    string State,
    string Due,
    string? LastReview,
    int Repetitions,
    int Lapses,
    FsrsParityStep[] Steps);

/// <summary>
/// 一次连续复习的期望输出。
/// </summary>
internal sealed record FsrsParityStep(
    string ReviewedAt,
    int Rating,
    double Stability,
    double Difficulty,
    string State,
    double ElapsedDays,
    double Retrievability,
    double IntervalDays,
    string Due);

/// <summary>
/// 一条 SM-2 → FSRS 迁移金样。
/// </summary>
internal sealed record FsrsMigrationCase(
    int IntervalDays,
    double EasinessFactor,
    int Repetitions,
    int Lapses,
    double ExpectedStability,
    double ExpectedDifficulty,
    string ExpectedState);
