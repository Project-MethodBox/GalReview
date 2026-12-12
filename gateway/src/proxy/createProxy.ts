import { createProxyMiddleware, type Options } from 'http-proxy-middleware';
import type { ClientRequest } from 'http';
import type { Request, RequestHandler, Response } from 'express';
import type { GatewayConfig } from '../config.js';
import type { RouteEntry } from '../types.js';
import { buildApiFailure } from '../types.js';
import { bodyLimitForRequest } from '../limits.js';
import {
  clearSessionCookies,
  DEFAULT_SESSION_COOKIE_OPTIONS,
  extractTokens,
  injectRefreshTokenFromCookie,
  isLogoutRequest,
  isTokenIssuingRequest,
  issueSessionCookies,
  rewriteProxyRequestBody,
  stripTokensFromResponseBody,
  type SessionCookieOptions,
} from '../middleware/sessionCookies.js';

/** 代理错误分类 */
type ProxyErrorKind = 'timeout' | 'connection' | 'contract' | 'other';

/** 错误关键词列表需要检查的类型集合 */
const TIMEOUT_PATTERNS = ['ETIMEDOUT', 'ESOCKETTIMEDOUT', 'WSAETIMEDOUT', 'timeout'] as const;
const CONNECTION_PATTERNS = [
  'ECONNREFUSED',
  'ECONNRESET',
  'ECONNABORTED',
  'EPIPE',
  'EHOSTUNREACH',
  'ENETUNREACH',
  'ENOTFOUND',
  'EAI_AGAIN',
] as const;

/** 让上游 proxyTimeout 先于客户端请求超时触发，以便返回统一错误信封。 */
const PROXY_ERROR_RESPONSE_GRACE_MS = 1_000;

/** 签发令牌的成功响应缓冲上限：登录链路响应远小于此；超出则放弃改写、原样直通。 */
const MAX_TOKEN_RESPONSE_BYTES = 64 * 1024;

/** 检查是否属于某类错误 */
function matchesPattern(err: NodeJS.ErrnoException, patterns: readonly string[]): boolean {
  const code = err.code ?? '';
  const msg = err.message ?? '';
  return patterns.some((p) => code === p || msg.includes(p));
}

/** 将上游代理错误归类为可响应的种类 */
function classifyProxyError(err: NodeJS.ErrnoException): ProxyErrorKind {
  if (matchesPattern(err, TIMEOUT_PATTERNS)) return 'timeout';
  // Node 的 HTTP 客户端用 HPE_* 表示上游响应无法按 HTTP 契约解析。
  if ((err.code ?? '').startsWith('HPE_')) return 'contract';
  if (matchesPattern(err, CONNECTION_PATTERNS)) return 'connection';
  return 'other';
}

/**
 * selfHandleResponse 模式下的响应转写：http-proxy 不再 pipe，本函数负责把上游响应写给客户端。
 * 仅签发令牌的成功响应需要缓冲改写；其余（错误响应、其它 auth 路由）流式直通。
 */
function relayOrRewriteSessionResponse(
  proxyRes: import('http').IncomingMessage,
  req: Request,
  res: Response,
  sessionCookies: SessionCookieOptions,
): void {
  const status = proxyRes.statusCode ?? 502;
  if (isLogoutRequest(req)) {
    // 登出无论成败都清 Cookie：失败的登出也不应让残留会话继续生效
    clearSessionCookies(res, sessionCookies);
  }

  const rewrite =
    status >= 200 && status < 300 && status !== 204 && isTokenIssuingRequest(req)
    && String(proxyRes.headers['content-type'] ?? '').includes('application/json')
    && Number(proxyRes.headers['content-length'] ?? '0') <= MAX_TOKEN_RESPONSE_BYTES;

  if (!rewrite) {
    // 流式直通：先写头再 pipe，与默认代理行为一致
    res.writeHead(status, proxyRes.headers);
    proxyRes.pipe(res);
    return;
  }

  // 改写路径：必须先收齐 body 再写头——提前 writeHead 会把上游 Content-Length 固化，
  // 改写后的更短 body 永远凑不齐字节数，客户端会一直挂起。
  const chunks: Buffer[] = [];
  let size = 0;
  let overflowed = false;
  proxyRes.on('data', (chunk: Buffer) => {
    if (overflowed) return;
    size += chunk.length;
    if (size > MAX_TOKEN_RESPONSE_BYTES) {
      overflowed = true;
      return;
    }
    chunks.push(chunk);
  });
  proxyRes.on('end', () => {
    if (res.writableEnded) return;
    const raw = Buffer.concat(chunks);
    const stripped = overflowed ? null : stripTokensFromResponseBody(raw);
    const headers = { ...proxyRes.headers };
    if (stripped) {
      issueSessionCookies(res, extractTokenPairOrThrow(raw), sessionCookies);
      headers['content-length'] = String(stripped.length);
      delete headers['transfer-encoding'];
    }
    res.writeHead(status, headers);
    res.end(stripped ?? raw);
  });
  proxyRes.on('error', () => {
    if (!res.writableEnded) {
      res.writeHead(502, { 'Content-Type': 'application/json' });
      res.end(JSON.stringify(buildApiFailure('SERVICE_UNAVAILABLE', '认证服务响应异常', req.traceId ?? 'unknown')));
    }
  });
}

