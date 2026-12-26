# 第三方声明（THIRD_PARTY_NOTICES）

> 对应《深度优化方案》§13.8。用途：集中登记**运行时依赖与随包分发的资产**的来源与许可证。
> 本文件不替代各依赖自身的许可证全文；分发二进制/镜像时须随附对应许可证与 NOTICE。

## 1. .NET 运行时与库

| 组件 | 版本 | 许可证 | 用途 |
|---|---|---|---|
| .NET Runtime / ASP.NET Core | 10.0 | MIT | 服务运行时 |
| MediatR | 12.5.0 | Apache-2.0 | 应用层 CQRS |
| MongoDB.Driver | 3.10.0 | Apache-2.0 | FileService / GalGameService / PracticeService 持久化 |
| Neo4j.Driver | 6.3.0 | Apache-2.0 | KnowledgeService 识网与掌握度持久化 |
| MySqlConnector | 2.4.0 | MIT | AuthService / UserService / CreditService 持久化 |
| Microsoft.ML.OnnxRuntime | 1.23.2 | MIT | ModelService 本地 NLI 推理 |
| Microsoft.ML.Tokenizers | 2.0.0 | MIT | ModelService 分词 |
| DocumentFormat.OpenXml | 3.5.1 | MIT | FileService 文档解析 |
| PdfPig | 0.1.15 | Apache-2.0 | FileService PDF 文本抽取 |
| HtmlAgilityPack | 1.12.4 | MS-PL | FileService HTML 解析 |
| MailKit | 4.17.0 | MIT | AuthService 密码重置邮件 |
| xUnit | 2.9.3 | Apache-2.0 | 单元测试 |

## 2. 前端与桌面端运行时

| 组件 | 版本 | 许可证 |
|---|---|---|
| React / React DOM | 19.x | MIT |
| Vite | 7.x | MIT |
| TypeScript | 5.8 | Apache-2.0 |
| Express | 5.x | MIT |
| Vitest | 5.x | MIT |
| Playwright | 1.57 | Apache-2.0 |
| AntV G6 | 5.x | MIT |
| marked | 17.0.5 | MIT |
| Electron（desktop） | 见 `desktop/package.json` | MIT |
| Capacitor（mobile） | 见 `mobile/package.json` | MIT |

## 3. 随包分发的模型与迁移资产

| 资产 | 来源 | 许可证 | 全文位置 |
|---|---|---|---|
| `multilingual-MiniLMv2-L6-mnli-xnli`（revision `0a71e92a985b6e1ad1828cf67ce9c459639c1dca`） | Hugging Face | MIT | `backend/ModelService/THIRD_PARTY_LICENSES/MultilingualMiniLMNli.LICENSE` |
| ReciteHelper 兼容诊断资产（审计提交 `21288821229eb8a1da7f5a38d248fdfd10104f80`） | ArabidopsisDev/ReciteHelper | AGPL-3.0 | `backend/ModelService/THIRD_PARTY_LICENSES/ReciteHelper.LICENSE` |

模型资源**不进入 Git**；下载与哈希校验见 `backend/ModelService/resources.manifest.json` 与
`scripts/download-model-resources.ps1`。详细来源说明见 `backend/ModelService/NOTICE.md` 与
`backend/PracticeService/NOTICE.md`。

## 4. 本轮新增资产

| 资产 | 来源 | 许可证 | 说明 |
|---|---|---|---|
| FSRS 参考实现 `scripts/fsrs-reference/fsrs_reference.py` | 本仓库自写 | 随仓库许可证 | 依据公开 FSRS-4.5 方程实现，作为对拍参考基线（见 `docs/parity-fsrs.md`） |
| FSRS 默认权重（19 个） | FSRS 社区公开默认参数 | 随 FSRS 生态 | 见 `docs/parity-fsrs.md` §2.2 |

> 本轮**未引入任何新的第三方依赖**（无新增 NuGet / npm 包），因此本文件除上表外无需新增条目。
