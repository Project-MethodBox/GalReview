namespace KnowledgeService.Domain.Mastery;

/// <summary>
/// FSRS 四档评分。与 py-fsrs 的 Rating 同形：Again=1、Hard=2、Good=3、Easy=4。
/// </summary>
public enum FsrsRating
{
    Again = 1,
    Hard = 2,
    Good = 3,
    Easy = 4
}

/// <summary>
/// FSRS 卡状态机三态。枚举名与 Neo4j 属性、对拍金样里的取值逐字一致。
/// </summary>
public enum FsrsCardState
{
    Learning,
    Review,
    Relearning
}

/// <summary>
/// 一张 FSRS 卡：稳定性 S、难度 D、状态、到期时间与上次复习时间构成调度最小输入。
/// reps / lapses 沿用 SM-2 的既有计数，迁移时直接继承。
/// </summary>
public sealed record FsrsCard(
    double Stability,
    double Difficulty,
    FsrsCardState State,
    DateTimeOffset Due,
    DateTimeOffset? LastReview,
    int Repetitions,
    int Lapses)
{
    public static FsrsCard New(DateTimeOffset now) =>
        new(0, 0, FsrsCardState.Learning, now, null, 0, 0);
}

/// <summary>
/// 一次复习事件。字段与 Neo4j :ReviewLog 节点属性一一对应；
/// 末尾的身份字段在落库时才补齐，纯计算阶段留空即可。
/// 注意 Due 的口径：落库时 Due 表示“这次事件面对的到期日”
/// （复习日志=被这次复习消掉的原定到期日，改期日志=改期后的新到期日），
/// LastReview 表示实际作答时间，两者之差即逾期天数。
/// </summary>
public sealed record FsrsReviewLog(
    int? Rating,
    double Stability,
    double Difficulty,
    FsrsCardState State,
    DateTimeOffset Due,
    DateTimeOffset? LastReview,
    double ElapsedDays,
    double Retrievability,
    double IntervalDays,
    double DesiredRetention,
    bool Migrated,
    bool ScheduledAdjust,
    string Reason,
    string Kind,
    string ReviewLogId = "",
    Guid UserId = default,
    Guid PointId = default,
    Guid GraphId = default,
    Guid StudyProjectId = default,
    Guid PlanId = default,
    DateTimeOffset? CreatedAt = null,
    string? PlanPurpose = null)
{
    public string StateName => State.ToString();
}

/// <summary>
/// FSRS 调度器（profile fsrs-profile-v1）。
/// 本类是纯函数实现：输入卡与评分，输出新卡与复习日志，不做任何 IO。
/// 权重与公式逐条对齐 scripts/fsrs-reference/fsrs_reference.py，
/// 对拍误差要求：间隔 ≤ 0.01 天，稳定性 / 难度 ≤ 1e-6。
/// </summary>
public static class FsrsScheduler
{
    public const double Decay = -0.5;
    public const double Factor = 19.0 / 81.0;
    public const double MinimumStability = 0.1;
    public const double MinimumRetention = 0.8;
    public const double MaximumRetention = 0.97;
    public const double DefaultRetention = 0.9;
    public const double MaximumIntervalDays = 36500.0;

    private const double StepAgainDays = 10.0 / 1440.0;
    private const double StepHardDays = 1.0;
    private const double StepGoodDays = 1.0;
    private const double StepEasyDays = 4.0;

    private static readonly double[] Weights =
    {
        0.40255, 1.18385, 3.173, 15.69105,
        7.1949, 0.5345,
        1.4604, 0.0046,
        1.54575, 0.1192, 1.01925,
        1.9395, 0.11, 0.29605, 2.2698,
        0.2315, 2.9898,
        0.51655, 0.6621
    };

    /// <summary>
    /// 目标保留率钳到 [0.8, 0.97]。越界值不报错而是收敛到边界，
    /// 避免一个手滑的设置把整册的复习间隔算成负数。
    /// </summary>
    public static double ClampRetention(double desiredRetention) =>
        Math.Clamp(
            desiredRetention,
            MinimumRetention,
            MaximumRetention);

    /// <summary>
    /// 可提取性：按遗忘曲线随时间衰减，间隔越大掉得越快。
    /// </summary>
    public static double Retrievability(FsrsCard card, DateTimeOffset now)
    {
        if (card.LastReview is null)
        {
            return 0;
        }

        var elapsed = Math.Max(0, (now - card.LastReview.Value).TotalDays);
        return Retrievability(elapsed, card.Stability);
    }

