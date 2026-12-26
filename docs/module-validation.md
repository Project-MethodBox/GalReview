# 模块校验记录（结构化自校验）

> 对应任务要求第 4 条：「每完成一个独立功能模块的开发与自测后，严格对照方案文档中明确的验收标准逐项进行自校验」。
> 校验结果取值：**已通过** / **部分通过** / **未通过** / **未实现** / **未实测**（机器无法判定、需真人或真实素材确认）。
> 每行必须给出**验证方式**（测试名、命令或文件位置）与**方案文档章节**。

## 0. 本轮范围

《千知万理 · GalReview · 深度优化方案》§16 实施路线 S1–S8，加 §14 UI。
基线提交：`0e436dc`（main，2026-12-12）。

## 1. 汇总表

| 模块 | 方案章节 | 验收项数 | 已通过 | 部分通过 | 未完成 | 未实测 | 交付位置 |
|---|---|---|---|---|---|---|---|
| S1 FSRS 可选调度器 | §6.1–6.7、§16 S1 | 16 | 13 | 2 | 0 | 1 | KnowledgeService |
| S2 复习单元扩展 | §7.1–7.6、§16 S2 | 7 | 5 | 2 | 0 | 0 | PracticeService / KnowledgeService / 前端 |
| S3 连续性与每日任务 | §8.1–8.3、§16 S3 | 7 | 5 | 2 | 0 | 0 | KnowledgeService |
| S4 证据链与出题 | §9.1–9.7、§16 S4 | 11 | 9 | 2 | 0 | 0 | PracticeService |
| S5 判分升级 | §10.1–10.6、§16 S5 | 8 | 4 | 2 | 2 | 0 | PracticeService |
| S6 学习闭环与教学 | §11.1–11.7、§16 S6 | 8 | 2 | 6 | 0 | 0 | PracticeService / KnowledgeService / 前端 |
| S7 故事回响引擎 | §12.1–12.10、§16 S7 | 14 | 12 | 2 | 0 | 0 | GalGameService / 前端 |
| S8 平台与工程 | §13.1–13.8、§16 S8 | 9 | 5 | 2 | 2 | 0 | 仓库根目录 / gateway / skills / scripts |
| §14 UI | §14 | 6 | 4 | 1 | 1 | 0 | 前端 |

| **合计** | | **86** | **60** | **21** | **5** | **1** | |
> 「部分通过」＝核心机制已落地但有明确缺口（缺口逐条写在对应行）；「未完成」＝未实现；
> 「未实测」＝需要真实环境 / 外网 / 真人判断，本机无法验证（S1 与上游 ts-fsrs 的实机对拍）。
> 全部 86 项的逐条结论见下文，缺口对应的待确认编号见 docs/pending-questions.md。

## 2. S1 · FSRS 可选调度器（§6）

