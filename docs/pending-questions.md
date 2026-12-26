# 待确认清单（Ambiguity & Open Questions）

> 维护本轮《深度优化方案》落地过程中的**歧义点、解释性决策与未决事项**。
> 规则（对应需求第 5 条）：歧义一律登记在此，**以最小侵入方式推进开发**，不引入破坏性变更、架构调整与非兼容修改。
> 状态：`待确认`（需产品/架构负责人回复）｜`已按默认口径实现`（已落地，记录默认解释）｜`已解决`。

---

## P-01 FSRS 与上游 `ts-fsrs` 的实机对拍未执行

- **状态**：待确认
- **现象**：本机无外网（`raw.githubusercontent.com` 请求超时），无法获取上游 `ts-fsrs` 实现与其默认权重输出。
- **已采取的最小侵入替代**：以仓库内独立 Python 实现（`scripts/fsrs-reference/fsrs_reference.py`）冻结金样，
  C# 实现对金样断言，误差上限 0.01 天。见 `docs/parity-fsrs.md`。
- **待确认**：在有外网的环境按下列步骤补做实机对拍，并把结论回填 `docs/parity-fsrs.md` §4：
  1. 固定上游版本（例如 `ts-fsrs@5.x`）与其默认权重；
  2. 用本 profile 的 10 张卡 × 4 评分 × 3 次复习，在上游实现上跑同一序列；
  3. 逐项比较间隔（天）/稳定性/难度，差异 > 0.01 天即记为偏差；
  4. 若上游使用 FSRS-5 公式（见 P-02），需先决定是否整体升级 profile 并重新冻结金样。

## P-02 采用 FSRS-4.5 方程而非 FSRS-5

- **状态**：待确认
- **决策**：profile `fsrs-profile-v1` 采用 FSRS-4.5 的 `D0(4)` 均值回归与失败稳定性公式。
- **理由**：方案 §2.2 明确引用的 `py-fsrs` 为 FSRS-4.5 同代公式；FSRS-5 改写了难度与失败稳定性的推导，
  且默认权重无法离线核对。
- **影响**：若改用 FSRS-5，需重跑金样生成脚本并重写对拍表；迁移口径（§6.3）不变。

## P-03 「研习册级调度设置」的归属与接口位置

- **状态**：已按默认口径实现
- **方案原文**：§6.1「研习册级设置 `scheduler: "sm2" | "fsrs"`、`desiredRetention: 0.9`（0.8–0.97，默认 0.9）；每册独立，不全局切换」。
- **默认解释**：研习册（PracticeService project）在 KnowledgeService 侧的载体是 `studyProjectId`，
  因此设置存放于 **KnowledgeService 的 Neo4j**，按 `(ownerUserId, studyProjectId)` 独立，
  通过 `GET/PUT /api/v1/study-projects/{studyProjectId}/review-scheduler` 读写。
  选择理由：方案 §5.1「调度在 KnowledgeService」；不修改 PracticeService 契约，避免跨服务读设置。
- **待确认**：是否要求设置改由 PracticeService 持有（研习册本体），KnowledgeService 通过内部接口读取。
  若变更方向，需新增 PracticeService 契约字段与跨服务读路径，属于新增而非本轮改动。

## P-04 「双仓存储架构规范 / 全链路审计体系标准 / 2026 重构技术标准」在方案文档中无同名定义

- **状态**：已按默认口径实现
- **说明**：任务描述引用的三项标准，在《深度优化方案》中没有同名章节。本轮按下述既有基线对齐：
  - **双仓存储** → `docs/contract.md` §0.2「当前持久化基线」：识网用 Neo4j（KnowledgeService），
    资料/故事/文件用 MongoDB（FileService/GalGameService），账户与积分用 MySQL（Auth/User/Credit）。
    本轮新增的调度状态、复习日志、连续天数均落在 Neo4j 侧，不新增第三种存储。
  - **全链路审计** → `docs/contract.md` §10「异步事件」+ §6.4「结果幂等」：
    ReviewLog 与提交幂等收据（`ReviewResultReceipt`）在同一 Neo4j 事务内落库；
    所有新增写接口沿用 `Idempotency-Key` / `X-Correlation-Id` / `X-Service-Name` 约定。
  - **2026 重构技术标准** → `docs/contract.md` §6.8「已决策项与算法版本（BASELINE）」+ 本仓库既有工程约定
    （.NET 10、xUnit、ESLint/TS strict、Node `.nvmrc` 22、CI 14 job）。
