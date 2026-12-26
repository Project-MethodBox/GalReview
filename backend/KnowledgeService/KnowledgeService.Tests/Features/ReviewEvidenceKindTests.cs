using KnowledgeService.API.Contracts;
using KnowledgeService.API.Infrastructure;
using KnowledgeService.Application.Exceptions;

namespace KnowledgeService.Tests.Features;

/// <summary>
/// 复习证据里的 kind 字段（doc §8.3 / §7.6）：
/// 缺省视为 review；extra 只记录，不改调度。
/// </summary>
public sealed class ReviewEvidenceKindTests
{
    [Fact]
    public void Missing_kind_defaults_to_review()
    {
        var submission = ReviewEvidenceMapper.Map(
            ResultId,
            Request());

        Assert.Equal("review", submission.Answers.Single().Kind);
    }

    [Fact]
    public void Envelope_kind_applies_to_every_answer_without_its_own_kind()
    {
        var request = Request() with { Kind = "extra" };

        var submission = ReviewEvidenceMapper.Map(ResultId, request);

        Assert.Equal("extra", submission.Answers.Single().Kind);
    }

    [Fact]
    public void Per_answer_kind_overrides_the_envelope_kind()
    {
        var request = Request() with
        {
            Kind = "extra",
            AnswerResults = new[]
            {
                Answer("review"),
                Answer("extra")
            }
        };

        var submission = ReviewEvidenceMapper.Map(ResultId, request);

        Assert.Equal("review", submission.Answers[0].Kind);
        Assert.Equal("extra", submission.Answers[1].Kind);
    }

    [Fact]
    public void Unknown_kind_is_rejected()
    {
        var request = Request() with
        {
            AnswerResults = new[] { Answer("practice") }
        };

        var exception = Assert.Throws<KnowledgeServiceException>(() =>
            ReviewEvidenceMapper.Map(ResultId, request));

        Assert.Equal("REVIEW_EVIDENCE_INVALID", exception.Code);
        Assert.Equal(400, exception.StatusCode);
    }

    private static readonly Guid ResultId =
        Guid.Parse("70000000-0000-0000-0000-000000000001");

    private static ReviewEvidenceRequest Request() =>
        new(
            ResultId,
            Guid.Parse("70000000-0000-0000-0000-000000000002"),
            Guid.Parse("70000000-0000-0000-0000-000000000003"),
            "snapshot-v1",
            Guid.Parse("70000000-0000-0000-0000-000000000004"),
            Guid.Parse("70000000-0000-0000-0000-000000000005"),
            Guid.Parse("70000000-0000-0000-0000-000000000006"),
            DateTimeOffset.Parse("2026-07-31T08:00:00Z"),
            120,
            new[] { Answer(null) });

    private static KnowledgeAnswerEvidenceRequest Answer(string? kind) =>
        new(
            Guid.Parse("70000000-0000-0000-0000-000000000007"),
            Guid.Parse("70000000-0000-0000-0000-000000000008"),
            Guid.Parse("70000000-0000-0000-0000-000000000009"),
            "CHOICE",
            true,
            5,
            1000,
            0,
            1,
            DateTimeOffset.Parse("2026-07-31T08:00:00Z"),
            kind);
}