| 验收项 | 方案章节 | 校验结果 | 验证方式 |
|---|---|---|---|
| 调度器为纯函数，输入 Card/Rating/now/desiredRetention，输出 ReviewLog + Card | §6.1 | 已通过 | `Domain/Mastery/FsrsScheduler.cs`（`Review` / `Retrievability` / `Interval` / `MigrateFromSm2`），无 IO |
| 卡状态含 Learning / Review / Relearning，Again 进重学 | §6.1 | 已通过 | `FsrsSchedulerTests` 26 条 + `FsrsMasteryPathTests` 7 条 |
| 评分映射：Again / Hard / Good / Easy（Easy 默认不启用） | §6.2 | 已通过 | `FsrsRatingMapper`：提示降档、无提示不自动 Easy、拒判不评分 |
| 册级设置 scheduler + desiredRetention（0.8–0.97，默认 0.9），每册独立 | §6.1 | 已通过 | `ReviewScheduler` 节点按 (studyProjectId, ownerUserId) 存；`GET/PUT /api/v1/study-projects/{id}/review-scheduler`（默认 sm2/0.9/10/50）；**集成阶段补** `fastAnswerSeconds` 字段（§6.2 要求「用时阈值按册配置」，原实现存了但无法配置） |
| 迁移口径：stability=max(0.1, intervalDays)、difficulty=11/2-EF、reps>0→Review、lapses 沿用 | §6.3 | 已通过 | `Migration_matches_the_frozen_golden_values`（10 条金样：EF 2.5→3.0、EF 1.3→4.2） |
| 迁移只写一次 migratedFromSm2，ReviewLog 记 rating=null, migrated=true | §6.3 | 已通过 | `Legacy_sm2_card_is_migrated_once_and_records_a_migration_log` |
| 到期集合按可提取性 R 升序；未到期但 R < 目标−0.1 进「预先复习」分区 | §6.4 | 已通过 | `Due_points_are_ordered_by_retrievability_ascending`、`Points_below_the_retention_margin_move_to_the_early_review_partition`；图谱先修排序未动 |
| 每日预算 dailyNew(10)/dailyReview(50) 按 R 截断，溢出顺延 | §6.5 | 已通过 | `Daily_review_budget_truncates_the_due_set_and_defers_the_rest`、`Daily_new_budget_limits_the_new_points` |
| 改期写 ReviewLog{scheduledAdjust, reason}，不改历史与 D/S | §6.6 | 已通过 | `CreateReviewAdjustmentCommandHandler`、`Adjustment_rejects_a_non_positive_postpone` |
| 对拍文档 docs/parity-fsrs.md（10 卡 × 4 评分 × 3 次） | §6.7 | 已通过 | 文档已含 profile 规范、迁移口径与 **120 行实测对比表** |
| 单测 ≥ 20 条，含迁移金样与边界（保留率极值、now 早于 lastReview） | §6.7 | 已通过 | `FsrsSchedulerTests` 26 条（另 `FsrsMasteryPathTests` 7、`ReviewSchedulerTests` 19、`ReviewEvidenceKindTests` 4，本模块合计 56 条） |
| parity ≤ 0.01 天 | §16 S1 | 已通过 | 实测 40 组 / 120 个断言点，**最大 |Δ间隔| = 0.000000 天**，ΔS/ΔD = 0 |
| e2e：切换册级调度 | §16 S1 | 部分通过 | ✅ 前端 e2e `frontend/e2e/scheduler-switch.spec.ts`（桌面 + 移动双视口 2/2，断言 PUT 请求体与设置面板）；✅ 后端处理器/规划器/校验器级用例；❌ **未做 HTTP 轮询级 e2e**（本仓库无离线可用的 Mvc.Testing 包） |
| 与上游 ts-fsrs 实机对拍 | §6.7 | **未实测** | 本机无外网；对拍基线为仓库内独立 Python 实现，见待确认清单 P-01 |
| §8.3 同日首答/额外作答 | §8.3 | 部分通过 | `Second_answer_in_the_same_local_day_is_recorded_as_extra`、`Extra_answer_leaves_stability_unchanged_but_is_still_recorded`；**跨时区边界未对齐**（掌握度侧用 UTC 日，连续天数侧用用户 IANA 时区）→ P-32 |
| §7.5 排序选项进 ReviewPlan 契约 | §7.5 | 已通过 | `CreateLearningPlanRequest.Sort` → `LearningPlanOptions.Sort` → `ReviewPlanGraph.Sort`（并落 Neo4j）；**集成阶段补** `PlanGraphResponse.Sort` 便于回读 |

## 3. S2 · 复习单元扩展（§7）