- **待确认**：若存在独立的《双仓存储规范》《全链路审计规范》《2026 重构技术标准》文档，请提供路径，
  本轮按其复核；在此之前以上述基线为准。

## P-05 改期接口的粒度与批量语义

- **状态**：已按默认口径实现
- **方案原文**：§6.6「用户可把某知识点『推迟到明天 / 3 天后 / 自定义』：写 `ReviewLog{scheduledAdjust, reason}`，不改历史、不改 D/S」。
- **默认解释**：`POST /api/v1/study-projects/{studyProjectId}/review-adjustments`，单知识点、`
  { pointId, postponeDays, reason }`；日历拖拽批量改期由前端逐条调用（本轮未实现批量接口）。
- **待确认**：是否需要批量改期端点与「自定义日期」字段。

## P-06 按钮预览间隔的暴露方式

- **状态**：已按默认口径实现
- **方案原文**：§0 执行摘要「按钮预览间隔」、§14「练习页：按钮预览间隔」。
- **默认解释**：作为 `PlanGraphResponse` 的**新增可选字段**（计划级 `scheduler` / `desiredRetention`，
  节点级 `previewIntervals.{again,hard,good,easy}`），不新增独立查询端点。
- **待确认**：新增字段是否需要同步进入 `docs/contract.md` §6.3 的 PlanGraph 契约并标注版本号（本轮已更新）。

## P-07 跨服务证据契约新增可选 `kind` 字段

- **状态**：已按默认口径实现
- **方案原文**：§7.6「写 `ReviewLog{kind: "extra"}`，不改 D/S」、§8.3「其余记 `extra`」。
- **默认解释**：`ReviewEvidenceSubmission` / `KnowledgeAnswerEvidence` 增加可选 `kind`（`"review" | "extra"`），
  缺省等价 `"review`，向后兼容。
- **待确认**：是否要求把 `kind` 提升为 required 并做一次破坏性契约升级（本轮明确不做）。

## P-08 每日任务「复习到期 N」的 N 取值

- **状态**：待确认
- **默认实现**：N 取当日实际到期数量（实时统计），任务完成条件为「完成 ≥ 1 个到期复习」。
- **待确认**：产品是否希望 N 是固定目标值（例如 20）。

## P-09 学习计划导出的 PDF 形态

- **状态**：已按默认口径实现
- **方案原文**：§11.5「PDF 与 ICS 两种」。
- **默认解释**：ICS 用标准 `VEVENT` 文本生成；PDF 由仓库内最小 PDF 写出器生成（纯文本表格，无第三方依赖、无网络）。
- **待确认**：是否接受无排版美化的纯文本 PDF，还是需要后续引入 PDF 库。

## P-10 `.galpack` 导入覆盖进度的确认语义

- **状态**：已按默认口径实现
- **默认解释**：携带 `progress.json` 的包导入时必须显式 `overwriteProgress=true`，否则
  `409 GALPACK_PROGRESS_CONFIRMATION_REQUIRED`；校验失败返回 `409 GALPACK_CHECKSUM_MISMATCH` /
  `422 GALPACK_SCHEMA_UNSUPPORTED`。
- **待确认**：是否需要「合并进度」第三种模式。

## P-11 MCP 的 `record_review` 写操作

- **状态**：已按默认口径实现
- **方案原文**：§13.4「`record_review(需确认)`」「外部写入只允许『制卡草稿进待复核』」。
- **默认解释**：MCP 只读实现 `list_projects / list_points / due_review / get_question`；
  `record_review` **不实现**，外部写只提供「制卡草稿 → 待复核 Inbox」。
- **待确认**：是否放开 `record_review`（放开即等于让外部 Agent 直接写掌握度）。

## P-12 组合题「每周最多 3 道」的计数口径

- **状态**：已按默认口径实现
- **默认解释**：滚动 7 天窗口（不是自然周），避免跨周边界重复放行。
- **待确认**：产品是否要求自然周（周一至周日）。

## P-13 单元测试覆盖率基准线

- **状态**：已按默认口径实现
- **说明**：仓库 CI 未配置覆盖率门槛（`dotnet test` 无 `--collect:"XPlat Code Coverage"`）。
  本轮以「**新增代码全部有对应单测 + 既有测试全绿 + 新增端点有端到端用例**」作为覆盖率下限的替代口径。
