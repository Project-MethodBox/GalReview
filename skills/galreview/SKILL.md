---
name: galreview
description: 驾驶「千知万理 · GalReview」的复习数据——列出研习册、定位知识点、查看到期复习、读取题面。用于外部 Agent 在不直接写掌握度的前提下，帮学习者安排今天的复习。
---

# GalReview 只读驾驶手册

## 何时用这个 Skill

- 用户问「我今天该复习什么」「哪个知识点最该先看」「把某道题给我看看」；
- 外部 Agent 需要把复习数据接进自己的工作流（报告、日程、提醒）；
- 需要在**不修改掌握度**的前提下读取复习状态。

**不要用它写回任何数据。** MCP 端点只读；`record_review` 未实现。外部写入的唯一允许形式是
「制卡草稿进待复核」，那条路径不在 MCP 里，需由用户在应用内完成。

## 接入方式

- 端点：`POST {GALREVIEW_BASE_URL}/mcp`，JSON-RPC 2.0（默认 `http://localhost:5000/mcp`）
- 鉴权：`Authorization: Bearer {GALREVIEW_TOKEN}`（用户令牌；也支持 HttpOnly Cookie 会话，但脚本请用 Bearer）
- 方法：`initialize` → `tools/list` → `tools/call`
- 薄 CLI：`node scripts/galreview-cli/cli.mjs status|due|next`

## 四个只读工具

### `list_projects`
无参数。返回当前用户的研习册列表：`projectId` / `name` / `questionCount`。
**这是所有后续调用的入口**——先拿到 `projectId` 再查知识点与到期队列。

### `list_points`
参数：`studyProjectId`（必填）、`limit`（可选，默认 50）。
返回该研习册下的知识点：`pointId` / `title` / `summary` / `chapterId` / `tags` / `masteryScore`。
用于「把某个知识点讲清楚」「挑某个章节出题」这类请求。

### `due_review`
参数：`studyProjectId`（必填）、`limit`（可选，默认 20）。
返回**已到期**的知识点，按到期时间升序：`pointId` / `score` / `intervalDays` / `repetitions` /
`lapses` / `nextReviewAt`，另有 `totalDue`（该册到期总数）。
`lapses` 高、`score` 低的点优先——那是「总忘」的知识点。

### `get_question`
参数：`questionId`（必填）。
返回题面 `prompt`、`kind`、`options`（**已剥离正确答案**）、`status`、`knowledgePointId`。
把 `prompt` 交给学习者作答；不要试图猜或补出正确答案——判分由应用内的判分链负责。

## 推荐流程

```text
1. list_projects            → 确认要复习哪个研习册
2. due_review(projectId)    → 拿到今天的到期队列（按最该忘的排）
3. list_points(projectId)   → 需要上下文时取知识点标题与掌握度
4. get_question(questionId) → 需要出题面时读取（无答案）
5. 把结果交给学习者，由学习者在应用内作答；Agent 不代替作答、不写回掌握度
```

## 边界

- 数据范围严格等于令牌所属用户；跨用户数据不可达。
- 没有「写」工具：不得通过任何方式绕过只读限制去改掌握度、计划或题库。
- 「今天该复习什么」的最终口径以应用内首页「今日」为准（那里还有连续天数与每日任务），
  MCP 的 `due_review` 只是到期队列视图，不含连续天数与预算。
