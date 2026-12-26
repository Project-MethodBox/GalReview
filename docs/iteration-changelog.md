# 本轮变更日志（按模块可追溯）

> 对应任务要求第 7 条：「同步维护项目变更日志，按模块维度记录每个模块的实现内容、对应方案文档的章节编号、自校验结果与测试覆盖情况，确保所有开发产出均可反向追溯至方案文档的对应定义」。
> 方案：《千知万理 · GalReview · 深度优化方案》（`C:\Users\18948\Downloads\GalReview-深度优化方案.md`）
> 基线提交：`0e436dc`（main，2026-12-12）

| 模块 | 方案章节 | 实现内容 | 自校验 | 测试覆盖 | 产出位置 |
|---|---|---|---|---|---|
| P0 共享契约与对拍基线 | §6.1、§6.7 | 独立 Python 参考实现 + 冻结金样（10 卡 × 4 评分 × 3 步 = 40 组 / 120 断言点）+ 迁移金样 10 条 | 已通过 | 金样生成脚本可重跑 | `scripts/fsrs-reference/fsrs_reference.py`、`docs/fsrs-parity-fixture.json` |
| S8 安全公告 | §13.1 | SECURITY.md：8 条已修项（重定向拒绝、解压上限、口令过期、令牌期限、身份头剥离、文档转义、体积分层、预授权 TTL），逐条给出代码位置与回归用例 | 已通过 | 逐条指向既有回归用例 | `SECURITY.md` |
| S8 三件套 | §13.6 | AGENTS.md（人审条款 / 代码地图 / 构建测试表 / 禁区）、llms.txt（服务目录 + 契约 + wiki 入口）、CONTEXT.md（术语表 + 「避免」列） | 已通过 | 文档自检 | `AGENTS.md`、`llms.txt`、`CONTEXT.md` |
| S8 MCP + skill + CLI | §13.4 | 网关只读 MCP（list_projects / list_points / due_review / get_question，剥离答案字段）；skill 手册；薄 CLI status/due/next | 已通过 | gateway 新增 11 条 vitest | `gateway/src/mcp/`、`skills/galreview/SKILL.md`、`scripts/galreview-cli/cli.mjs` |
| S8 第三方声明 | §13.8 | THIRD_PARTY_NOTICES.md：.NET / 前端 / 模型与迁移资产 / 本轮新增资产 | 已通过 | 与 csproj、package.json 逐项核对 | `THIRD_PARTY_NOTICES.md` |
| 前端 S1 界面 | §14、§6.1、§7.4、§8.2 | 册级调度设置面板、首页「今日」面板、复习日历 + 26 周热力、四档评分预览间隔组件、API 客户端与类型 | 已通过 | vitest 全绿、typecheck/build 通过、e2e 双视口 2/2 | `frontend/src/components/`、`frontend/src/lib/api/`、`frontend/e2e/scheduler-switch.spec.ts` |
| 前端 S2/S6/S7 界面 | §7.1–7.6、§11.1–11.7、§12.1–12.10 | 挖空题渲染、字符级 diff 展示、笔记复习与自评、错题轮、提示阶梯、作答信号、讲一讲六拍、总览/总结、ICS 导出、知识演示、故事回跳与播放控制、画廊、章节选择、预览轻编辑、钩子开关、翻译完成度、剧情包导入导出 | 部分通过（后端未就绪的能力做了明确降级提示；待复核 Inbox 前端面板未做） | vitest 76 全绿（新增 48 条）、e2e 22 通过（双视口；新增 learning-loop 3 + story-playback 2） | `frontend/src/lib/{cloze,answerDiff,hintLadder,hesitation,wrongQuestionRound,ics,storyPlayback,highlight}.ts`、`frontend/src/components/`、`frontend/src/pages/review/` |
| 文档与待确认 | §5、§16 | 待确认清单（P-01…P-16）、模块校验记录模板、变更日志 | 已通过 | 逐条登记默认解释与待回复问题 | `docs/pending-questions.md`、`docs/module-validation.md` |
| S1 FSRS 调度器 | §6.1–6.7 | 纯函数 FSRS 调度器（profile `fsrs-profile-v1`）、SM-2 迁移、四档评分映射、册级设置（含快答阈值）、可提取性排序与每日预算、改期、复习日志、按 R 排序与三种排序选项 | 已通过（parity 实测 Δ=0.000000 天 / 120 断言点） | `FsrsSchedulerTests` 26 + `FsrsMasteryPathTests` 7 + `ReviewSchedulerTests` 19 + `ReviewEvidenceKindTests` 4；KnowledgeService 合计 217 通过 | `Domain/Mastery/FsrsScheduler.cs`、`Application/Scheduling/`、`API/Endpoints/ReviewSchedulerEndpoints.cs` |
| S2 复习单元扩展 | §7.1–7.6 | 挖空题（单一 `{{c1::…}}` 语法）、字符级 diff、笔记复习与三档自评、错题轮（≤20、两对即出）、§7.5 排序选项（最难先 / 按先修） | 已通过（§7.4 日历数据由 S3 提供；拖拽改期交互未做） | `ClozeQuestionTests`、`AnswerCharacterDiffTests`、`KnowledgePointReviewTests`、`WrongQuestionRoundTests`；PracticeService 合计 143 通过 | `PracticeService.Domain/ClozeQuestion.cs`、`AnswerCharacterDiff.cs`、`WrongQuestionRound.cs`；`Application/ReviewInboxUseCases.cs` 等 |
| S3 连续性与每日任务 | §8.1–8.3 | 时区连续天数（含 DST）、幂等重放、迟到不改写、冻结券、三条每日任务、阶段报告 | 已通过（跨时区「同一天」口径未对齐 → P-32） | `Tests/Streaks/` 46 条；`GET /api/v1/streaks` 等 4 端点 | `Domain/Streaks/`、`Application/Streaks/`、`API/Endpoints/StreakEndpoints.cs` |
| S4 证据链与出题 | §9.1–9.7 | CitationRef 三要素与 evidence_warning、sourceHash stale、组合题（每周 ≤3）、独立校验器（题错四类 / 答错三类）、安全表达式求值、待复核 Inbox、幂等与门禁状态流、覆盖审计 | 部分通过（Cross-CoVe 三评审未做，默认关） | `EvidenceChainTests`、`ReviewInboxTests`、`QuestionValidatorTests`、`CoverageAuditTests` | `PracticeService.Domain/CitationBindingRules.cs`、`SourceHashRules.cs`、`QuestionValidator.cs`、`QuestionTaskFlow.cs` |
| S5 判分升级 | §10.1–10.6 | rubric 即数据（YAML 子集解析、严格校验）、确定性双评审会 + 安全门、Cohen's κ、Bradley–Terry、确定性 bootstrap CI、Macro-F1 与混淆矩阵、幻觉地图、IAA 报告 | 部分通过（内核与统计齐备；**尚未接入线上判分链**，无幻觉地图查询端点） | `RubricTests` 10 + `ScoringStatisticsTests` 9 + `EvaluationReportingTests` 5 | `PracticeService.Domain/Rubrics/`、`Evaluation/` |
| S6 学习闭环与教学 | §11.1–11.7 | 提示阶梯、讲一讲六拍、总览/总结、计划导出、阶段报告、知识演示 | 部分通过（阶段报告已落地；其余前端由前端 worker 承接，后端接口待补） | 见模块校验记录 | PracticeService / KnowledgeService |
| S7 故事回响引擎 | §12.1–12.10 | 任意句回跳（不撤销计分）、存档槽/对话日志/快进/自动/打字机、键盘契约、CG 与结局画廊、章节选择、.galpack 携带、预览轻编辑、钩子白名单、i18n 与完成度、音频预算与单句重试 | 部分通过（服务端齐备；浏览器端播放器 UI 与真实 TTS 未做） | 新增 88 条（既有 367 条未改）；GalGameService 合计 455 通过 | `backend/GalGameService/Story/`（12 个新文件） |

## 追溯规则

1. 每一行都能回答三个问题：**做了什么**（实现内容）、**为什么做**（方案章节）、**凭什么算做完**（自校验 + 测试覆盖）。
2. 方案章节号与 `docs/module-validation.md` 的验收项一一对应；未通过项在该文档中标明原因，不在此处掩盖。
3. 解释性决策与歧义一律登记在 `docs/pending-questions.md`，不在本日志里静默改写方案。