- **待确认**：是否需要在 CI 中新增覆盖率采集与阈值。

## P-14 本地 Node 版本与 CI 不一致

- **状态**：待确认（沿用 `docs/test_report.md` §47 的既有教训）
- **说明**：本机 Node v26.13.1，CI 与 `.nvmrc` 为 Node 22。既有测试已做去环境依赖改造，本轮新增前端用例
  同样不得依赖版本相关全局（如 `Storage`）。
- **待确认**：CI 是否固定使用 `.nvmrc` 单一来源（当前已如此），本机是否降级到 22 以减少差异。

## P-15 「可直接给答案的提示」与既有 `quality ≤ 3` 约束的衔接

- **状态**：已按默认口径实现
- **说明**：§11.1「提示使用写进作答记录，不扣分」与既有 `hintsUsed>0 ⇒ quality ≤ 3` 兼容：
  使用提示的作答仍按既有规则限档，提示本身不额外扣分（`score` 仍为 `quality/5*100`）。
- **待确认**：是否要把提示次数从「最高 quality 3」放宽为「按提示次数逐级降档」。

## P-16 四档评分的上报通道

- **状态**：已按默认口径实现
- **方案原文**：§6.2 评分映射、§14「练习页：按钮预览间隔」。
- **默认解释**：不新增「自评」写接口。练习页的四档按钮通过**既有作答提交通道**携带可选
  `selfRating`（`again|hard|good|easy`），由 PracticeService 映射为既有的 `quality`（0-5）后
  随复习证据提交给 KnowledgeService；KnowledgeService 的 FSRS 评分映射直接读 `quality` /
  `usedHint` / `durationSeconds`（§6.2 四档与既有 0-5 quality 一一对应）。
  未携带 `selfRating` 时行为与今天完全一致。
- **待确认**：是否需要一个独立的「自评」端点（例如 `POST /api/v1/review-plans/{id}/ratings`），
  以便脱离练习流程单独调档。本轮明确不做，避免新增文档未定义的对外接口。
## P-17 连续天数设置接口（超出原始 brief 的增补）

- **状态**：待确认
- **增补内容**：`PUT /api/v1/streaks/settings`（时区、冻结券开关、补记开关）。
- **理由**：没有写入口时，用户时区永远是 UTC、冻结券永远是默认值，§8.1 的时区与冻结语义无法落地。
- **待确认**：是否保留该端点；若不保留，删除 `StreakEndpoints.cs` 中该 `MapPut` 块与
  `UpdateStreakSettingsCommand(.Handler).cs` 即可，其余实现不受影响。

## P-18 ReviewLog 节点的基数口径

- **状态**：待确认
- **现状**：连续天数实现按「一卡一节点、原地更新」读取 `ReviewLog`（`due` = 下次到期、
  `lastReview` = 最近一次作答、空 = 未复习、`createdAt` = 建卡时间）。
- **风险**：若最终改为「每次复习追加一行」，`lastReview` 仍成立，但「复习到期 N」与到期完成率
  会退化为近似值。
- **待确认**：ReviewLog 采用「每卡一行（原地更新）」还是「每次复习一行（追加）」。

## P-19 每日任务定义是否进 config

- **状态**：待确认
- **现状**：三条每日任务的定义目前是 `DailyTaskEvaluator` 的代码常量。
- **待确认**：是否需要改为 `appsettings` 驱动（需新增一个 options 类 + 一行 DI 注册）。

## P-20 幻觉地图与一致率报告的落库位置

- **状态**：已按默认口径实现
- **说明**：§10.4 / §10.5 / §10.6 的统计内核（Cohen's κ、Bradley–Terry、bootstrap CI、
  准确率 / Macro-F1 / 混淆矩阵、幻觉地图、IAA 报告）已作为纯函数落在
  `backend/PracticeService/PracticeService.Domain/Evaluation/`，不依赖模型与网络，可回放。
- **待确认**：这些报告是「按请求实时计算」还是「按周期落库后读取」（方案 §10.4 提到「每季度导出一次」，
  暗示应有落库口径）。
## P-21 钩子动作的表达方式

- **状态**：待确认
- **实现**：钩子项写成 `hookName` 或 `hookName:actionId`；钩子名不在白名单 → `HOOK_NOT_ALLOWED`，
  动作不在内置白名单 → `HOOK_ACTION_NOT_ALLOWED`。内置动作 id：`showHint` / `setMarker` / `unlockCg`。