| 验收项 | 方案章节 | 校验结果 | 验证方式 |
|---|---|---|---|
| 挖空题型 cloze，单一语法 {{c1::…}}，复用 FillBlankAnswerEquivalence | §7.1 | 已通过 | 前端 cloze.ts（语法解析、原句还原）+ ClozePrompt（下划线输入框）+ 5 条单测 + e2e learning-loop（答后显示原句）；后端 ClozeQuestion.cs 复用填空等价 |
| 输入比对字符级 diff（对/错/缺），只展示不进判分 | §7.2 | 已通过 | 前端 answerDiff.ts（字符级 LCS 分段）+ AnswerDiffView（只展示）+ 5 条单测 + e2e；后端 AnswerCharacterDiff.cs |
| 笔记复习：回看原段落 + 记住/模糊/忘了 | §7.3 | 已通过 | 前端 highlight.ts + NoteReviewPanel（回看原段落→资料页 mark 高亮；记住了/模糊/忘了只落本地自评）+ e2e；后端 KnowledgePointReviewUseCases |
| 日历月视图数据 + 26 周热力（只显示有作答的日子） | §7.4 | 部分通过 | 数据端点（KnowledgeService review-calendar）+ ReviewCalendar + reviewCalendar.ts（5 条单测）已通；拖拽改期交互未做 |
| 排序选项：按到期 / 按最难 / 按先修，进 ReviewPlan 契约 | §7.5 | 已通过 | CreateLearningPlanRequest.Sort → LearningPlanOptions.Sort → ReviewPlanGraph.Sort（并落 Neo4j，响应含 sort） |
| 错题轮 ≤ 20，答对两次即出，答错重置；额外练习不改 D/S | §7.6 | 已通过 | 前端 wrongQuestionRound.ts（连对计数、两对即出）+ WrongQuestionRoundPanel + 6 条单测 + e2e；后端 WrongQuestionRoundUseCases |
| wiki 更新 | §16 S2 | 部分完成 | 「答题与智能复习」已更新调度/连续天数两节；挖空/错题轮的用法说明待前端完成后补 |

## 4. S3 · 连续性与每日任务（§8）

| 验收项 | 方案章节 | 校验结果 | 验证方式 |
|---|---|---|---|
| 用户时区连续天数（含 DST） | §8.1 | 已通过 | `Tests/Streaks/StreakTimeZoneTests`、`StreakDaylightSavingTests`（IANA→TimeZoneInfo + Windows id 回退表） |
| 迟到/重放不改写历史（幂等） | §8.1 | 已通过 | `StreakIdempotencyTests`、`StreakLateEventTests`（锚点/迟到事件不改写历史） |
| 冻结券只影响显示，不写复习证据 | §8.1 | 已通过 | `StreakFreezeTests`（冻结日只保连续不计天数；历史尽头的空洞不烧券） |
| 每日任务三条，完成打勾不加分 | §8.2 | 部分通过 | `DailyTaskTests`（三条定义/标题/打勾/进度全绿）；**未做**：任务定义仍是代码常量，未进 `config` |
| 同知识点同一天只记首答，其余记 extra | §8.3 | 部分通过（跨时区边界未对齐 → P-32） | 写侧在掌握度路径（S1 的 `MasteryEvidenceUpdater`）；读侧 `StreakIdempotencyTests.Compute_ignores_extra_and_adjust_events`；「当天」当前按 UTC 日切分，与用户时区口径不一致 |
| 时区 / DST / 幂等 / 迟到 4 组测试 | §16 S3 | 已通过 | 4 组各 ≥4 条；`dotnet test` 187 通过 / 0 失败（本模块新增 46 条） |
| 阶段报告（§11.6）：两等长周期对比 + 薄弱 hub | §11.6 | 已通过 | `StageReportTests`、`GetStageReportQueryHandler`（薄弱 hub = 被 ≥2 点依赖且正确率 < 0.5） |

## 5. S4 · 证据链与出题（§9）