    /// <summary>
    /// 预览某档评分会得到多长的间隔（按卡自身到期时刻计算）。
    /// </summary>
    public static double Interval(
        FsrsCard card,
        FsrsRating rating,
        double desiredRetention = DefaultRetention) =>
        Interval(card, rating, card.Due, desiredRetention);

    /// <summary>
    /// 预览某档评分在 now 时刻会得到多长的间隔。
    /// </summary>
    public static double Interval(
        FsrsCard card,
        FsrsRating rating,
        DateTimeOffset now,
        double desiredRetention = DefaultRetention)
    {
        var retention = ClampRetention(desiredRetention);
        if (card.LastReview is null)
        {
            return StepDays(rating);
        }

        var elapsed = Math.Max(0, (now - card.LastReview.Value).TotalDays);
        var retrievable = Retrievability(elapsed, card.Stability);
        if (IsShortTerm(card, elapsed))
        {
            return StepDays(rating);
        }

        if (rating == FsrsRating.Again)
        {
            return StepDays(FsrsRating.Again);
        }

        var difficulty = NextDifficulty(card.Difficulty, rating);
        var stability = StabilityAfterSuccess(
            card.Stability,
            difficulty,
            retrievable,
            rating);
        return IntervalForRetention(stability, retention);
    }

    /// <summary>
    /// 核心调度：复习一次，返回新卡与本次复习日志。
    /// </summary>
    public static (FsrsCard Card, FsrsReviewLog Log) Review(
        FsrsCard card,
        FsrsRating rating,
        DateTimeOffset now,
        double desiredRetention = DefaultRetention)
    {
        var retention = ClampRetention(desiredRetention);
        double stability;
        double difficulty;
        FsrsCardState state;
        int repetitions;
        int lapses;
        double elapsed;
        double retrievable;
        double interval;

        if (card.LastReview is null)
        {
            // 首答：直接用初始稳定性和初始难度，间隔走学习步长。
            elapsed = 0;
            retrievable = 0;
            stability = InitialStability(rating);
            difficulty = InitialDifficulty(rating);
            state = rating == FsrsRating.Again
                ? FsrsCardState.Relearning
                : FsrsCardState.Learning;
            repetitions = rating == FsrsRating.Again ? 0 : 1;
            lapses = rating == FsrsRating.Again ? 1 : 0;
            interval = StepDays(rating);
        }
        else
        {
            elapsed = Math.Max(0, (now - card.LastReview.Value).TotalDays);
            retrievable = Retrievability(elapsed, card.Stability);
            if (IsShortTerm(card, elapsed))
            {
                // 学习 / 重学阶段：只按评分微调难度，间隔仍走学习步长。
                stability = Math.Max(
                    MinimumStability,
                    card.Stability * Math.Exp(Weights[17] * ((int)rating - 3)));
                difficulty = Math.Clamp(
                    card.Difficulty +
                        (-Weights[6] * ((int)rating - 3)) *
                        (10.0 - card.Difficulty) / 9.0,
                    1.0,
                    10.0);
                state = rating == FsrsRating.Again
                    ? FsrsCardState.Relearning
                    : card.State;
                repetitions = card.Repetitions +
                    (rating >= FsrsRating.Hard ? 1 : 0);
                lapses = card.Lapses + (rating == FsrsRating.Again ? 1 : 0);
                interval = StepDays(rating);
            }
            else
            {
                difficulty = NextDifficulty(card.Difficulty, rating);
                if (rating == FsrsRating.Again)
                {
                    // 遗忘：稳定性按 post-lapse 公式重算，状态回到重学。
                    stability = StabilityAfterLapse(
                        card.Stability,
                        difficulty,
                        retrievable);
                    state = FsrsCardState.Relearning;
                    repetitions = card.Repetitions;
                    lapses = card.Lapses + 1;
                    interval = StepDays(FsrsRating.Again);
                }
                else
                {
                    stability = StabilityAfterSuccess(
                        card.Stability,
                        difficulty,
                        retrievable,
                        rating);
                    state = FsrsCardState.Review;
                    repetitions = card.Repetitions + 1;
                    lapses = card.Lapses;
                    interval = IntervalForRetention(stability, retention);
                }
            }
        }

        var due = now.AddDays(interval);
        var updated = new FsrsCard(
            stability,
            difficulty,
            state,
            due,
            now,
            repetitions,
            lapses);
        var log = new FsrsReviewLog(
            (int)rating,
            stability,
            difficulty,
            state,
            due,
            now,
            elapsed,
            retrievable,
            interval,
            retention,
            false,
            false,
            "FSRS:" + RatingName(rating),
            ReviewLogKinds.Review);
        return (updated, log);
    }

