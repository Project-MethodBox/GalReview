using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using PracticeService.Application;
using PracticeService.Domain;

namespace PracticeService.Persistence;

public sealed class ReciteQuestionGenerator(
    IHttpClientFactory clients,
    IConfiguration configuration,
    ILogger<ReciteQuestionGenerator> logger) : IPracticeQuestionGenerator
{
    private const int MaximumQuestions = 1000;
    internal static readonly PracticeQuestionKind[] ClassicKinds =
    [
        PracticeQuestionKind.SingleChoice,
        PracticeQuestionKind.FillBlank,
        PracticeQuestionKind.TermDefinition,
        PracticeQuestionKind.Essay
    ];
    // 挖空题必须显式请求：默认题型集合保持原样，避免改变既有建库行为。
    internal static readonly PracticeQuestionKind[] SupportedKinds =
    [
        PracticeQuestionKind.SingleChoice,
        PracticeQuestionKind.FillBlank,
        PracticeQuestionKind.TermDefinition,
        PracticeQuestionKind.Essay,
        PracticeQuestionKind.Cloze
    ];
    private readonly ModelQuestionClient _model = new(clients, configuration);

    private int Parallelism => Math.Clamp(configuration.GetValue("QuestionGeneration:Parallelism", 4), 1, 8);

    public QuestionGenerationEstimate Estimate(QuestionGenerationInput input)
    {
        Validate(input);
        var extraction = GroundedQuestionExtractor.ExtractGroundedQuestions(input);
        var clozeCount = input.Kinds.Contains(PracticeQuestionKind.Cloze)
            ? ClozeQuestionExtractor.Extract(input.Materials, input.Points, []).Count
            : 0;
        var chunks = QuestionChunker.BuildChunks(input.Materials, input.Points).Count(chunk => chunk.Points.Count > 0 && !QuestionChunker.IsCoveredChunk(chunk, extraction.CoveredRanges));
        var target = ResolveTargetCount(input, extraction.Drafts.Count + clozeCount, chunks, extraction.IsExplicitQuestionBank);
        if (extraction.IsExplicitQuestionBank || extraction.Drafts.Count >= target)
            return new(target, 1, extraction.IsExplicitQuestionBank ? "SOURCE_EXTRACTION" : "HYBRID_EXTRACTION");

        var sourceCharacters = input.Materials.Sum(material => (long)material.Text.Length);
        var maximumTokens = checked(Math.Max(1L, sourceCharacters + target * 1400L));
        return new(target, maximumTokens, extraction.Drafts.Count == 0 ? "GROUNDED_GENERATION" : "HYBRID_GENERATION");
    }

    public async Task<QuestionGenerationOutput> GenerateAsync(QuestionGenerationInput input, CancellationToken cancellationToken)
    {
        Validate(input);
        var extraction = GroundedQuestionExtractor.ExtractGroundedQuestions(input);
        var allChunks = QuestionChunker.BuildChunks(input.Materials, input.Points)
            .Where(chunk => chunk.Points.Count > 0 && !QuestionChunker.IsCoveredChunk(chunk, extraction.CoveredRanges))
            .ToArray();
        var clozeDrafts = input.Kinds.Contains(PracticeQuestionKind.Cloze)
            ? ClozeQuestionExtractor.Extract(input.Materials, input.Points, [])
            : [];
        var target = ResolveTargetCount(input, extraction.Drafts.Count + clozeDrafts.Count, allChunks.Length, extraction.IsExplicitQuestionBank);
        var drafts = extraction.Drafts.Take(target).ToList();
        var diagnostics = extraction.Diagnostics.ToList();
        foreach (var cloze in clozeDrafts)
        {
            if (drafts.Count >= target) break;
            drafts.Add(cloze);
        }

        if (extraction.IsExplicitQuestionBank || drafts.Count >= target)
            return new(ApplyEvidencePipeline(drafts, input, diagnostics).ToList(), diagnostics, 1,
                extraction.IsExplicitQuestionBank ? "SOURCE_EXTRACTION" : "HYBRID_EXTRACTION");

        if (!_model.IsConfigured)
        {
            diagnostics.Add(new(null, "QUESTION_MODEL_NOT_CONFIGURED",
                "资料中没有足够的可直接核对题目；QuestionGeneration:ApiKey 未配置，未使用模板猜测题目。", false));
            return new(drafts, diagnostics, 1, drafts.Count == 0 ? "MODEL_REQUIRED" : "HYBRID_EXTRACTION");
        }

        var remaining = target - drafts.Count;
        var chunks = allChunks
            .Take((int)Math.Ceiling(remaining / 8d) + 2)
            .ToArray();
        if (chunks.Length == 0)
        {
            diagnostics.Add(new(null, "KNOWLEDGE_POINT_SOURCE_NOT_FOUND",
                "没有找到同时含资料证据与本册知识点的正文分片，未猜测贴签。", false));
            return new(drafts, diagnostics, 1, drafts.Count == 0 ? "MODEL_REQUIRED" : "HYBRID_EXTRACTION");
        }

        var outputs = new GeneratedChunk?[chunks.Length];
        await Parallel.ForEachAsync(Enumerable.Range(0, chunks.Length), new ParallelOptions
        {
            MaxDegreeOfParallelism = Parallelism,
            CancellationToken = cancellationToken
        }, async (index, ct) =>
        {
            try { outputs[index] = await _model.GenerateChunkAsync(chunks[index], input, ct); }
            catch (Exception error) when (error is not OperationCanceledException and not PracticeDomainException)
            {
                logger.LogWarning(error, "Question generation chunk failed for material {MaterialId} at {Offset}.", chunks[index].Material.MaterialId, chunks[index].StartOffset);
                outputs[index] = new([], [new(chunks[index].Material.MaterialId, "QUESTION_GENERATION_CHUNK_FAILED", error.Message, true)], 0);
            }
        });

        long actualTokens = 0;
        var seenQuestions = drafts.Select(QuestionDedupKey).ToHashSet(StringComparer.Ordinal);
        foreach (var output in outputs.Where(output => output is not null).Cast<GeneratedChunk>())
        {
            actualTokens += output.TokenUnits;
            diagnostics.AddRange(output.Diagnostics);
            foreach (var draft in output.Drafts)
            {
                if (drafts.Count >= target) break;
                if (seenQuestions.Add(QuestionDedupKey(draft))) drafts.Add(draft);
            }
        }
        drafts = ApplyEvidencePipeline(drafts, input, diagnostics).ToList();
        if (drafts.Count == 0)
            diagnostics.Add(new(null, "NO_VERIFIED_QUESTIONS", "没有题目通过来源、答案、题型和知识点的全部校验门禁。", false));
        return new(drafts, diagnostics, Math.Max(1, actualTokens), extraction.Drafts.Count == 0 ? "GROUNDED_GENERATION" : "HYBRID_GENERATION");
    }

    /// <summary>
    /// 证据链门禁（§9.1 与 §9.4）：每道题都要绑定到一段真实检索结果；
    /// 绑定不上证据或校验器命中错误的题只能进待复核，不能进正式题库。
    /// 校验器与生成器分离：这里只判断已经生成的题目，不参与生成。
    /// </summary>
    internal static IReadOnlyList<QuestionDraft> ApplyEvidencePipeline(
        IReadOnlyList<QuestionDraft> drafts,
        QuestionGenerationInput input,
        List<PracticeJobDiagnostic> diagnostics)
    {
        var materials = input.Materials.ToDictionary(material => material.MaterialId);
        var results = new List<QuestionDraft>();
        foreach (var draft in drafts)
        {
            var source = draft.SourceReferences.FirstOrDefault();
            var warnings = draft.Warnings.ToList();
            var status = draft.Status;
            var reviewStatus = draft.ReviewStatus;
            CitationRef? citation = draft.Citation;
            string? sourceHash = draft.SourceHash;

            if (source is not null && materials.TryGetValue(source.MaterialId, out var material))
            {
                var start = (int)Math.Clamp(source.StartOffset, 0, material.Text.Length);
                var end = (int)Math.Clamp(source.EndOffset, start, material.Text.Length);
                var excerpt = material.Text[start..end];
                var binding = CitationBindingRules.Bind(draft.Kind, draft.Options, draft.CorrectAnswers, excerpt,
                    material.MaterialId, material.SourceFile, source.StartOffset, source.EndOffset, material.Spans);
                citation = binding.Citation;
                sourceHash = material.TextChecksum;
                if (!binding.Bound || !binding.EvidenceSupported)
                {
                    warnings.Add(CitationBindingRules.EvidenceWarning);
                    status = QuestionStatus.PendingReview;
                    reviewStatus = ReviewStatus.Pending;
                    diagnostics.Add(new(material.MaterialId, "CITATION_BINDING_FAILED",
                        "题目没有绑定到能支持标准答案的原文片段，已转入待复核。", false));
                }
                var validation = QuestionValidator.Validate(draft.Kind, draft.Prompt, draft.Options,
                    draft.CorrectAnswers, excerpt, draft.VerifyExpression);
                foreach (var issue in validation.Issues)
                {
                    warnings.Add($"validator:{issue.Class}");
                    status = QuestionStatus.PendingReview;
                    reviewStatus = ReviewStatus.Pending;
                    diagnostics.Add(new(material.MaterialId, "QUESTION_VALIDATION_FAILED",
                        $"校验器命中 {issue.Scope}/{issue.Class}：{issue.Message}", false));
                }
            }
            else
            {
                warnings.Add(CitationBindingRules.EvidenceWarning);
                status = QuestionStatus.PendingReview;
                reviewStatus = ReviewStatus.Pending;
                diagnostics.Add(new(source?.MaterialId, "CITATION_BINDING_FAILED",
                    "题目没有可核对的原文引用，已转入待复核。", false));
            }

            // 研习册设为 Manual 时，全部自动成题先进待复核，由用户接受后才进正式题库。
            if (input.ReviewMode == ProjectReviewMode.Manual)
            {
                status = QuestionStatus.PendingReview;
                reviewStatus = ReviewStatus.Pending;
            }

            results.Add(draft with
            {
                Citation = citation,
                SourceHash = sourceHash,
                Warnings = warnings.Distinct().ToArray(),
                Status = status,
                ReviewStatus = reviewStatus
            });
        }
        return results;
    }

    private static void Validate(QuestionGenerationInput input)
    {
        if (!string.Equals(input.GeneratorVersion, "recite-question-v2", StringComparison.Ordinal))
            throw new PracticeDomainException(400, "GENERATOR_VERSION_UNSUPPORTED", "generatorVersion 当前只支持 recite-question-v2。");
        if (input.Materials.Count == 0) throw new PracticeDomainException(422, "PROJECT_MATERIALS_REQUIRED", "研习册至少需要一份资料。");
        if (input.Points.Count == 0) throw new PracticeDomainException(422, "PLAN_TARGETS_EMPTY", "整册知识点快照为空，无法为题目标记知识点。");
        if (input.RequestedTargetCount is < 1 or > MaximumQuestions)
            throw new PracticeDomainException(400, "VALIDATION_ERROR", $"targetCount 必须在 1-{MaximumQuestions} 范围内，或省略以自动建库。");
        var unsupported = input.Kinds.Except(SupportedKinds).ToArray();
        if (unsupported.Length > 0)
            throw new PracticeDomainException(400, "QUESTION_KIND_UNSUPPORTED", "自动建库支持单选、填空、名词解释、简答/论述与挖空；判断题仍可手工录入或导入。", new { kinds = unsupported });
    }

    private static int ResolveTargetCount(QuestionGenerationInput input, int extractedCount, int groundedChunkCount, bool explicitQuestionBank)
    {
        if (input.RequestedTargetCount is int requested) return requested;
        if (explicitQuestionBank) return Math.Clamp(extractedCount, 1, MaximumQuestions);
        return Math.Clamp(extractedCount + groundedChunkCount * 8, 1, MaximumQuestions);
    }

    internal static string QuestionDedupKey(QuestionDraft draft)
    {
        var point = draft.KnowledgePointId?.ToString("D")
            ?? $"unbound:{draft.SourceReferences.FirstOrDefault()?.MaterialId:D}:{draft.SourceReferences.FirstOrDefault()?.StartOffset}";
        var atom = string.Join('|', draft.CorrectAnswers.Select(QuestionTextParser.Normalize).OrderBy(value => value, StringComparer.Ordinal));
        return $"{point}:{draft.Kind}:{atom}";
    }
}