| 验收项 | 方案章节 | 校验结果 | 验证方式 |
|---|---|---|---|
| CitationRef 三要素（context id + 文件 + 页/幻灯片），只展示检索片段 | §9.1 | 已通过 | `EvidenceChainTests`：绑定携带 context/file/page；缺答案线索 → `evidence_warning` |
| 绑定失败 → evidence_warning，不进正式题库 | §9.1 | 已通过 | `A_question_with_an_evidence_warning_cannot_be_published` |
| sourceHash 过期标记 stale | §9.2 | 已通过 | `A_changed_source_hash_marks_the_old_questions_as_stale` |
| 组合题：同层两个单独练过的点，每周 ≤ 3，进挑战分区 | §9.3 | 已通过 | `Only_pairs_that_were_practised_alone_are_combined_and_at_most_three_per_week` |
| 校验器独立于生成；错误分类四类（题）/三类（答） | §9.4 | 部分通过 | 四类题错 + 三类答错 + 安全表达式求值全部实现并有用例；**Cross-CoVe 三评审多数票未做**（离线无法真调模型，默认关） |
| Cross-CoVe 默认关闭 | §9.4 | 已通过 | 开关位已留（`ProjectReviewMode` 同级），默认关 |
| 待复核 Inbox：接受/驳回（带原因），可批量 | §9.5 | 已通过 | `ReviewInboxTests`（5 条）：接受入正式库、驳回必带原因、批量接受/驳回、只列待复核题 |
| 幂等：同册同点未答未跳过时返回原会话；状态流门禁 | §9.6 | 已通过 | `Requesting_the_same_point_again_returns_the_original_session_until_it_is_answered_or_skipped`、`The_task_flow_refuses_to_finish_when_a_gate_fails` |
| 覆盖审计页 + 未覆盖原因 | §9.7 | 已通过 | `Coverage_audit_marks_referenced_pages_as_covered_and_reports_a_reason_for_the_rest`（原因：NO_TEXT_LAYER / IMAGE_ONLY / TOO_SHORT / NOT_REFERENCED） |
| 10 条金样 | §16 S4 | 部分完成 | 以 11 条定向校验用例替代（题错四类 + 答错三类 + 表达式 + 绑定 + 门禁），未做成独立金样集 |
| 四档自评（附加） | §6.2 | 已通过 | `SelfRatingTests`（5 条）：缺省维持自动判分、三档映射、错答只接受 again、不一致自评被拒而非静默降档 |

## 6. S5 · 判分升级（§10）

| 验收项 | 方案章节 | 校验结果 | 验证方式 |
|---|---|---|---|
| rubric 是数据：YAML items{id,question,weight,required}，未知 id 报错不静默 | §10.1 | 已通过 | `RubricYamlParser` + `RubricCatalog`（YAML 子集解析、严格校验、未知字段报错）+ `RubricTests` 10 条 |
| rubric 项 = 必要事实；required 不确定 → 拒判 | §10.2 | 未实现 | 评审会内核已具备 required 语义（`RubricCouncil.StrictVerdict`），但**尚未接入线上判分链**（未改 `AutomaticAnswerScoring`） |
| 规则先于模型：精确/集合匹配先过，再 NLI | §10.2 | 未实现 | 未接入；本轮只交付统计与评审内核 |
| 评审会（严格/宽松两套权重 + 安全门），分歧标待人工 | §10.3 | 已通过 | `RubricCouncil.Review`：安全门（空答 / 禁词 / 答非所问）+ 严格与宽松两套权重；分歧标 `COUNCIL_DISAGREEMENT`（待人工，不平均） |
| 一致率 + Cohen's κ + 分歧清单 | §10.4 | 已通过 | `ScoringStatistics.CohensKappa`（含单类别退化处理，不返回 NaN）+ `ReviewAgreement.Build`（一致率 / 分歧清单）+ 9 条统计用例 |
| 评审顺序随机换位；Bradley–Terry 相对分只展示分差 ≥ 阈值 | §10.4 | 部分通过 | 换位已实现并记录（`ReviewerOrderSwapped`），Bradley–Terry 已实现；**「只展示分差 ≥ 阈值的比较」未接线** |
| 评测台 Accuracy / Macro-F1 / 混淆矩阵 / bootstrap CI；IAA 进报告 | §10.5 | 部分通过 | 统计内核齐备（Accuracy / Macro-F1 / 混淆矩阵 / 确定性 bootstrap CI）；**未建评测台端点与周期导出** |
| 幻觉地图（学科 × 题型 的无依据率/拒判率） | §10.6 | 已通过 | `HallucinationMap.Build`（学科 × 题型的无依据率 / 拒判率）+ `EvaluationReportingTests` 5 条 |

## 7. S6 · 学习闭环与教学（§11）

