using KnowledgeService.Domain.Streaks;

namespace KnowledgeService.Tests.Streaks;

/// <summary>
/// 每日任务组：固定三条，完成只打勾不加分（方案 §8.2）。
/// </summary>
public sealed class DailyTaskTests
{
    [Fact]
    public void Compute_returns_exactly_three_tasks_with_stable_ids()
    {
        var tasks = DailyTaskEvaluator.Compute(new DailyTaskEvidence(0, 0, 0, 0));

        Assert.Equal(3, tasks.Count);
        Assert.Equal(
            new[]
            {
                DailyTaskEvaluator.ReviewDueTaskId,
                DailyTaskEvaluator.LearnNewPointTaskId,
                DailyTaskEvaluator.MockExamTaskId
            },
            tasks.Select(task => task.Id).ToArray());
    }

    [Fact]
    public void Compute_renders_the_review_task_title_with_the_due_count()
    {
        var tasks = DailyTaskEvaluator.Compute(new DailyTaskEvidence(5, 0, 0, 0));

        Assert.Equal("复习到期 5", tasks[0].Title);
        Assert.Equal(5, tasks[0].Target);
        Assert.Equal(0, tasks[0].Progress);
        Assert.False(tasks[0].Done);
    }

    [Fact]
    public void Compute_marks_the_review_task_done_when_all_due_items_are_completed()
    {
        var tasks = DailyTaskEvaluator.Compute(new DailyTaskEvidence(5, 5, 0, 0));

        Assert.True(tasks[0].Done);
        Assert.Equal(5, tasks[0].Progress);
    }

    [Fact]
    public void Compute_keeps_the_review_task_undone_while_due_items_remain()
    {
        var tasks = DailyTaskEvaluator.Compute(new DailyTaskEvidence(5, 3, 0, 0));

        Assert.False(tasks[0].Done);
        Assert.Equal(3, tasks[0].Progress);
    }

    [Fact]
    public void Compute_keeps_the_review_task_undone_when_nothing_is_due()
    {
        var tasks = DailyTaskEvaluator.Compute(new DailyTaskEvidence(0, 0, 0, 0));

        Assert.False(tasks[0].Done);
        Assert.Equal(0, tasks[0].Target);
    }

    [Fact]
    public void Compute_marks_the_new_point_task_done_after_one_new_point()
    {
        var tasks = DailyTaskEvaluator.Compute(new DailyTaskEvidence(0, 0, 1, 0));

        Assert.True(tasks[1].Done);
        Assert.Equal("学新知识点 1", tasks[1].Title);
        Assert.Equal(1, tasks[1].Target);
    }

    [Fact]
    public void Compute_marks_the_mock_exam_task_done_after_one_paper()
    {
        var tasks = DailyTaskEvaluator.Compute(new DailyTaskEvidence(0, 0, 0, 1));

        Assert.True(tasks[2].Done);
        Assert.Equal("做一套模拟卷（任一）", tasks[2].Title);
        Assert.Equal(1, tasks[2].Target);
    }

    [Fact]
    public void Compute_keeps_every_task_undone_without_any_evidence()
    {
        var tasks = DailyTaskEvaluator.Compute(new DailyTaskEvidence(0, 0, 0, 0));

        Assert.All(tasks, task => Assert.False(task.Done));
    }
}