/** 从签发响应体解析 tokens；调用前提是 stripTokensFromResponseBody 已返回非 null。 */
function extractTokenPairOrThrow(raw: Buffer): { accessToken: string; refreshToken: string; expiresInSeconds: number } {
  const parsed: unknown = JSON.parse(raw.toString('utf8'));
  const tokens = extractTokens(parsed);
  if (!tokens) throw new Error('token pair disappeared between strip and extract');
  return { accessToken: tokens.accessToken, refreshToken: tokens.refreshToken, expiresInSeconds: tokens.expiresInSeconds ?? 0 };
}

function requestPath(req: Request): string {
  try {
    return new URL(req.originalUrl || req.url, 'http://gateway').pathname;
  } catch {
    return '/';
  }
}

/** 剥离不应透传下游的原始请求头（令牌、调用方服务凭证） */
function stripSensitiveHeaders(proxyReq: ClientRequest): void {
  proxyReq.removeHeader('authorization');
  proxyReq.removeHeader('x-service-key');
}

/** 错误代码 → HTTP 状态码、错误码和消息 */
const ERROR_MAP: Record<ProxyErrorKind, [number, string, string]> = {
  timeout: [503, 'SERVICE_UNAVAILABLE', '上游服务响应超时'],
  connection: [503, 'SERVICE_UNAVAILABLE', '上游服务暂不可用'],
  contract: [502, 'UPSTREAM_CONTRACT_INVALID', '上游响应不可解析或违反服务契约'],
  other: [503, 'SERVICE_UNAVAILABLE', '上游服务暂不可用'],
};

/**
 * 为指定路由条目创建代理中间件
 * - 注入 Gateway 身份头（X-Gateway-Key）
 * - 注入可信用户身份（X-User-Id）或服务身份（X-Service-Name）
 * - 透传 X-Correlation-Id
 * - 剥离敏感请求头（Authorization、X-Service-Key），防止凭证泄露
 * - 配置超时
 * - 写操作不盲目重试；GET 仅在确认幂等时有限重试
 * - 上游失败时回调 onUpstreamFailure（供 metrics 计数告警）
 */