    /// <summary>
    /// SM-2 → FSRS 迁移（doc §6.3）。
    /// 稳定性直接取既有间隔，难度按 11/2 - EF 折算；
    /// reps &gt; 0 视为已经进入复习阶段，lapses 原样继承。
    /// </summary>
    public static FsrsCard MigrateFromSm2(
        int intervalDays,
        double easinessFactor,
        int repetitions,
        int lapses,
        DateTimeOffset due,
        DateTimeOffset? lastReview) =>
        new(
            Math.Max(MinimumStability, intervalDays),
            Math.Clamp(11.0 / 2.0 - easinessFactor, 1.0, 10.0),
            repetitions > 0 ? FsrsCardState.Review : FsrsCardState.Learning,
            due,
            lastReview,
            repetitions,
            lapses);

    public static string RatingName(FsrsRating rating) =>
        rating switch
        {
            FsrsRating.Again => "Again",
            FsrsRating.Hard => "Hard",
            FsrsRating.Good => "Good",
            FsrsRating.Easy => "Easy",
            _ => rating.ToString()
        };

    private static bool IsShortTerm(FsrsCard card, double elapsed) =>
        elapsed < 1.0 &&
        card.State is FsrsCardState.Learning or FsrsCardState.Relearning;

    private static double StepDays(FsrsRating rating) =>
        rating switch
        {
            FsrsRating.Again => StepAgainDays,
            FsrsRating.Hard => StepHardDays,
            FsrsRating.Good => StepGoodDays,
            FsrsRating.Easy => StepEasyDays,
            _ => StepGoodDays
        };

    private static double InitialStability(FsrsRating rating) =>
        Weights[(int)rating - 1];

    private static double InitialDifficulty(FsrsRating rating) =>
        Math.Clamp(
            Weights[4] - Math.Exp(Weights[5] * ((int)rating - 1)) + 1.0,
            1.0,
            10.0);

    private static double Retrievability(double elapsedDays, double stability)
    {
        if (stability <= 0)
        {
            return 0;
        }

        return Math.Pow(
            1.0 + Factor * Math.Max(0.0, elapsedDays) / stability,
            Decay);
    }

    private static double IntervalForRetention(
        double stability,
        double retention)
    {
        var clamped = ClampRetention(retention);
        var raw = stability / Factor *
            (Math.Pow(clamped, 1.0 / Decay) - 1.0);
        return Math.Clamp(raw, 1.0, MaximumIntervalDays);
    }

    private static double NextDifficulty(
        double difficulty,
        FsrsRating rating)
    {
        var damped = difficulty +
            (-Weights[6] * ((int)rating - 3)) * (10.0 - difficulty) / 9.0;
        var reverted = Weights[7] * InitialDifficulty(FsrsRating.Easy) +
            (1.0 - Weights[7]) * damped;
        return Math.Clamp(reverted, 1.0, 10.0);
    }

    private static double StabilityAfterSuccess(
        double stability,
        double difficulty,
        double retrievabilityAtReview,
        FsrsRating rating)
    {
        var hardPenalty = rating == FsrsRating.Hard ? Weights[15] : 1.0;
        var easyBonus = rating == FsrsRating.Easy ? Weights[16] : 1.0;
        var growth = 1.0 +
            Math.Exp(Weights[8]) *
            (11.0 - difficulty) *
            Math.Pow(stability, -Weights[9]) *
            (Math.Exp((1.0 - retrievabilityAtReview) * Weights[10]) - 1.0) *
            hardPenalty *
            easyBonus;
        return Math.Max(MinimumStability, stability * growth);
    }

    private static double StabilityAfterLapse(
        double stability,
        double difficulty,
        double retrievabilityAtReview)
    {
        var value = Weights[11] *
            Math.Pow(difficulty, -Weights[12]) *
            (Math.Pow(stability + 1.0, Weights[13]) - 1.0) *
            Math.Exp(Weights[14] * (1.0 - retrievabilityAtReview));
        return Math.Max(MinimumStability, value);
    }
}
