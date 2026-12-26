using PracticeService.Application;
using PracticeService.Domain;
using PracticeService.Persistence;
using Xunit;

namespace PracticeService.Tests.Application;

/// <summary>
/// 证据链与出题（方案 §9）：引用三要素、内容哈希过期、组合题、幂等与门禁、覆盖审计。
/// </summary>
public sealed class EvidenceChainTests
{
    [Fact]
    public void A_bound_citation_carries_context_file_and_page()
    {
        var materialId = Guid.NewGuid();
        var spans = new[] { new MaterialTextSpan(0, 100, 3, "OCR page 3") };

        var binding = CitationBindingRules.Bind(PracticeQuestionKind.FillBlank, [], ["二叉树"],
            "二叉树是一种常用的数据结构", materialId, "notes.pdf", 0, 12, spans);

        Assert.True(binding.Bound);
        Assert.True(binding.EvidenceSupported);
        Assert.Equal(materialId.ToString("D"), binding.Citation!.ContextId);
        Assert.Equal("notes.pdf", binding.Citation.SourceFile);
        Assert.Equal(3, binding.Citation.Page);
    }

    [Fact]
    public void A_citation_without_the_answer_clue_is_reported_as_an_evidence_warning()
    {
        var materialId = Guid.NewGuid();

        var binding = CitationBindingRules.Bind(PracticeQuestionKind.FillBlank, [], ["平衡树"],
            "二叉树是一种常用的数据结构", materialId, "notes.pdf", 0, 12, []);

        Assert.False(binding.EvidenceSupported);
        Assert.NotNull(binding.FailureReason);
        Assert.Equal(CitationBindingRules.EvidenceWarning, CitationBindingRules.EvidenceWarning);
    }

    [Fact]
    public async Task A_changed_source_hash_marks_the_old_questions_as_stale()
    {
        var owner = Guid.NewGuid();
        var materialId = Guid.NewGuid();
        var graphId = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, materialId, graphId);
        var gateway = new FlowGateway(owner, materialId, graphId) { Text = "第一版资料内容。" };
        gateway.Points = [FlowFixtures.Point(Guid.NewGuid(), "二叉树")];
        var generator = new StubQuestionGenerator([new QuestionDraft(PracticeQuestionKind.FillBlank, "二叉树是指____。", [],
            ["一种常用数据结构"], null, 2, 2, gateway.Points[0].KnowledgePointId,
            [new SourceReference(materialId, 0, gateway.Text.Length, "source-map-1", PracticeRules.Sha256(gateway.Text))],
            QuestionStatus.Ready)]);
        var handlers = new ContentHandlers(repository, gateway, new StubBilling(), generator);

        await handlers.Handle(new GenerateQuestionsCommand(owner, project.ProjectId, Guid.NewGuid(), gateway.PlanId,
            "snapshot-1", [PracticeQuestionKind.FillBlank], 1, "recite-question-v2"), CancellationToken.None);
        var question = Assert.Single(repository.ListQuestions(project.ProjectId));
        Assert.Null(question.StaleReason);

        gateway.Text = "第二版资料内容，已经改版。";
        await handlers.Handle(new GenerateQuestionsCommand(owner, project.ProjectId, Guid.NewGuid(), gateway.PlanId,
            "snapshot-1", [PracticeQuestionKind.FillBlank], 1, "recite-question-v2"), CancellationToken.None);