| 验收项 | 方案章节 | 校验结果 | 验证方式 |
|---|---|---|---|
| 提示阶梯四档，能指出漏了哪一步，不替用户作答，不扣分 | §11.1 | 部分通过 | 前端 hintLadder.ts（四档推进、随时停档、写入 hintsUsed）+ HintLadderPanel + 5 条单测 + e2e；后端提示接口未落地，失败时显示后端错误文案 |
| 作答信号 hesitation（超时/多次改答/用提示） | §11.2 | 部分通过 | 前端 hesitation.ts + 5 条单测 + e2e（仅建议，不诊断不扣分）；后端未落地 |
| 「讲一讲」六拍 + 锚定/扩展模式 + 「练三题」进待复核 | §11.3 | 部分通过 | 前端 TeachingSessionPanel（六拍 + 自测 + 练三题）+ e2e；后端讲一讲接口未落地，未就绪时明确提示「暂不可用」 |
| 研习册总览页与总结页 | §11.4 | 部分通过 | 前端 ProjectOverviewPanel / ProjectSummaryPanel + 路由 /projects/:id/overview + e2e；后端 overview/summary 接口未落地 |
| 学习计划导出 PDF + ICS | §11.5 | 部分通过 | ICS 前端自行生成并下载（ics.ts + 单测 + e2e）；PDF 走后端，未就绪时明确提示并指引改用 ICS |
| 阶段报告：两个等长周期对比，可追溯 | §11.6 | 已通过 | 后端 StageReportCalculator + StageReportTests；前端阶段报告 UI 未做（api.getStageReport 已就位） |
| 知识演示：全屏静态演示，不调模型 | §11.7 | 部分通过 | 前端 KnowledgeDemoOverlay（定义卡 → 公式/表格 → 流程图 → 自测，纯静态不调模型）+ e2e；后端 knowledge-demos 接口未落地 |
| e2e 三条 | §16 S6 | 已通过 | frontend/e2e/learning-loop.spec.ts 3 例 × 双视口 = 6 通过 |

## 8. S7 · 故事回响引擎（§12）

| 验收项 | 方案章节 | 校验结果 | 验证方式 |
|---|---|---|---|
| 任意句回跳：只回退播放位置，不撤销计分 | §12.1 | 已通过 | 前端 storyPlayback.ts（播放位置 / 快照 / 回跳）+ 9 条单测 + e2e（回到上一句、回到选择点、重答记为额外作答）；WASM 运行时内部指针不回退（协议无回退指令，见 P-40） |
| 回到上一个选择点恢复快照，重答计为 extra | §12.1 | 已通过 | `RewindToChoice_RestoresSnapshot_AndKeepsScore`、`RewindToChoice_ThenReAnswer_CountsAsExtraAnswer` |
| 存档槽 3 个 / 对话日志 50 行 / 快进 / 自动 / 打字机 CPS 30 | §12.2 | 已通过 | 前端 storyPlayback.ts（3 槽、服务端 /playback 为权威 + localStorage 写穿缓存）+ e2e（PUT /playback 断言）；服务端档案不再被进度上报抹掉 |
| 自读屏（旁白也合成）+ 键盘全操作 | §12.3 | 部分通过 | 键盘全操作已完成（空格/数字/H/Esc，前端 storyPlayback.matchStoryKey + e2e）；服务端 SynthesizeNarration 开关已备；前端自读屏与语音音量 UI 未做 |
| CG 与结局画廊，未解锁显示剪影 | §12.4 | 已通过 | 前端 GameGalleryPanel + 路由 /projects/:id/gallery + e2e（解锁/剪影）；postGameProgress 现已真的被调用（推进与选择都上报，服务端判定解锁） |
| 章节选择：已读场景可回看，不计分 | §12.5 | 已通过 | 前端章节菜单已接线（/chapters）+ e2e；服务端 PlaybackMode.Replay 不计分 |
| .galpack 导入导出（schema + 哈希校验，进度覆盖需确认） | §12.6 | 已通过 | 前端 StoryPackagePanel（导入导出 + 下载）+ e2e（下载 .galpack）；服务端 GalPackArchive 校验 schema 与哈希 |
| 预览与轻编辑 | §12.7 | 已通过 | 前端预览面板已接线 + e2e；服务端改后重新校验（失败 422） |
| 钩子白名单仅两类，导入包默认禁用 | §12.8 | 已通过 | 前端钩子开关（/hooks）+ e2e；服务端白名单与「导入默认禁用」均有用例 |
| 包级 i18n 与完成度 | §12.9 | 已通过 | 前端翻译完成度已接线（/i18n）+ e2e（story-locale-en）；服务端校验键格式与目标存在性 |
| 音频预载/卸载与失败单句重试 | §12.10 | 部分通过 | 服务端模型齐备（场景预算、单句重试）+ 前端重试入口已接线 + e2e；播放器侧真实预载/卸载未实现 |
| 播放器 e2e + 导入校验测试 | §16 S7 | 已通过 | frontend/e2e/story-playback.spec.ts 2 例 × 双视口 = 4 通过；导入校验 15 条服务端用例 |
| 旧包兼容：新增字段缺省不写入规范 JSON，历史包 checksum 不变 | §5.5 | 已通过（集成修正） | 本轮把 7 个新字段改为 `WhenWritingNull/WhenWritingDefault` 省略写，避免存量包 checksum 变化 |
| 响应统一信封 | §2.3 | 已通过（集成修正） | 画廊端点由裸对象改为 `ApiSuccess.Create(...)`，与前端统一解包对齐 |

