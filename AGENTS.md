# AGENTS.md — 给在本仓库工作的 AI 与人类协作者的作业契约

> 对应《深度优化方案》§13.6「三件套」之一（另见 `llms.txt`、`CONTEXT.md`）。
> 本文件是**作业约束**，不是介绍性文档：先读「人审条款」和「禁区」，再动手。

---

## 0. 一句话架构

一套 .NET 10 微服务 + 一个 Vite/React 前端，围绕「资料 → 识网 → 成题 → 判分 → 故事」这一条链服务。
复习调度的唯一权威是 KnowledgeService；题库与练习的唯一权威是 PracticeService；额度只归 CreditService。

---

## 1. 人审条款（改动前必须拿到人的确认）

以下动作**必须先由人确认**，不能以「顺手清理」「顺便统一」的名义自行执行：

1. **删除或重命名任何对外接口、字段、错误码**。契约在 `docs/contract.md`，破坏性改动需要显式版本升级说明。
2. **更换权威存储或让一个服务写另一个服务的库**（例如把掌握度写进 PracticeService 的 MongoDB）。
3. **改变复习调度语义**（间隔公式、评分映射、保留率含义、拒判规则）。
4. **放宽任何安全门**：令牌期限、口令有效期、上传/解压上限、CORS 白名单、服务身份 allowlist、
   「跳过未读」默认禁止、答案剥离（`get_question` 不返回正确答案）。
5. **引入新的第三方依赖**（NuGet / npm / 模型资产）。本仓库当前处于「无外网」环境，
   引入依赖等于让 CI 与开发机无法还原。
6. **删除或重写既有测试断言来让新代码通过**。改断言必须同时说明旧断言错在哪。
7. **改动 `docs/contract.md` 里已标注 BASELINE / OWNER-TBD 的条目**，除非同时更新对应负责人的决策记录。
8. **把「未实测」写成「已验证」**。所有对外结论都要区分「实测」「推断」「未测」。

## 2. 代码地图

| 目录 | 职责 | 关键文件 |
|---|---|---|
| `backend/KnowledgeService/` | 知识图谱、复习计划、掌握度与调度、连续天数 | `KnowledgeService.Domain/Mastery/`（SM-2 与 FSRS 调度器、册级设置、复习日历）、`Domain/Streaks/`（连续天数与阶段报告）、`Application/Scheduling/`、`Application/Streaks/`、`Persistence/Repositories/Neo4jKnowledgeRepository.*.cs` |
| `backend/PracticeService/` | 学习项目、题库、练习、考试、项目包、证据链、评分细则 | `PracticeService.Domain/PracticeModel.cs`、`Domain/Rubrics/`（评分细则与评审会）、`Domain/Evaluation/`（κ / Bradley–Terry / bootstrap / 幻觉地图）、`Application/AutomaticAnswerScoring.cs`、`Persistence/GroundedQuestionExtractor.cs`、`PracticeRules.cs` |
| `backend/GalGameService/` | 故事生成、游戏包 schema 与校验 | `Contracts.cs`、`GamePackageValidator.cs`、`GameGenerator.cs`、`Story/`（播放状态机） |
| `backend/ModelService/` | 本地 NLI 推理与模型资产就绪状态 | `MultilingualNliInferenceEngine.cs`、`resources.manifest.json` |
| `backend/CreditService/` | credits 账户、预授权、结算、兑换码 | `CreditService.Application/CreditUseCases.cs` |
| `backend/AuthService/`、`backend/UserService/` | 凭证与会话 / 用户资料与偏好 | `AuthPasswordEndpoints.cs`、`AuthRepositories.cs` |
| `backend/FileService/` | 上传、GridFS、解析任务、规范化文本 | `IngestionWorker.cs`、`MongoFileStore.cs` |
| `backend/RenderService/` | WASM 运行时与复习会话 | `service/` |
| `gateway/` | 路由归属、鉴权、限流、链路头、只读 MCP | `src/routes/routeTable.ts`、`src/mcp/`（MCP 工具与 JSON-RPC 端点） |
| `skills/galreview/` | 教外部 Agent 驾驶只读 MCP | `SKILL.md` |
| `frontend/` | 页面、hooks、API 客户端、Wiki 构建 | `src/pages/`、`src/lib/api/`、`scripts/build-wiki.mjs` |
| `wiki/` | 面向用户的使用手册（构建为 `/wiki/`） | `答题与智能复习.md` 等 15 页 |
| `docs/` | 契约、测试报告、路线、待确认清单 | `contract.md`、`test_report.md`、`pending-questions.md`、`parity-fsrs.md` |
| `scripts/` | 运维与自检脚本 | `verify-iteration.ps1`、`download-model-resources.ps1`、`galreview-cli/`（只读薄 CLI）、`fsrs-reference/`（FSRS 对拍参考实现与金样生成器） |