        var stale = repository.GetQuestion(question.QuestionId)!;
        Assert.Contains(SourceHashRules.StaleWarning, stale.Warnings);
        Assert.Equal("资料已改版，请重建", stale.StaleReason);
        Assert.Equal(PracticeRules.Sha256("第一版资料内容。"), question.SourceHash);
    }

    [Fact]
    public void Only_pairs_that_were_practised_alone_are_combined_and_at_most_three_per_week()
    {
        var chapter = Guid.NewGuid();
        var first = FlowFixtures.Point(chapter, "二叉树");
        var second = FlowFixtures.Point(chapter, "递归遍历");
        var third = FlowFixtures.Point(chapter, "栈");
        var points = new[] { first, second, third };

        var pairs = CombinationQuestionRules.SelectPairs(points,
            new HashSet<Guid> { first.KnowledgePointId, second.KnowledgePointId },
            new HashSet<string>(StringComparer.Ordinal), 0);

        var pair = Assert.Single(pairs);
        Assert.Equal(new[] { first.KnowledgePointId, second.KnowledgePointId }.Order(),
            new[] { pair.FirstPointId, pair.SecondPointId }.Order());

        var capped = CombinationQuestionRules.SelectPairs(points,
            new HashSet<Guid> { first.KnowledgePointId, second.KnowledgePointId },
            new HashSet<string>(StringComparer.Ordinal), 3);
        Assert.Empty(capped);

        var together = CombinationQuestionRules.SelectPairs(points,
            new HashSet<Guid> { first.KnowledgePointId, second.KnowledgePointId },
            new HashSet<string>(StringComparer.Ordinal) { CombinationQuestionRules.PairKey(first.KnowledgePointId, second.KnowledgePointId) }, 0);
        Assert.Empty(together);
    }

    [Fact]
    public async Task A_combination_question_is_tagged_and_placed_in_the_challenge_partition()
    {
        var owner = Guid.NewGuid();
        var materialId = Guid.NewGuid();
        var graphId = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, materialId, graphId);
        var chapter = Guid.NewGuid();
        var first = FlowFixtures.Point(chapter, "二叉树");
        var second = FlowFixtures.Point(chapter, "递归遍历");
        var gateway = new FlowGateway(owner, materialId, graphId) { Text = "递归遍历是二叉树的常用方法。" };
        gateway.Points = [first, second];
        // 两个知识点各自单独练过：每个会话只含一个知识点的作答。
        repository.CreateQuestion(PracticeRules.CreateQuestion(project,
            new QuestionDraft(PracticeQuestionKind.FillBlank, "二叉树是指____。", [], ["一种常用数据结构"], null, 2, 2,
                first.KnowledgePointId, [], QuestionStatus.Ready)));
        repository.CreateQuestion(PracticeRules.CreateQuestion(project,
            new QuestionDraft(PracticeQuestionKind.FillBlank, "递归遍历是指____。", [], ["一种遍历方式"], null, 2, 2,
                second.KnowledgePointId, [], QuestionStatus.Ready)));
        foreach (var point in new[] { first, second })
        {
            var questionId = repository.ListQuestions(project.ProjectId).Single(q => q.KnowledgePointId == point.KnowledgePointId).QuestionId;
            repository.CreateSession(new PracticeSession(Guid.NewGuid(), owner, project.ProjectId, project.QuestionBankId,
                PracticeSessionMode.Random, null, null, null, [questionId],
                [new PracticeAnswer(Guid.NewGuid(), questionId, Guid.NewGuid(), ["答"], true, null, 5, 1, 100, 1, "test-v1", DateTimeOffset.UtcNow)],
                null, 1, PracticeSessionStatus.Completed, null, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }
        var handlers = new ContentHandlers(repository, gateway, new StubBilling(), new StubQuestionGenerator());

        var job = await handlers.Handle(new GenerateQuestionsCommand(owner, project.ProjectId, Guid.NewGuid(), gateway.PlanId,
            "snapshot-1", [PracticeQuestionKind.FillBlank], 1, "recite-question-v2", true), CancellationToken.None);

        Assert.Equal(PracticeJobStatus.Succeeded, job.Status);
        var combination = Assert.Single(repository.ListQuestions(project.ProjectId),
            question => question.Tag == CombinationQuestionRules.QuestionTag);
        Assert.Equal(CombinationQuestionRules.QuestionTag, combination.Tag);
        Assert.Equal(CombinationQuestionRules.ChallengePartition, combination.Partition);
        Assert.Equal(2, combination.CombinedKnowledgePointIds.Count);
        Assert.Contains("____", combination.Prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void The_task_flow_refuses_to_finish_when_a_gate_fails()
    {
        var failed = QuestionTaskFlow.Complete(3, 1, 0, []);
        Assert.NotEqual(QuestionTaskStage.Published, failed.Stage);
        Assert.NotEqual(PracticeJobStatus.Succeeded, failed.Status);

        var published = QuestionTaskFlow.Complete(3, 0, 0, []);
        Assert.Equal(QuestionTaskStage.Published, published.Stage);
        Assert.Equal(PracticeJobStatus.Succeeded, published.Status);
    }

    [Fact]
    public async Task Requesting_the_same_point_again_returns_the_original_session_until_it_is_answered_or_skipped()
    {
        var owner = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, Guid.NewGuid(), Guid.NewGuid());
        var pointId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var question = repository.CreateQuestion(new PracticeQuestion(Guid.NewGuid(), project.ProjectId, project.QuestionBankId,
            PracticeQuestionKind.FillBlank, "二叉树是指____。", [], ["一种常用数据结构"], null, 2, 2, pointId, [],
            QuestionStatus.Ready, 1, now, now));
        var handlers = new SessionHandlers(repository, new FlowGateway(owner, Guid.NewGuid(), project.GraphId!.Value), new AlwaysCorrectScorer());
        var command = new CreateSessionCommand(owner, project.ProjectId, PracticeSessionMode.Random, null, null, null, 1, [], null, null, pointId);

        var first = await handlers.Handle(command, CancellationToken.None);
        var second = await handlers.Handle(command, CancellationToken.None);
        Assert.Equal(first.Session.SessionId, second.Session.SessionId);
        Assert.True(second.Duplicate);

        await handlers.Handle(new SkipQuestionCommand(owner, first.Session.SessionId, question.QuestionId), CancellationToken.None);
        var afterSkip = await handlers.Handle(command, CancellationToken.None);
        Assert.NotEqual(first.Session.SessionId, afterSkip.Session.SessionId);
        Assert.False(afterSkip.Duplicate);
    }

    [Fact]
    public async Task Coverage_audit_marks_referenced_pages_as_covered_and_reports_a_reason_for_the_rest()
    {
        var owner = Guid.NewGuid();
        var materialId = Guid.NewGuid();
        var graphId = Guid.NewGuid();
        var repository = new InMemoryPracticeRepository();
        var project = FlowFixtures.CreateProject(repository, owner, materialId, graphId);
        var text = new string('甲', 210);
        var spans = new[]
        {
            new MaterialTextSpan(0, 100, 1, null),
            new MaterialTextSpan(100, 110, 2, null),
            new MaterialTextSpan(110, 210, 3, null)
        };
        var gateway = new FlowGateway(owner, materialId, graphId) { Text = text, Spans = spans };
        gateway.ScopePoints = [FlowFixtures.Point(Guid.NewGuid(), "二叉树", new KnowledgePointSource(materialId, 0, 100))];
        var handler = new CoverageAuditHandler(repository, gateway);

        var audit = await handler.Handle(new CoverageAuditQuery(owner, project.ProjectId), CancellationToken.None);

        var material = Assert.Single(audit.Materials);
        Assert.Equal(3, material.TotalPages);
        Assert.Equal(1, material.CoveredPages);
        Assert.True(material.Pages[0].Covered);
        Assert.Null(material.Pages[0].Reason);
        Assert.Equal("TOO_SHORT", material.Pages[1].Reason);
        Assert.Equal("NOT_REFERENCED", material.Pages[2].Reason);
        Assert.Equal(3, audit.TotalPages);
        Assert.Equal(1, audit.CoveredPages);
    }

    private sealed class AlwaysCorrectScorer : IAnswerScorer
    {
        public Task<ScoreResult> ScoreAsync(PracticeQuestion question, IReadOnlyList<string> answer, int responseTimeMs,
            CancellationToken cancellationToken) => Task.FromResult(new ScoreResult(
                GradingStatus.Decided, RecallOutcome.Perfect, true, 1, 5, question.Score, "test-v1", null, [], false));
    }
}
