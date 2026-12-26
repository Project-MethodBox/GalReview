# 安全公告（SECURITY）

> 对应《千知万理 · GalReview · 深度优化方案》§13.1「安全公告模式」。
> 编号规则：`SA-<年份>-<序号>`（自编号，GHSA 风格）。每条固定包含：**现象 → 影响 → 已修位置 → 回归用例**。
> 原则：只登记**已经落地且有回归用例**的项；未落地的一律写进《待确认清单》，不在本文件冒充已修。

---

## SA-2026-01 上游重定向被拒绝（请求只连校验地址）

- **现象**：Gateway 代理到下游服务时若上游返回 3xx，宽松的 HTTP 客户端会自动跟随，可能把请求带到未在 allowlist 内的地址。
- **影响**：请求可能被转发到非预期主机；内部身份头存在被带到第三方地址的风险。
- **已修**：`gateway/src/proxy/createProxy.ts:194` 设置 `followRedirects: false`，上游 3xx 一律按上游响应处理，不跟随。
- **回归**：Gateway 代理测试（`gateway/tests/proxy`）覆盖重定向不被跟随。

## SA-2026-02 项目包解压上限与条目路径规范化

- **现象**：ZIP 项目包若允许无限条目数或无限解压体积，或允许 `..`、绝对路径、盘符、UNC、符号链接条目，可造成 Zip-Slip 路径穿越或解压炸弹。
- **影响**：读取/写出任意路径；磁盘与内存耗尽。
- **已修**：`backend/PracticeService/PracticeService.Persistence/PracticePackageCodec.cs`
  - 条目数上限 2000，超出 → `422 PACKAGE_ENTRY_LIMIT`；
  - 条目路径规范化，绝对路径/盘符/UNC/`..`/符号链接/重复规范化路径 → `422 PACKAGE_ENTRY_UNSAFE`；
  - 原始包 ≤ 50 MiB、整包 multipart ≤ 51 MiB、单条目 ≤ 20 MiB、解压后 ≤ 200 MiB（契约 `docs/contract.md` §14.6）。
- **回归**：`PracticePackageCodecTests`（含 `PACKAGE_ENTRY_UNSAFE` 断言）。

## SA-2026-03 密码重置口令过期且一次性

- **现象**：重置口令若长期有效或可重复使用，拿到邮件的人可在任意时间重置他人密码。
- **影响**：账号接管。
- **已修**：`backend/AuthService/AuthRepositories.cs`
  - 口令 TTL 10 分钟（`expires_at > UTC_TIMESTAMP(6)` 才会命中）；
  - 使用即置 `used_at`，事务内 `SELECT ... FOR UPDATE` 保证只能用一次；
  - 库内只存 SHA-256 哈希，不存明文；口令字符集剔除易混淆字符。
  - 邮件发送失败时立即删除未使用的口令（`AuthPasswordEndpoints.cs:30`）。
- **回归**：AuthService 测试集（重置口令过期 / 重复使用 / 发送失败回滚）。

## SA-2026-04 访问令牌有明确期限

- **现象**：令牌无期限或无限续期，等同于永久凭证泄露。
- **影响**：凭证泄露后无法自然收敛。
- **已修**：访问令牌 15 分钟、刷新令牌 7 天（`backend/AuthService/InMemoryRepositories.cs:167-168`），刷新采用轮换（`Rotate`）并对旧刷新令牌做失效处理。
- **回归**：AuthService 会话与刷新测试。

## SA-2026-05 浏览器不能伪造内部服务身份

- **现象**：客户端若能自带 `X-Service-Name` / `X-Service-Key` / `X-User-Id` / `X-Gateway-Key`，即可冒充内部服务或伪造用户。
- **影响**：越权调用 INTERNAL 接口；冒用他人用户身份。
- **已修**：
  - `gateway/src/middleware/headerSanitizer.ts`：`/api/` 路由丢弃全部内部身份头；`/internal/` 路由只保留服务身份头，且仍丢弃 `X-User-Id` / `X-Gateway-Key`；
  - `gateway/src/middleware/serviceIdentity.ts`：INTERNAL 路由按逐服务密钥 + **单值服务名 allowlist** 校验，非空服务名不构成授权；
  - 各服务的 `InternalServiceAccessPolicy`（如 `backend/FileService/InternalServiceAccessPolicy.cs`）对可访问服务做精确白名单；
  - Gateway 转发时剥离 `Authorization` 与 `X-Service-Key`，重新注入可信 `X-Service-Name` 与目标服务密钥。
- **回归**：`gateway/tests/middleware/headerSanitizer.test.ts`、各服务 `InternalServiceAccessPolicyTests`。

## SA-2026-06 课程文档只返回净化内容

- **现象**：Wiki 由 Markdown 构建为 HTML，若插值内容未转义，可注入脚本。
- **影响**：静态站点 XSS。
- **已修**：`frontend/scripts/build-wiki.mjs` 的 `escapeHtml()` 对所有插值的标题、导航标签等做 HTML 转义。
- **说明**：Wiki 内容来自仓库内受版本控制的 Markdown，不接受用户上传的 HTML；方案 §13.1 的「课程文档只返回净化 HTML」在本产品形态下由「仅仓库内容 + 插值转义」覆盖。
- **回归**：构建产物检查（`npm run build` 需成功）。

## SA-2026-07 请求体与上传尺寸上限分层

- **现象**：只设一个上限会让「文件本体」与「multipart 整包」用同一阈值，或把上传超时隐式套用到全部路由。
- **影响**：大文件拖垮网关；或误拒合法小请求。
- **已修**：`gateway/src/limits.ts` + `docs/contract.md` §9.2：文件本体 10 MiB / multipart 整包 11 MiB；项目包 50 MiB / 整包 51 MiB；上传路由用 `UPLOAD_TIMEOUT_MS`（默认 120 s），其余用 `DEFAULT_TIMEOUT_MS`（默认 30 s）。
- **回归**：`gateway/tests/bodyLimits.test.ts`。

## SA-2026-08 预授权额度有 TTL 兜底

- **现象**：生成类任务若在上游异常时未释放预授权，额度会被长期占用。
- **影响**：用户额度被悬挂占用。
- **已修**：`backend/CreditService/CreditService.API/ReservationExpiryHostedService.cs` 周期性释放超过 `Credits:HeldTtl`（默认 24 小时）仍为 HELD 的预授权，并写 `RESERVATION_EXPIRED` 账本条目；调用方另有释放重试队列（8 次、2 s 基延迟）。
- **回归**：`CreditService.Tests`（TTL 兜底、释放重试、兑换重放）。

---

## 未登记项（不要按「已修」理解）

| 项 | 状态 | 位置 |
|---|---|---|
| 剧情包导入钩子默认禁用 | 已实现，随 S7 落地 | 见《待确认清单》与 S7 模块校验记录 |
| 社区剧情包「未审核」标记与举报入口 | 随 S7 落地 | 同上 |
| MCP 写操作（`record_review`） | **刻意不实现** | 《待确认清单》P-11 |
| 与上游 `ts-fsrs` 的实机对拍 | **未执行**（无外网） | 《待确认清单》P-01 |