export function createProxyForRoute(
  route: RouteEntry,
  config: GatewayConfig,
  onUpstreamFailure?: (service: string, kind: string) => void,
  sessionCookies: SessionCookieOptions = DEFAULT_SESSION_COOKIE_OPTIONS,
): RequestHandler {
  const target = config.services[route.service];
  if (!target) {
    throw new Error(`Unknown service "${route.service}" in route "${route.path}"`);
  }
  // Cookie 会话的响应改写（写 Cookie / 剥离 tokens）需要完整接管响应；
  // selfHandleResponse 是实例级选项，故仅签发/登出可能命中的 auth 路由启用，
  // 其余路由沿用默认直通代理，零行为变化。
  const handlesSessionCookies = sessionCookies.enabled && route.service === 'authService'
    && (route.path.startsWith('/api/v1/auth/') || route.path === '/api/v1/auth');

  const timeoutMs = route.timeoutMs ??
    (route.rateLimitCategory === 'upload'
      ? config.uploadTimeoutMs
      : config.defaultTimeoutMs);
  // 使用目标服务的独立密钥，避免全局 key 透传所有下游
  const targetServiceKey = target.serviceKey ?? config.gatewayKey;

  const options: Options<Request, Response> = {
    target: target.url,
    changeOrigin: true,
    // Express 的 app.use(route.path, ...) 会从 req.url 移除已匹配的挂载前缀。
    // 下游服务按完整契约路径注册路由，因此必须以 originalUrl 还原客户端路径。
    pathRewrite: (path, req) => req.originalUrl || path,
    proxyTimeout: timeoutMs,
    timeout: timeoutMs + PROXY_ERROR_RESPONSE_GRACE_MS,
    // 不自动跟随重定向，透传给客户端
    followRedirects: false,
    selfHandleResponse: handlesSessionCookies,
    // 注入静态头：X-Gateway-Key（每个服务密钥固定，通过 headers 字段一次性设置）
    headers: {
      'X-Gateway-Key': targetServiceKey,
    },
    // 使用 on 注册事件处理器：
    // 必须通过 on.error 注册错误处理器，http-proxy-middleware v3 仅当 on.error 存在时
    // 才会跳过默认的 errorResponsePlugin（否则默认插件先注册并返回 504 纯文本，
    // 覆盖本网关的统一 JSON 错误信封）。plugins 适用于中间件式扩展，不适用于覆盖默认错误响应。
    on: {
      proxyReq: (proxyReq, req: Request, res: Response) => {
        // 剥离客户端原始敏感头，防止凭证泄露给下游
        stripSensitiveHeaders(proxyReq);

        // 无 Content-Length 的 chunked 请求绕过了 app.ts 的体积早拒（那里只能读
        // Content-Length），流式计数补齐同一上限。计数器在此挂载：http-proxy 紧接
        // 本事件同步执行 req.pipe(proxyReq)，先于任何 data 事件，因此不会丢字节。
        if (req.headers['content-length'] === undefined && req.headers['transfer-encoding'] !== undefined) {
          const limit = bodyLimitForRequest(req.method, req.originalUrl || req.url);
          let streamed = 0;
          req.on('data', (chunk: Buffer) => {
            streamed += chunk.length;
            if (streamed <= limit) return;
            req.removeAllListeners('data');
            proxyReq.destroy();
            if (!res.headersSent) {
              res.status(413).json(buildApiFailure('FILE_TOO_LARGE', '请求体超过大小限制', req.traceId ?? 'unknown'));
            } else if (!res.writableEnded) {
              res.end();
            }
          });
        }

        // 注入链路追踪
        if (req.traceId) {
          proxyReq.setHeader('X-Correlation-Id', req.traceId);
        }

        // 用户路由：注入可信用户身份
        if (route.auth === 'user' && req.gatewayUserId) {
          proxyReq.setHeader('X-User-Id', req.gatewayUserId);
        }

        // 服务路由：注入服务名称（已通过 serviceIdentity 中间件验证）
        if (route.auth === 'service' && req.gatewayServiceName) {
          proxyReq.setHeader('X-Service-Name', req.gatewayServiceName);
        }

        // HttpOnly Cookie 会话：刷新路由的请求体已被 express.json() 消费进 req.body，
        // 必须由 fixRequestBody 重建上游请求体——否则 req.pipe 写不出字节、上游等 body 挂死。
        // 先尝试用刷新 Cookie 补入缺失的 refreshToken；无论是否补入，只要 body 被解析过就要重建。
        // 必须放在本处理器的最后：fixRequestBody 内部的 write() 会 flush 请求头，
        // 之后再 setHeader 会抛 ERR_HTTP_HEADERS_SENT。
        if (sessionCookies.enabled) {
          injectRefreshTokenFromCookie(req, sessionCookies);
          rewriteProxyRequestBody(proxyReq, req);
        }
      },
      proxyRes: (proxyRes, req: Request, res: Response) => {
        if (!handlesSessionCookies) return;
        void relayOrRewriteSessionResponse(proxyRes, req, res, sessionCookies);
      },
      error: (err, req, res) => {
        // 响应已发送或不是 HTTP 响应对象则跳过
        if (!res || !('writeHead' in res) || res.headersSent) return;

        const traceId = req.traceId ?? 'unknown';
        const proxyError = err as NodeJS.ErrnoException;
        const kind = classifyProxyError(proxyError);
        const [status, errorCode, message] = ERROR_MAP[kind];

        console.error(JSON.stringify({
          timestamp: new Date().toISOString(),
          level: 'error',
          event: 'gateway_upstream_proxy_error',
          traceId,
          method: req.method,
          path: requestPath(req),
          targetService: route.service,
          upstream: target.url,
          kind,
          code: proxyError.code ?? 'UNKNOWN',
          status,
        }));
        onUpstreamFailure?.(route.service, kind);

        const payload = JSON.stringify(buildApiFailure(errorCode, message, traceId));
        // 显式 Content-Length：避免 chunked 编码下客户端需等待终结块才能
        // 判定响应完成（bodyDrain 会先冲刷信封、延迟终结以排空请求体）
        res.writeHead(status, {
          'Content-Type': 'application/json',
          'Content-Length': Buffer.byteLength(payload),
        });
        res.end(payload);
      },
    },
  };

  return createProxyMiddleware(options) as RequestHandler;
}
