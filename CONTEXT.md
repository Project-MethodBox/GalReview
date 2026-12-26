# CONTEXT · 术语表与「避免」列

> 对应《深度优化方案》§13.6「三件套」之一。术语以《深度优化方案》与 `docs/contract.md` 为准；
> 「避免」列记录**已知容易做错、且已被本项目判定为错误**的做法。

## 术语表

| 术语 | 含义 | 权威来源 |
|---|---|---|
| **研习册**（study book / learning project） | 用户的一次学习项目，容纳资料、章节、题库、复习计划与故事包。PracticeService 的 project 是其业务实体；KnowledgeService 侧以 `studyProjectId` 关联。 | PracticeService |
| **知识点**（knowledge point） | 图谱中的一个可复习单元，归属章节，拥有来源引用与掌握度。 | KnowledgeService |
| **hub** | 先修依赖图中的中心节点：多个节点共同依赖或共同支撑它。hub 的掌握度变化最影响覆盖判定。 | KnowledgeService |
| **故事包**（game package） | 一次视觉小说复习的不可变 JSON 包，含场景、对白、选项、知识绑定与资源引用。 | GalGameService |
| **credits** | 内部计量单位，用于生成题目与互动剧情；只在用户界面外换算。 | CreditService |
| **必要事实**（required fact） | 参考答案拆出的、必须被命中的事实条目；每条是一个可被 NLI 判定蕴含/矛盾/不确定的最小单元。 | PracticeService |
| **拒判**（abstention / rejection） | 判分证据不足时的结论：**不扣分、不写掌握度**，把判断交回人工。既有阈值：蕴含概率 ≥ 0.75、边际 ≥ 0.20。 | PracticeService / ModelService |
| **复习日志**（review log） | 一次复习的可追溯记录：评分、稳定性、难度、状态、间隔、可提取性。KnowledgeService 落 Neo4j。 | KnowledgeService |
| **调度 profile** | 复习调度算法及其参数集合。当前 `fsrs-profile-v1`（FSRS-4.5 方程 + GalReview 状态机）。 | KnowledgeService |
| **保留率**（desired retention） | 目标记忆保持概率，册级设置，范围 0.8–0.97，默认 0.9。 | KnowledgeService |
| **可提取性**（retrievability, R） | 当前时刻还记得的概率估计，由稳定性与距上次复习天数推出；列表排序用。 | KnowledgeService |
| **证据链**（evidence chain） | 题目与来源引用、内容哈希、校验结论、发布状态之间的可追溯链路。 | PracticeService |
| **待复核**（inbox） | 自动生成但尚未进入正式题库的题目集合。 | PracticeService |

## 「避免」列

| 不要这样做 | 原因（已在本项目被判定/修正） |
|---|---|
| 用「答对上层点」提升前置点掌握分，或反之 | 图谱前置关系只参与目标检索与覆盖，不做跨点掌握度传导（`docs/contract.md` §6.4）。 |
| 把旧分与本次分按 65/35、60/40 等权重平滑 | 未标注集校准的学习率会引入第二套记忆模型；`score` 只是最近一次直接作答的投影。 |
| 让 FSRS / 连续天数 / 日历 / 回跳去调模型 | 复习链路零模型调用（方案 §5.2）。 |
| 没有引用三要素就发题 | 生成器兜底一律禁止（方案 §5.3、契约 §6.4）。 |
| 拒判当作答错处理 | 拒判不扣分、不写掌握度。 |
| 把「加一题」类操作直接写进正式题库 | 自动成题先进待复核，验收后才发布（方案 §9.5）。 |
| 把跨服务的状态双写进第二个数据库 | 同一业务事实只能由一个服务及其权威数据库写入（契约 §0.2）。 |
| 用 HTTP 200 包装业务失败 | 统一失败信封 + 稳定错误码（契约 §2.4）。 |
| 在 Gateway 层盲目重试写操作 | 写操作靠幂等键，不靠重试（契约 §9.2）。 |
| 把 SM-2 的 `easinessFactor` 当成 FSRS 的 `difficulty` | 二者定义不同：迁移口径是 `difficulty = 11/2 - EF`（方案 §6.3）。 |
| 把 FSRS 的学习卡（Learning/Relearning）当成 Review 卡计算间隔 | 学习步长与长期间隔是两套规则（`docs/parity-fsrs.md` §2.4）。 |
| 让连续天数与分数、联赛或兑换挂钩 | 平静的游戏化：连续天数只是一种记录（方案 §5.6、§17）。 |
| 用「自然周」假设组合题配额 | 当前口径是滚动 7 天窗口（《待确认清单》P-12）。 |
| 在没有外网时声称「已与上游 ts-fsrs 对拍」 | 对拍基线是仓库内独立实现；上游实机对拍未执行（《待确认清单》P-01、`docs/parity-fsrs.md` §1）。 |
| 让外部 Agent 直接写掌握度 | MCP 只读；外部写只允许「制卡草稿进待复核」（方案 §13.4、P-11）。 |