- **待确认**：是否采用该表达方式；若另有约定，只需改 `backend/GalGameService/Story/StoryHooks.cs` 一处。

## P-22 「traceFlow 事件」的落地口径

- **状态**：已按默认口径实现
- **说明**：本服务的 `GalGameTraceFlow` 只是 correlation-id 的 AsyncLocal，不是事件日志。
  播放事件（进入场景 / 做出选择 / 设置标记）落在故事进度表里，解锁条件用
  `story:{sceneId}` / `choice:{choiceId}` / `marker:{name}` 判定，条件语法支持 `&`（全满足）与 `|`（任一满足）。
- **待确认**：解锁条件的表达式语法（当前实现是简单标记组合，没有通用表达式求值器）。

## P-23 游戏包 checksum 的历史兼容

- **状态**：已解决（集成阶段修正）
- **问题**：新增可选字段若一律写入规范 JSON，所有历史包的 checksum 都会变化（属破坏性变更）。
- **修正**：7 个新字段改为「缺省即不写入」（`WhenWritingNull` / `WhenWritingDefault`），
  旧包的规范 JSON 与改动前逐字节一致，checksum 不变。

## P-24 i18n 的 locale 回退链

- **状态**：待确认
- **现状**：locale 键必须与请求 locale 精确一致（`en` 与 `zh-Hans` 互不回退）。
- **待确认**：是否需要 `en-US → en` 的回退链。
## P-25 `sourceHash` 取哪一个哈希

- **状态**：待确认
- **实现**：用资料服务已返回的 `textChecksum`（规范化文本 sha256）。
- **待确认**：是否需要文件内容 sha256（`Material.Checksum`）——当前内部契约取不到，
  若要区分「同一份资料重新上传」与「资料解析文本变化」，需扩 FileService / Gateway 暴露。

## P-26 `CitationRef.SourceFile` 与 `Slide` 的可得性

- **状态**：已按默认口径实现
- **现状**：内部契约没有原始文件名，回退用 material id（`sourceFile` 字段已预留，契约一旦暴露即自动生效）；
  `Slide` 恒为 null（来源没有幻灯片定位信息）。
- **待确认**：是否扩 FileService 暴露原始文件名与幻灯片序号。

## P-27 成题门禁的默认模式

- **状态**：待确认
- **现状**：证据链门禁放在真实生成器内；研习册另有 `ReviewMode`（`Auto` 默认 / `Manual` 全量进 Inbox）。
  没有默认全量拦截，是为了不让既有自动成题链路的行为突变。
- **待确认**：默认是否改为 `Manual`（全量进待复核）。

## P-28 挖空题证据的跨服务白名单

- **状态**：已解决（集成阶段修正）
- **问题**：KnowledgeService 的 `ReviewEvidenceMapper.AnswerKinds` 白名单原本不含 `CLOZE`，
  挖空题的作答证据会被判为非法而拒收。
- **修正**：白名单补入 `CLOZE`（S1 落地后由集成阶段统一修正）。

## P-29 笔记复习是否写掌握度证据

- **状态**：待确认
- **现状**：「回看原段落 + 记住/模糊/忘了」只落本地复习记录，不提交复习证据，因此不改变调度状态。
- **待确认**：自评是否应当作为一次正式复习证据写入 KnowledgeService。
## P-30 复习日志的唯一写入者

- **状态**：已裁定
- **裁定**：**S1（掌握度路径）是 `:ReviewLog` 的唯一写入者**，写入 `review` / `extra` / `adjust` / 迁移四类日志，
  与掌握度更新同事务；连续天数、每日任务、阶段报告与复习日历**只读**该表。
  这样避免同一事件被两个写入者各写一行导致计数翻倍。

## P-31 `:ReviewLog.due` 的语义

- **状态**：已裁定
- **裁定**：`due` = **该次复习所对应的到期日**（即被满足的那次安排），不是「下一次到期日」；
  下一次到期日在掌握度状态 `mastery.nextReviewAt` 上。改期日志的 `due` 是改期后的新到期日。
  日历的「逾期数」据此计算。

## P-32 「同一天」的时区口径未对齐

- **状态**：待确认（本轮未修）
- **现象**：§8.3「同一知识点同一天只记首答」当前用 **UTC 日**（`ReviewDay.From`），
  而 §8.1 的连续天数用**用户 IANA 时区**。非 UTC 时区的用户在日界附近可能出现
  「同一天判定」与「连续天数判定」不一致（最多差一天）。