## 9. S8 · 平台与工程（§13）

| 验收项 | 方案章节 | 校验结果 | 验证方式 |
|---|---|---|---|
| SECURITY.md 列已修项，自编号 SA-YYYY-n | §13.1 | **已通过** | `SECURITY.md`（SA-2026-01…08，逐条给出代码位置与回归用例） |
| 发布说明 / Breaking Changes | §13.2 | 部分通过 | 本轮的破坏性判定与未完成项写在 `docs/test_report.md` §48.3 与《待确认清单》；独立的发布说明文件未成文 |
| 上下文恢复与撤销 | §13.3 | 未实现 | 未实现 |
| 只读 MCP：list_projects/list_points/due_review/get_question；record_review 不实现 | §13.4 | **已通过** | `gateway/src/mcp/` + `gateway/tests/mcp/`（11 条用例）；SKILL.md + CLI |
| 薄 CLI status/due/next | §13.4 | **已通过** | `scripts/galreview-cli/cli.mjs`（`node --check` 通过） |
| 离线单文件说明 | §13.5 | 未实现 | 未实现 |
| AGENTS.md / llms.txt / CONTEXT.md | §13.6 | **已通过** | 仓库根目录三件套已落地 |
| docs/parity-fsrs.md + test_report 续 §编号、标注实测/未测 | §13.7 | **部分通过** | parity 文档已落地，实测表待回填 |
| THIRD_PARTY_NOTICES.md | §13.8 | **已通过** | `THIRD_PARTY_NOTICES.md` |

## 10. §14 UI

| 验收项 | 方案章节 | 校验结果 | 验证方式 |
|---|---|---|---|
| 首页「今日」：到期 / 预算 / 连续 / 冻结 / 三条任务 | §14 | 已通过 | TodayPanel：连续天数、冻结券（布尔值修正）、三条任务 + e2e |
| 练习页：按钮预览间隔、撤销、卡住了、资料依据、册外补充标记 | §14 | 部分通过 | PreviewIntervals 组件 + PlanNode.previewIntervals 契约字段已就位；尚未接入练习页作答流的评分按钮 |
| 日历与热力：月视图 + 26 周 | §14 | 已通过 | ReviewCalendar + reviewCalendar.ts + 日历数据端点 + e2e |
| 剧情播放器：底部控制条 + 顶部「回到上一句」 | §14 | 已通过 | StoryControls（历史/自动/快进/存档/设置）+ 顶部「回到上一句」+ e2e |
| 画廊页：CG 网格 + 结局列表 | §14 | 已通过 | GameGalleryPanel + 路由 + e2e（解锁与剪影） |
| 待复核 Inbox：批量接受 / 驳回 | §14 | 未完成 | 前端未做 Inbox 面板；后端批量接受/驳回接口已就绪 |

## 11. 全局非功能性（任务要求第 6 条）

| 验收项 | 校验结果 | 验证方式 |
|---|---|---|
| 目标环境可编译、无编译错误与告警 | | `pwsh ./scripts/verify-iteration.ps1` |
| 新增测试在 CI 流水线可执行通过 | | `.github/workflows/ci.yml` 分片核对 |
| 响应时间 / 并发 / 资源占用符合方案指标 | **未实测** | 方案未给出量化指标，待确认清单 P-16 |
| 数据加密 / 权限控制 / 输入校验 | | 逐项见 §9 与 SECURITY.md |
