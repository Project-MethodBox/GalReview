using PracticeService.Domain.Rubrics;

namespace PracticeService.Tests.Domain;

public sealed class RubricTests
{
    private const string ValidYaml = """
        subject: biology
        version: "1.0"
        items:
          - id: subject
            question: 是否说明了主语？
            weight: 1.0
            required: true
          - id: condition
            question: 是否说明了关键条件？
            weight: 0.5
            required: false
        """;

    private static RubricItemDecision Entailed(RubricItem item, string answer) =>
        new(RubricVerdict.Entailed, 0.95, item.Id);

    private static RubricItemDecision Uncertain(RubricItem item, string answer) =>
        new(RubricVerdict.Uncertain, 0.4, item.Id);

    [Fact]
    public void Yaml_parser_reads_items_with_weight_and_required()
    {
        var rubric = RubricYamlParser.Parse(ValidYaml);

        Assert.Equal("biology", rubric.Subject);
        Assert.Equal("1.0", rubric.Version);
        Assert.Equal(2, rubric.Items.Count);
        Assert.Equal("subject", rubric.Items[0].Id);
        Assert.Equal(1.0, rubric.Items[0].Weight);
        Assert.True(rubric.Items[0].Required);
        Assert.False(rubric.Items[1].Required);
    }

    [Fact]
    public void Yaml_parser_rejects_unknown_fields_instead_of_ignoring_them()
    {
        var yaml = ValidYaml + "\n  mystery: 1\n";

        var error = Assert.Throws<RubricFormatException>(() => RubricYamlParser.Parse(yaml));
        Assert.Contains("mystery", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Yaml_parser_rejects_items_without_id()
    {
        var yaml = """
            subject: biology
            items:
              - question: 是否说明了主语？
                weight: 1.0
                required: true
            """;

        Assert.Throws<RubricFormatException>(() => RubricYamlParser.Parse(yaml));
    }

    [Fact]
    public void Yaml_parser_rejects_non_numeric_weight()
    {
        var yaml = """
            subject: biology
            items:
              - id: a
                question: q
                weight: heavy
                required: true
            """;

        Assert.Throws<RubricFormatException>(() => RubricYamlParser.Parse(yaml));
    }

    [Fact]
    public void Rubric_definition_rejects_duplicate_ids()
    {
        var items = new[]
        {
            new RubricItem("a", "q1", 1, true),
            new RubricItem("a", "q2", 1, true),
        };

        Assert.Throws<RubricFormatException>(() => RubricDefinition.Create("s", "1.0", items));
    }

    [Fact]
    public void Rubric_definition_requires_at_least_one_required_item()
    {
        var items = new[] { new RubricItem("a", "q", 1, false) };

        Assert.Throws<RubricFormatException>(() => RubricDefinition.Create("s", "1.0", items));
    }

    [Fact]
    public void Council_rejects_an_empty_answer_by_the_safety_gate()
    {
        var rubric = RubricYamlParser.Parse(ValidYaml);

        var result = RubricCouncil.Review(rubric, "   ", Entailed);

        Assert.Equal(RubricDecisionStatus.Rejected, result.Status);
        Assert.Equal("SAFETY_EMPTY_ANSWER", result.Reason);
    }

    [Fact]
    public void Council_rejects_forbidden_terms()
    {
        var rubric = RubricYamlParser.Parse(ValidYaml);
        var gate = new RubricSafetyGate(new[] { "作弊" });

        var result = RubricCouncil.Review(rubric, "这是作弊答案", Entailed, gate);

        Assert.Equal(RubricDecisionStatus.Rejected, result.Status);
        Assert.Equal("SAFETY_FORBIDDEN_TERM", result.Reason);
    }

    [Fact]
    public void Council_rejects_an_off_topic_answer_when_every_item_is_uncertain()
    {
        var rubric = RubricYamlParser.Parse(ValidYaml);

        var result = RubricCouncil.Review(rubric, "天气很好", Uncertain);

        Assert.Equal(RubricDecisionStatus.Rejected, result.Status);
        Assert.Equal("SAFETY_OFF_TOPIC", result.Reason);
    }

    [Fact]
    public void Council_accepts_when_both_reviewers_agree()
    {
        var rubric = RubricYamlParser.Parse(ValidYaml);

        var result = RubricCouncil.Review(rubric, "叶绿体是光合作用的场所", Entailed);

        Assert.Equal(RubricDecisionStatus.Accepted, result.Status);
        Assert.Equal("COUNCIL_AGREED_ACCEPT", result.Reason);
    }

    [Fact]
    public void Council_marks_disagreement_for_human_review_instead_of_averaging()
    {
        var rubric = RubricYamlParser.Parse(ValidYaml);
        RubricItemDecision Mixed(RubricItem item, string answer) =>
            item.Id == "subject" ? Entailed(item, answer) : Uncertain(item, answer);

        var result = RubricCouncil.Review(rubric, "叶绿体是光合作用的场所", Mixed);

        Assert.Equal(RubricDecisionStatus.NeedsReview, result.Status);
        Assert.Equal("COUNCIL_DISAGREEMENT", result.Reason);
    }

    [Fact]
    public void Council_records_the_reviewer_order_so_the_run_can_be_replayed()
    {
        var rubric = RubricYamlParser.Parse(ValidYaml);
        RubricItemDecision Mixed(RubricItem item, string answer) =>
            item.Id == "subject" ? Entailed(item, answer) : Uncertain(item, answer);

        var straight = RubricCouncil.Review(rubric, "答案", Mixed);
        var swapped = RubricCouncil.Review(
            rubric,
            "答案",
            Mixed,
            null,
            new RubricCouncilOptions(SwapReviewerOrder: true));

        Assert.Equal(straight.Status, swapped.Status);
        Assert.False(straight.ReviewerOrderSwapped);
        Assert.True(swapped.ReviewerOrderSwapped);
    }

    [Fact]
    public void Catalog_exposes_builtin_rubrics_by_name()
    {
        var term = RubricCatalog.Get("default");
        var essay = RubricCatalog.Get("essay");

        Assert.Equal(3, term.Items.Count);
        Assert.Equal(3, essay.Items.Count);
        Assert.Contains(essay.Items, item => item.Id == "key-points");
    }
}
