using Microsoft.Extensions.Configuration;
using PracticeService.Application;
using PracticeService.Domain;
using PracticeService.Persistence;
using Xunit;

namespace PracticeService.Tests.Domain;

/// <summary>挖空题：语法唯一、判分复用填空等价、答后揭示原文（方案 §7.1）。</summary>
public sealed class ClozeQuestionTests
{
    [Fact]
    public void Cloze_prompt_contains_exactly_one_blank_and_keeps_the_original_sentence()
    {
        var created = ClozeQuestion.TryCreate("二叉树的每个节点最多具有两个子节点。", "二叉树", out var prompt);

        Assert.True(created);
        Assert.Equal(1, ClozeQuestion.CountBlanks(prompt));
        var parsed = Assert.IsType<ClozePrompt>(ClozeQuestion.Read(prompt));
        Assert.Equal("二叉树", parsed.ExpectedAnswer);
        Assert.Contains("____", parsed.BlankedPrompt, StringComparison.Ordinal);
        Assert.DoesNotContain("{{c1::", parsed.BlankedPrompt, StringComparison.Ordinal);
        Assert.Contains("二叉树", parsed.OriginalSentence, StringComparison.Ordinal);
    }

    [Fact]
    public void Cloze_prompt_with_two_blanks_is_rejected_instead_of_guessing()
    {
        var prompt = "甲是{{c1::乙}}，丙是{{c1::丁}}。";

        Assert.Equal(2, ClozeQuestion.CountBlanks(prompt));
        Assert.Null(ClozeQuestion.Read(prompt));
    }

    [Fact]
    public async Task Cloze_answer_is_scored_with_fill_blank_equivalence_semantics()
    {
        var scorer = new AutomaticAnswerScorer(new UnexpectedAdjudicator());
        var question = Question("G+");

        var synonym = await scorer.ScoreAsync(question, ["革兰氏阳性"], 1_000, TestContext.Current.CancellationToken);
        var fullWidth = await scorer.ScoreAsync(question, ["Ｇ＋"], 1_000, TestContext.Current.CancellationToken);
        var wrong = await scorer.ScoreAsync(question, ["G-"], 1_000, TestContext.Current.CancellationToken);

        Assert.True(synonym.Correct);
        Assert.True(fullWidth.Correct);
        Assert.False(wrong.Correct);
        Assert.Contains(FillBlankAnswerEquivalence.Version, synonym.JudgeVersion);
    }

    [Fact]
    public async Task Cloze_session_question_reveals_the_original_sentence_after_answering()
    {
        var scorer = new AutomaticAnswerScorer(new UnexpectedAdjudicator());
        var question = Question("二叉树");

        var outcome = await scorer.ScoreAsync(question, ["二叉树"], 1_000, TestContext.Current.CancellationToken);

        Assert.True(outcome.Correct);
        Assert.Equal("二叉树", ClozeQuestion.Read(question.Prompt)!.ExpectedAnswer);
    }

    [Fact]
    public async Task Cloze_generation_produces_exactly_one_blank_per_question()
    {
        const string text = "二叉树是一种常用的数据结构。二叉树的每个节点最多具有两个子节点。";
        var generator = CreateGenerator();

        var output = await generator.GenerateAsync(
            new QuestionGenerationInput([Material(text)], [PracticeQuestionKind.Cloze], 1, [Point("二叉树")], "recite-question-v2"),
            TestContext.Current.CancellationToken);

        var draft = Assert.Single(output.Drafts);
        Assert.Equal(PracticeQuestionKind.Cloze, draft.Kind);
        Assert.Equal(1, ClozeQuestion.CountBlanks(draft.Prompt));
        Assert.Equal("二叉树", Assert.Single(draft.CorrectAnswers));
        Assert.Equal(QuestionStatus.Ready, draft.Status);
        Assert.Single(draft.SourceReferences);
    }

    private static PracticeQuestion Question(string answer)
    {
        var now = DateTimeOffset.UtcNow;
        return new PracticeQuestion(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), PracticeQuestionKind.Cloze,
            $"二叉树是一种常用的数据结构：{{{{c1::{answer}}}}}。", [], [answer], null, 2, 2, null, [],
            QuestionStatus.Ready, 1, now, now);
    }

    private static MaterialText Material(string text) =>
        new(Guid.NewGuid(), Guid.NewGuid(), text, PracticeRules.Sha256(text), "source-map-1");

    private static PlanGraphPoint Point(string title)
    {
        var id = Guid.NewGuid();
        return new(id, Guid.NewGuid(), title, title, [title], 1, [id]);
    }

    private static ReciteQuestionGenerator CreateGenerator()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["QuestionGeneration:ApiKey"] = string.Empty }).Build();
        return new(new StubHttpClientFactory(), configuration, Microsoft.Extensions.Logging.Abstractions.NullLogger<ReciteQuestionGenerator>.Instance);
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHandler());
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError));
    }

    private sealed class UnexpectedAdjudicator : IFacetAdjudicator
    {
        public Task<FacetAdjudicationBatch> AdjudicateAsync(string answer, IReadOnlyList<ReferenceFacet> facets,
            CancellationToken cancellationToken) => throw new InvalidOperationException("客观题判分不得调用 NLI 评审。");
    }
}