## 3. 构建与测试表

| 目标 | 命令 |
|---|---|
| 一键自检（后端 + 前端） | `pwsh ./scripts/verify-iteration.ps1` |
| KnowledgeService | `dotnet test backend/KnowledgeService/KnowledgeService.Tests/KnowledgeService.Tests.csproj --nologo` |
| PracticeService | `dotnet test backend/PracticeService/PracticeService.Tests/PracticeService.Tests.csproj --nologo` |
| GalGameService | `dotnet test backend/GalGameService/Tests/GalGame.GalGameService.Tests.csproj --nologo` |
| CreditService / ModelService / Auth / User / File | 见 `.github/workflows/ci.yml` |
| Gateway | `cd gateway && npm test`（vitest） |
| Frontend | `cd frontend && npm run typecheck && npm test && npm run build` |
| 前端 E2E | `cd frontend && npx playwright test e2e/main-flows.spec.ts` |
| OCR 契约 | `cd backend/OCRService && python -m unittest tests.test_contract -v` |

环境要求：.NET SDK 10、Node 22（以 `.nvmrc` 为准）、Python 3.12+（OCR 与对拍脚本）。
**本机 Node 26 与 CI 的 22 存在差异**，新增测试不得依赖版本相关的全局对象（见 `docs/test_report.md` §47）。

## 4. 禁区

1. **不得把业务事实双写进第二个存储**（契约 §0.2）。
2. **不得在 Gateway 层保存业务状态或访问服务数据库**。
3. **不得用 HTTP 200 包装业务失败**；错误必须走统一失败信封 + 稳定错误码。
4. **不得在写操作上做盲目重试**；写操作的幂等靠幂等键。
5. **不得让复习链路（调度、连续天数、日历、回跳）调用模型**。
6. **不得让无引用来源的题目进入正式题库**（方案 §5.3）。
7. **不得让 FSRS / 连续天数与分数、联赛、兑换挂钩**。
8. **不得在文档里把未实测的东西写成已通过**；每轮测试报告必须区分「实测 / 未测」。

## 5. 协作与产出纪律

- 改动服务边界、数据流向、组件交互前，先在 `docs/contract.md` 找到对应章节；
  找不到就是**新接缝**，写进 `docs/pending-questions.md` 再动手。
- 每个模块完成后输出**可追溯记录**：实现内容 → 方案文档章节号 → 自校验结果 → 测试覆盖。
  模板见 `docs/module-validation.md`。
- 歧义不要靠猜：登记到 `docs/pending-questions.md`，采用最小侵入方式推进，并写清默认解释。
- 破坏性变更需要先写「Breaking Changes」说明（方案 §13.2）。

## 6. 提交前自检清单

- [ ] 目标服务的 `dotnet test` 全绿（新增用例包含在内）
- [ ] 前端 `typecheck` / `vitest` / `build` 全绿；改动 e2e 时 `main-flows.spec.ts` 双视口通过
- [ ] 契约改动已在 `docs/contract.md` 落账，错误码稳定
- [ ] 新增对外接口有对应的契约条目与测试
- [ ] 待确认清单已更新（新增歧义登记、已解决项标注）
- [ ] `git diff --check` 无空白错误
