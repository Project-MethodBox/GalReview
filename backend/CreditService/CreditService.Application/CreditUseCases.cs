using CreditService.Domain;
using MediatR;

namespace CreditService.Application;

public interface ICreditRepository
{
    CreditAccount Provision(Guid userId);
    /// <summary>批量惰性开通并读取账户；缺失账户按初始额度创建。顺序与 userIds 一致。</summary>
    IReadOnlyList<CreditAccount> ProvisionMany(IReadOnlyList<Guid> userIds);
    CreditAccount? GetAccount(Guid userId);
    void DeleteAccount(Guid userId);
    (CreditAccount Account, RedemptionCode Code) Redeem(Guid userId, string code);
    IReadOnlyList<RedemptionCode> ListCodes();
    IReadOnlyList<RedemptionCode> CreateCodes(Guid adminUserId, int count, long creditUnits, DateTimeOffset? expiresAt);
    bool RevokeCode(Guid codeId);
    CreditReservation Reserve(Guid userId, Guid operationId, string operationType, long estimatedUnits);
    CreditReservation Settle(Guid operationId, long actualUnits);
    CreditReservation Release(Guid operationId);
    /// <summary>
    /// 把创建时间早于「仓储时钟当前时间 − <paramref name="ttl"/>」且仍为 HELD 的预授权全部释放，
    /// 并为每条写一笔 <see cref="CreditPolicy.ReservationExpiredEntryType"/> ledger。
    /// 截止点由仓储用自己的时钟计算，保证与其写入的 created_at 同源。
    /// 返回被释放的预授权。调用方补偿路径已覆盖常规失败；本操作是 TTL 兜底。
    /// </summary>
    IReadOnlyList<CreditReservation> ExpireHeld(TimeSpan ttl);
    /// <summary>按状态列出预授权（按创建时间倒序，最多 <paramref name="limit"/> 条），供运维排查悬挂额度。</summary>
    IReadOnlyList<CreditReservation> ListReservations(ReservationStatus? status, int limit);
}

public sealed record CreditBalance(Guid UserId, decimal Balance, decimal Available, decimal Held, DateTimeOffset UpdatedAt)
{
    public static CreditBalance From(CreditAccount account) => new(account.UserId, CreditPolicy.ToCredits(account.BalanceUnits),
        CreditPolicy.ToCredits(account.AvailableUnits), CreditPolicy.ToCredits(account.HeldUnits), account.UpdatedAt);
}
public sealed record RedemptionCodeView(Guid CodeId, string Code, decimal Credits, string Status, Guid? RedeemedBy, DateTimeOffset? RedeemedAt, DateTimeOffset? ExpiresAt, DateTimeOffset CreatedAt);
public sealed record ReservationView(Guid OperationId, string OperationType, decimal EstimatedCredits, decimal ActualCredits, string Status);

