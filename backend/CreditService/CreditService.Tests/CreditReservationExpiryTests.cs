using CreditService.Application;
using CreditService.Domain;
using CreditService.Persistence;
using Xunit;

namespace CreditService.Tests;

/// <summary>
/// P2-1a 预授权 TTL 兜底：模拟「reserve 后调用方崩溃，无人结算/释放」，
/// 推进时钟越过 TTL 后由清理命令把 HELD 预授权自动释放。ledger 条目的持久化断言
/// 在 MySqlCreditRepository 中（需要真实 MySQL）；此处用 Memory 仓储验证领域语义。
/// </summary>
public sealed class CreditReservationExpiryTests
{
    private static (MemoryCreditRepository Repo, CreditHandlers Handlers, Action AdvanceClock) Create()
    {
        var now = new DateTimeOffset(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
        var repo = new MemoryCreditRepository(() => now);
        var handlers = new CreditHandlers(repo);
        return (repo, handlers, () => now = now.AddMinutes(1));
    }

    [Fact]
    public async Task Held_reservation_past_ttl_is_released_and_available_balance_restored()
    {
        var (repo, handlers, advance) = Create();
        var user = Guid.NewGuid();
        await handlers.Handle(new ProvisionAccountCommand(user), default);
        var op = Guid.NewGuid();
        await handlers.Handle(new ReserveCreditsCommand(user, op, "GAME_GENERATION", 60_000), default);
        Assert.Equal(0.4m, (await handlers.Handle(new GetBalanceQuery(user), default)).Available);

        // 调用方崩溃：无 Settle/Release。推进 25 小时后 TTL 清理
        for (var i = 0; i < 25 * 60; i++) advance();
        var result = await handlers.Handle(new ExpireStaleReservationsCommand(TimeSpan.FromHours(24)), default);

        Assert.Equal(1, result.ReleasedCount);
        Assert.Equal(60_000, result.ReleasedUnits);
        Assert.Equal([op], result.ReleasedOperationIds);
        var after = await handlers.Handle(new GetBalanceQuery(user), default);
        Assert.Equal(0m, after.Held);
        Assert.Equal(1m, after.Available);
        Assert.Empty(repo.ListReservations(ReservationStatus.Held, 10));
        Assert.Equal(ReservationStatus.Released, repo.ListReservations(ReservationStatus.Released, 10).Single().Status);
    }

    [Fact]
    public async Task Reservation_within_ttl_is_untouched()
    {
        var (_, handlers, advance) = Create();
        var user = Guid.NewGuid();
        var op = Guid.NewGuid();
        await handlers.Handle(new ReserveCreditsCommand(user, op, "GAME_GENERATION", 30_000), default);

        // 23 小时 59 分：未到 TTL
        for (var i = 0; i < 23 * 60 + 59; i++) advance();
        var result = await handlers.Handle(new ExpireStaleReservationsCommand(TimeSpan.FromHours(24)), default);

        Assert.Equal(0, result.ReleasedCount);
        Assert.Equal(0.7m, (await handlers.Handle(new GetBalanceQuery(user), default)).Available);
    }

    [Fact]
    public async Task Settled_reservation_is_never_expired_even_past_ttl()
    {
        var (_, handlers, advance) = Create();
        var user = Guid.NewGuid();
        var op = Guid.NewGuid();
        await handlers.Handle(new ReserveCreditsCommand(user, op, "GAME_GENERATION", 40_000), default);
        await handlers.Handle(new SettleCreditsCommand(op, 10_000), default);

        for (var i = 0; i < 48 * 60; i++) advance();
        var result = await handlers.Handle(new ExpireStaleReservationsCommand(TimeSpan.FromHours(24)), default);

        Assert.Equal(0, result.ReleasedCount);
        var balance = await handlers.Handle(new GetBalanceQuery(user), default);
        Assert.Equal(0.9m, balance.Balance);
        Assert.Equal(0m, balance.Held);
    }

    [Fact]
    public async Task Expiry_after_expiry_is_idempotent_and_list_reports_status()
    {
        var (repo, handlers, advance) = Create();
        var user = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await handlers.Handle(new ReserveCreditsCommand(user, a, "GAME_GENERATION", 10_000), default);
        await handlers.Handle(new ReserveCreditsCommand(user, b, "GAME_GENERATION", 20_000), default);
        await handlers.Handle(new SettleCreditsCommand(b, 5_000), default);

        for (var i = 0; i < 30 * 60; i++) advance();
        var first = await handlers.Handle(new ExpireStaleReservationsCommand(TimeSpan.FromHours(24)), default);
        var second = await handlers.Handle(new ExpireStaleReservationsCommand(TimeSpan.FromHours(24)), default);

        Assert.Equal([a], first.ReleasedOperationIds);
        Assert.Equal(0, second.ReleasedCount);
        var held = await handlers.Handle(new ListReservationsQuery("HELD", 10), default);
        Assert.Empty(held);
        var all = await handlers.Handle(new ListReservationsQuery(null, 10), default);
        Assert.Equal(2, all.Count);
        Assert.Contains(all, x => x.OperationId == b && x.Status == "SETTLED" && x.EstimatedCredits == 0.2m && x.ActualCredits == 0.05m);
        Assert.Contains(all, x => x.OperationId == a && x.Status == "RELEASED" && x.UserId == user);
        // 结余 = 初始 1 - 已结算 0.05；a 的 0.1 预授权已被释放，不再占用
        var balance = await handlers.Handle(new GetBalanceQuery(user), default);
        Assert.Equal(0.95m, balance.Balance);
        Assert.Equal(0m, balance.Held);
        Assert.Equal(0.95m, balance.Available);
    }

    [Fact]
    public async Task Expiry_command_rejects_non_positive_ttl_and_list_rejects_bad_input()
    {
        var (_, handlers, _) = Create();
        var ex = await Assert.ThrowsAsync<CreditDomainException>(() => handlers.Handle(new ExpireStaleReservationsCommand(TimeSpan.Zero), default));
        Assert.Equal(400, ex.StatusCode);
        await Assert.ThrowsAsync<CreditDomainException>(() => handlers.Handle(new ListReservationsQuery("BOGUS", 10), default));
        await Assert.ThrowsAsync<CreditDomainException>(() => handlers.Handle(new ListReservationsQuery(null, 0), default));
        await Assert.ThrowsAsync<CreditDomainException>(() => handlers.Handle(new ListReservationsQuery(null, 1001), default));
        // 大小写不敏感的状态解析
        Assert.Empty(await handlers.Handle(new ListReservationsQuery("held", 10), default));
    }
}