- **建议修法**：掌握度路径读取 S3 的 `StreakSettings.Timezone`（`IStreakRepository` 已有），
  用 `StreakTimeZone.LocalDate` 计算本地日；涉及 `MasteryEvidenceUpdater` 的依赖注入。
- **待确认**：是否本轮补齐（会改动掌握度路径的构造与既有断言），或下一轮单独处理。

## P-33 册级调度设置缺少唯一约束

- **状态**：待确认
- **现状**：`ReviewScheduler` 节点按 (studyProjectId, ownerUserId) 用 `MERGE` 写入，
  未建立唯一约束；并发首写理论上可能产生两个节点。
- **待确认**：是否补 Neo4j 唯一约束（补后需在 schema 初始化里处理「已存在」错误）。
## P-34 复习日志的读取上限仍是「最近 N 条」

- **状态**：已修正（但仍有边界）
- **修正**：原实现按时间**正序**取前 N 条，日志量超过 20 000 条时会只拿到最旧的一段，
  当前连续天数被静默算成 0。现已改为**倒序**取最近的 N 条。
- **剩余**：最长连续天数仍只在这 N 条窗口内计算；用户历史超过上限时，最长连续会被截断。
  若要精确，需要分页或聚合全量扫描。

## P-35 进度上报的累计集合没有上限

- **状态**：待确认
- **现状**：`readLines` / `visitedScenes` / `markers` 在服务端持续累加，没有容量上限。
- **已修**：服务端现在会校验上报的 `sceneId` / `dialogueIndex` / `cgId` / `endingId` 落在包内，
  越界返回 `400 VALIDATION_ERROR`（客户端不能凭空解锁包内不存在的 CG 或结局）。
- **待确认**：累计集合的上限取多少（对话日志上限是 50 行，进度集合可参照定一个上限）。

## P-36 前端存档槽与服务端档案是两套口径

- **状态**：待确认
- **现状**：前端仍保留一份 localStorage 存档槽，服务端 `GET/PUT /playback` 才是权威档案。
- **已修**：服务端的 Mongo 写入不再在上报进度时抹掉档案（此前每上报一次进度就丢一次存档）。
- **待确认**：前端是否改为以服务端为准（跨设备可用），还是明确声明「存档仅本地」。

## P-37 读档后「回到上一个选择点」不可用

- **状态**：待确认
- **现状**：播放状态机的 `Restore` 只重建历史与作答状态，不重建选择点快照，
  因此读档（或跨端恢复）之后无法回跳到更早的选择点。
- **待确认**：是否把选择点快照纳入可持久化的播放状态（与对话日志同量级，只保留最近若干个）。

## P-38 阶段报告的薄弱 hub 计算存在 N+1 查询

- **状态**：待确认
- **现状**：`GetStageReportQueryHandler` 对研习册下的每个图谱各发一次图谱读取，未做缓存。
- **待确认**：是否在 KnowledgeService 内缓存图谱关系（只读缓存，按 graphVersion 失效）。

## P-39 每日任务的稳定标识

- **状态**：已按实现对齐
- **说明**：三条任务的 `id` 为 `review-due` / `learn-new-point` / `mock-exam`，
  契约 §6.9 的注释已同步为实现值（此前文档写的是 `due/new/exam`）。
## P-40 渲染运行时内部状态不能随「回到上一个选择点」回退

- **状态**：待确认（需 RenderService 协议变更）
- **现象**：前端的回跳恢复的是自己的播放位置、分支栈与作答 UI 状态；WASM Adapter 协议没有「回退」指令，
  渲染运行时内部的场景指针不会跟着回退。重新作答按 `attemptNumber` 记为额外作答（e2e 已验证出现同题 2 条证据）。
- **待确认**：是否给 RenderService 的 JS↔WASM 协议增加回退指令（属于跨服务 ABI 变更，需另行评审）。
## P-41 播放器侧音频预载/卸载未实现

- **状态**：待确认
- **现状**：服务端已提供场景→音频映射与 LRU 预算模型（`SceneAudioPlan` / `SceneAudioBudget`），
  前端仍是元素级 `audio.preload='auto'`。
- **待确认**：前端按场景预载/卸载是否需要在本轮补齐，或并入下一轮性能工作。