/// <summary>含归属与时间的预授权视图，供管理端排查悬挂额度。</summary>
public sealed record ReservationAuditView(Guid OperationId, Guid UserId, string OperationType, decimal EstimatedCredits,
    decimal ActualCredits, string Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>一轮 TTL 清理的结果。</summary>
public sealed record ExpirySweepResult(int ReleasedCount, long ReleasedUnits, IReadOnlyList<Guid> ReleasedOperationIds);

public sealed record ProvisionAccountCommand(Guid UserId) : IRequest<CreditBalance>;
public sealed record DeleteAccountCommand(Guid UserId) : IRequest;
public sealed record GetBalanceQuery(Guid UserId) : IRequest<CreditBalance>;
public sealed record GetBalancesQuery(IReadOnlyList<Guid> UserIds) : IRequest<IReadOnlyList<CreditBalance>>;
public sealed record RedeemCodeCommand(Guid UserId, string Code) : IRequest<CreditBalance>;
public sealed record ListCodesQuery : IRequest<IReadOnlyList<RedemptionCodeView>>;
public sealed record CreateCodeBatchCommand(Guid AdminUserId, int Count, decimal CreditsPerCode, DateTimeOffset? ExpiresAt) : IRequest<IReadOnlyList<RedemptionCodeView>>;
public sealed record RevokeCodeCommand(Guid CodeId) : IRequest;
public sealed record ReserveCreditsCommand(Guid UserId, Guid OperationId, string OperationType, long EstimatedTokenUnits) : IRequest<ReservationView>;
public sealed record SettleCreditsCommand(Guid OperationId, long ActualTokenUnits) : IRequest<ReservationView>;
public sealed record ReleaseCreditsCommand(Guid OperationId) : IRequest<ReservationView>;
public sealed record ExpireStaleReservationsCommand(TimeSpan HeldTtl) : IRequest<ExpirySweepResult>;
public sealed record ListReservationsQuery(string? Status, int? Limit) : IRequest<IReadOnlyList<ReservationAuditView>>;

public sealed class CreditHandlers(ICreditRepository repository) :
    IRequestHandler<ProvisionAccountCommand, CreditBalance>, IRequestHandler<DeleteAccountCommand>,
    IRequestHandler<GetBalanceQuery, CreditBalance>, IRequestHandler<GetBalancesQuery, IReadOnlyList<CreditBalance>>,
    IRequestHandler<RedeemCodeCommand, CreditBalance>,
    IRequestHandler<ListCodesQuery, IReadOnlyList<RedemptionCodeView>>,
    IRequestHandler<CreateCodeBatchCommand, IReadOnlyList<RedemptionCodeView>>, IRequestHandler<RevokeCodeCommand>,
    IRequestHandler<ReserveCreditsCommand, ReservationView>, IRequestHandler<SettleCreditsCommand, ReservationView>,
    IRequestHandler<ReleaseCreditsCommand, ReservationView>, IRequestHandler<ExpireStaleReservationsCommand, ExpirySweepResult>,
    IRequestHandler<ListReservationsQuery, IReadOnlyList<ReservationAuditView>>
{
    public Task<CreditBalance> Handle(ProvisionAccountCommand request, CancellationToken ct) => Task.FromResult(CreditBalance.From(repository.Provision(request.UserId)));
    public Task Handle(DeleteAccountCommand request, CancellationToken ct) { repository.DeleteAccount(request.UserId); return Task.CompletedTask; }
    // Provision is idempotent. Lazily provisioning here migrates users created
    // before CreditService was deployed without requiring a cross-database scan.
    public Task<CreditBalance> Handle(GetBalanceQuery request, CancellationToken ct) => Task.FromResult(CreditBalance.From(repository.Provision(request.UserId)));
    public Task<IReadOnlyList<CreditBalance>> Handle(GetBalancesQuery request, CancellationToken ct)
    {
        var distinct = request.UserIds.Distinct().ToArray();
        if (distinct.Length == 0) return Task.FromResult<IReadOnlyList<CreditBalance>>([]);
        var accounts = repository.ProvisionMany(distinct);
        return Task.FromResult<IReadOnlyList<CreditBalance>>(accounts.Select(CreditBalance.From).ToArray());
    }
    public Task<CreditBalance> Handle(RedeemCodeCommand request, CancellationToken ct)
    {
        repository.Provision(request.UserId);
        var code = NormalizeCode(request.Code); var result = repository.Redeem(request.UserId, code); return Task.FromResult(CreditBalance.From(result.Account));
    }
    public Task<IReadOnlyList<RedemptionCodeView>> Handle(ListCodesQuery request, CancellationToken ct) => Task.FromResult<IReadOnlyList<RedemptionCodeView>>(repository.ListCodes().Select(View).ToArray());
    public Task<IReadOnlyList<RedemptionCodeView>> Handle(CreateCodeBatchCommand request, CancellationToken ct)
    {
        if (request.Count is < 1 or > 1000) throw new CreditDomainException(400, "VALIDATION_ERROR", "批量数量必须在 1 到 1000 之间。");
        if (request.ExpiresAt is not null && request.ExpiresAt <= DateTimeOffset.UtcNow) throw new CreditDomainException(400, "VALIDATION_ERROR", "过期时间必须晚于当前时间。");
        var units = CreditPolicy.ToUnits(request.CreditsPerCode);
        return Task.FromResult<IReadOnlyList<RedemptionCodeView>>(repository.CreateCodes(request.AdminUserId, request.Count, units, request.ExpiresAt).Select(View).ToArray());
    }
    public Task Handle(RevokeCodeCommand request, CancellationToken ct)
    {
        if (!repository.RevokeCode(request.CodeId)) throw NotFound(); return Task.CompletedTask;
    }
    public Task<ReservationView> Handle(ReserveCreditsCommand request, CancellationToken ct)
    {
        if (request.EstimatedTokenUnits <= 0 || request.EstimatedTokenUnits > 10_000_000_000) throw new CreditDomainException(400, "VALIDATION_ERROR", "estimatedTokenUnits 超出允许范围。");
        if (string.IsNullOrWhiteSpace(request.OperationType) || request.OperationType.Length > 64) throw new CreditDomainException(400, "VALIDATION_ERROR", "operationType 格式不正确。");
        repository.Provision(request.UserId);
        return Task.FromResult(View(repository.Reserve(request.UserId, request.OperationId, request.OperationType.Trim().ToUpperInvariant(), request.EstimatedTokenUnits)));
    }
    public Task<ReservationView> Handle(SettleCreditsCommand request, CancellationToken ct)
    {
        if (request.ActualTokenUnits < 0 || request.ActualTokenUnits > 10_000_000_000) throw new CreditDomainException(400, "VALIDATION_ERROR", "actualTokenUnits 超出允许范围。");
        return Task.FromResult(View(repository.Settle(request.OperationId, request.ActualTokenUnits)));
    }
    public Task<ReservationView> Handle(ReleaseCreditsCommand request, CancellationToken ct)
    {
        try
        {
            return Task.FromResult(View(repository.Release(request.OperationId)));
        }
        catch
        {
            CreditServiceMetrics.RecordReleaseFailure();
            throw;
        }
    }
    public Task<ExpirySweepResult> Handle(ExpireStaleReservationsCommand request, CancellationToken ct)
    {
        if (request.HeldTtl <= TimeSpan.Zero) throw new CreditDomainException(400, "VALIDATION_ERROR", "heldTtl 必须为正。");
        var released = repository.ExpireHeld(request.HeldTtl);
        CreditServiceMetrics.RecordExpiredReservations(released.Count);
        long units = 0; var ids = new List<Guid>(released.Count);
        foreach (var reservation in released) { units += reservation.EstimatedUnits; ids.Add(reservation.OperationId); }
        return Task.FromResult(new ExpirySweepResult(released.Count, units, ids));
    }
    public Task<IReadOnlyList<ReservationAuditView>> Handle(ListReservationsQuery request, CancellationToken ct)
    {
        if (request.Limit is < 1 or > 1000) throw new CreditDomainException(400, "VALIDATION_ERROR", "limit 必须在 1 到 1000 之间。");
        ReservationStatus? status = null;
        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            if (!Enum.TryParse<ReservationStatus>(request.Status.Trim(), ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
                throw new CreditDomainException(400, "VALIDATION_ERROR", "status 必须是 HELD、SETTLED 或 RELEASED。");
            status = parsed;
        }
        return Task.FromResult<IReadOnlyList<ReservationAuditView>>(repository.ListReservations(status, request.Limit.Value).Select(AuditView).ToArray());
    }
    private static string NormalizeCode(string value) => string.IsNullOrWhiteSpace(value) || value.Trim().Length > 48 ? throw new CreditDomainException(400, "VALIDATION_ERROR", "兑换码格式不正确。") : value.Trim().ToUpperInvariant();
    private static CreditDomainException NotFound() => new(404, "RESOURCE_NOT_FOUND", "资源不存在。");
    private static RedemptionCodeView View(RedemptionCode x) => new(x.CodeId, x.Code, CreditPolicy.ToCredits(x.CreditUnits), x.Status.ToString().ToUpperInvariant(), x.RedeemedBy, x.RedeemedAt, x.ExpiresAt, x.CreatedAt);
    private static ReservationView View(CreditReservation x) => new(x.OperationId, x.OperationType, CreditPolicy.ToCredits(x.EstimatedUnits), CreditPolicy.ToCredits(x.ActualUnits), x.Status.ToString().ToUpperInvariant());
    private static ReservationAuditView AuditView(CreditReservation x) => new(x.OperationId, x.UserId, x.OperationType, CreditPolicy.ToCredits(x.EstimatedUnits), CreditPolicy.ToCredits(x.ActualUnits), x.Status.ToString().ToUpperInvariant(), x.CreatedAt, x.UpdatedAt);
}
