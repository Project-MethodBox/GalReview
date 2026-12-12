# GalReview API Gateway

Gateway 是浏览器和服务间调用的唯一入口，负责路由、认证、可信身份头、
限流、超时、CORS 与链路 ID，不保存领域数据。

## 本地运行

```powershell
pnpm install
pnpm run build
pnpm test
pnpm start
```

默认监听 `http://localhost:5000`，默认下游地址如下：

- UserService：`http://localhost:5101`
- AuthService：`http://localhost:5102`
- FileService：`http://localhost:5103`
- KnowledgeService：`http://localhost:5104`
- GalGameService：`http://localhost:5105`
- RenderService：`http://localhost:5106`
- PracticeService：`http://localhost:5107`
- CreditService：`http://localhost:5108`

完整配置见 [`.env.example`](./.env.example)。

- `*_SERVICE_KEY` 用于验证该服务作为 INTERNAL 调用方时携带的
  `X-Service-Key`，也用于向该目标服务注入 `X-Gateway-Key`。
- `UPLOAD_TIMEOUT_MS` 控制资料上传和 Practice 项目包导入的代理超时。
- `READINESS_SERVICES` 指定 `/readyz` 必须可达的核心服务。默认包含
  默认配置可包含 User、Auth、File、Knowledge、GalGame、Render、Practice、Credit；
  Compose 基线将八个领域服务全部列入就绪检查。

Practice 路由按契约细分限流：题库生成与整卷导入使用 `generation`，项目包上传使用
`upload`，项目/题目/会话/共享包读取使用 `general`。Gateway 不承载题目或判分规则。
项目包文件上限为 50 MiB，Gateway 为 multipart 预留 1 MiB，因此只对
`POST /api/v1/practice-packages/imports` 使用 51 MiB 请求体上限；资料上传仍维持原有
10 MiB 文件和 11 MiB multipart 请求上限。

`/api/v1/credits` 和 `/api/v1/admin/credit-codes` 以用户身份路由至 CreditService；
`/internal/v1/credits` 以服务身份路由。管理员兑换码路由必须位于通用
`/api/v1/admin` AuthService 路由之前，避免被前缀规则截获。

Gateway 不读取 OCR 或模型供应商密钥。`DEEPSEEK_API_KEY`、`BitchSDAU` 等密钥不得进入
Gateway 配置、请求头或日志。

## 信任边界

- 浏览器请求中的 `X-User-Id`、`X-Service-Name`、`X-Service-Key` 和
  `X-Gateway-Key` 会被清除。
- 用户路由通过 AuthService
  `POST /internal/v1/auth/introspections` 验证 Bearer Token，再注入
  `X-User-Id`。
- INTERNAL 路由验证调用方的 `X-Service-Name + X-Service-Key`。转发时
  移除调用方密钥，注入目标服务的 `X-Gateway-Key`，并保留已验证的
  `X-Service-Name`。
- `Authorization` 不透传给业务服务，`Idempotency-Key` 和
  `X-Correlation-Id` 按契约保留。

## 水平扩展约束（必读）

当前实现的两项状态均在**进程内存**中：

| 能力 | 存储 | 多实例后果 |
|---|---|---|
| 限流（`express-rate-limit`） | 内存 Map | 每实例独立配额，N 副本 ≈ N 倍攻击面 |
| 令牌内省缓存 | 内存 LRU | 仅影响命中率，语义仍正确 |

**因此：Gateway 当前部署目标是单实例。** 需要水平扩展时：

1. 限流改为 Redis store（或等价共享存储）后再扩副本；
2. 内省缓存可保持本地，但需接受吊销延迟 = TTL × 副本无关；
3. `/metrics` 也是进程内计数，扩展后需按实例 scrape 或上聚合。

Compose 与 Windows 生产脚本均按单 Gateway 实例编写；不要直接 `docker compose up --scale gateway=2`。

## HttpOnly Cookie 会话（P2-2，默认关闭）

| 变量 | 默认 | 说明 |
|---|---|---|
| `SESSION_COOKIE_ENABLED` | `false` | 总开关。`false` = 纯 Bearer（令牌由前端 sessionStorage 持有，行为与改造前完全一致） |
| `SESSION_COOKIE_SECURE` | `false` | 为 `true` 时 Cookie 带 `Secure`（生产必须开启） |
| `SESSION_COOKIE_MAX_AGE` | 空 | 访问令牌 Cookie 的 Max-Age 秒数；空 = 会话 Cookie（关浏览器即失效），填值即「记住我」 |
| `SESSION_COOKIE_DOMAIN` | 空 | Cookie Domain；留空只发给当前主机（最安全） |

开启后的链路：登录/注册/刷新响应经网关时，`tokens` 被写入 `HttpOnly; SameSite=Lax; Path=/api/`
的 `gr_at` / `gr_rt` Cookie，并从响应体剥离（仅保留 `expiresInSeconds`）。受保护路由无
`Authorization` 头时网关从 `gr_at` 补成 Bearer 走既有内省链；`POST /api/v1/auth/tokens`
请求体缺 `refreshToken` 时由 `gr_rt` 补入；登出清 Cookie。

**双轨兼容**：显式 `Authorization` 头、或刷新请求体显式带 `refreshToken` 的旧客户端完全不受影响
（优先级高于 Cookie）。管理端会话（独立 sessionStorage）不受影响。前端按登录响应里
`tokens.accessToken` 是否为空自动选择模式，无需配置。

**约束**：网关不持有服务端状态，Cookie 内是 AuthService 签发的令牌本身，因此吊销语义不变
（内省缓存 TTL 内最多延迟 30s）。前端与网关跨源部署时，CORS 需放行前端源且前端请求带
`credentials`（已实现）。回滚：改回 `false` 即可，无需整版回退。

## 可观测性

- `GET /healthz`：存活探针。
- `GET /readyz`：探测下游 `/healthz`。
- `GET /metrics`：Prometheus 文本（请求数、状态码、时延和、内省缓存命中/未命中）。默认仅应从内网或本机 scrape。

## 容器

```powershell
docker build -t galreview-gateway .
docker run --rm -p 5000:5000 --env-file .env galreview-gateway
```

在 Compose 网络中，各 `*_SERVICE_URL` 应使用服务 DNS 名和容器端口，例如
`http://knowledge-service:8080`，不能使用容器内的 `localhost`。根目录 Compose 通过
`GATEWAY_HOST_PORT` 把 Gateway 的 `5000` 发布到宿主，默认绑定 `127.0.0.1:5000`，不对公网开放。防火墙的
`5000-5300` 范围只约束这个 published 侧；下游 `*_SERVICE_URL` 是容器内部地址，不受该
范围限制。
