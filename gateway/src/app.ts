import express from 'express';
import cors from 'cors';
import type { GatewayConfig } from './config.js';
import { traceContextMiddleware } from './middleware/traceContext.js';
import { createBodyDrain } from './middleware/bodyDrain.js';
import { headerSanitizerMiddleware } from './middleware/headerSanitizer.js';
import { createAuthenticationMiddleware } from './middleware/authentication.js';
import { createIntrospectionCache } from './middleware/introspectionCache.js';
import {
  createMetricsMiddleware,
  createMetricsRegistry,
  instrumentIntrospectionCache,
} from './middleware/metrics.js';
import { createServiceIdentityMiddleware } from './middleware/serviceIdentity.js';
import { createCookieAuthBridge, createRefreshTokenBodyParser } from './middleware/sessionCookies.js';
import { createRateLimiters } from './middleware/rateLimiter.js';
import { errorHandlerMiddleware, notFoundHandler } from './middleware/errorHandler.js';
import { createProxyForRoute } from './proxy/createProxy.js';
import { createMcpRouter } from './mcp/server.js';
import { bodyLimitForRequest } from './limits.js';
import { createHealthRouter } from './routes/health.js';
import { ROUTE_TABLE } from './routes/routeTable.js';
import { buildApiFailure } from './types.js';
import { DEFAULT_SESSION_COOKIE_OPTIONS } from './middleware/sessionCookies.js';

// 阈值集中在 limits.ts，与 chunked 流式计数共用；此处再导出保持既有导入路径不变
export {
  MAX_UPLOAD_BYTES,
  MULTIPART_OVERHEAD_BYTES,
  MAX_UPLOAD_REQUEST_BYTES,
  MAX_PRACTICE_PACKAGE_BYTES,
  MAX_PRACTICE_PACKAGE_REQUEST_BYTES,
} from './limits.js';

/**
 * 创建 Gateway Express 应用
 */
export function createApp(config: GatewayConfig): express.Express {
  const app = express();

  const metrics = createMetricsRegistry();
  const introspectionCache = createIntrospectionCache({
    positiveTtlMs: config.introspectionCache.positiveTtlMs,
    negativeTtlMs: config.introspectionCache.negativeTtlMs,
    maxEntries: config.introspectionCache.maxEntries,
  });
  instrumentIntrospectionCache(introspectionCache, metrics);

  // 客户端 IP 还原策略。默认 false：X-Forwarded-For 一律不采信，req.ip 取
  // socket 对端地址——网关端口可直连时，无条件信任该头等于把匿名限流的桶
  // 键交给调用方，轮换头值即可无限绕过登录/注册/找回密码的爆破防护。
  // 部署在可信反代之后时用 TRUST_PROXY 显式声明该代理的地址/网段。
  app.set('trust proxy', config.trustProxy);

  // ===== 全局中间件 =====
  // 1. 链路追踪
  app.use(traceContextMiddleware);

  // 1.5 早期拒绝（401/403/404/413/429/5xx）时排空 in-flight 请求体：
  // 保证错误信封完整送达客户端（vite/前端代理不再 ECONNABORTED 变裸 5xx），
  // 连接以 FIN 优雅关闭而非 RST；正常代理与无体请求为 no-op
  app.use(createBodyDrain());

  // 2. CORS（只允许明确的前端源）
  app.use(
    cors({
      origin: config.corsOrigins,
      methods: ['GET', 'POST', 'PUT', 'PATCH', 'DELETE', 'OPTIONS'],
      allowedHeaders: [
        'Content-Type',
        'Authorization',
        'X-Correlation-Id',
        'Idempotency-Key',
      ],
      exposedHeaders: ['X-Correlation-Id'],
      credentials: true,
      maxAge: 86400,
    }),
  );

  // 3. 健康检查（无需鉴权和清洗）
  app.use(createHealthRouter(config));

  // 3.1 指标端点（供 scrape；不含鉴权，绑定默认 127.0.0.1）
  app.use(createMetricsMiddleware(metrics));
  app.get('/metrics', (_req, res) => {
    res.setHeader('Content-Type', 'text/plain; version=0.0.4; charset=utf-8');
    res.send(metrics.render());
  });

  // 4. 请求头清洗（剥离客户端伪造的内部身份头）
  app.use(headerSanitizerMiddleware);

  // 4.5 HttpOnly Cookie 会话（P2-2，默认关闭）：刷新路由解析 body 以便缺 refreshToken 时用 Cookie 补入；
  //     其余路径零开销。桥接在认证中间件之前把访问 Cookie 补成 Bearer，认证/代理逻辑零改动。
  const sessionCookies = config.sessionCookies ?? { ...DEFAULT_SESSION_COOKIE_OPTIONS };
  if (sessionCookies.enabled) {
    app.use(createRefreshTokenBodyParser());
    console.log('[Gateway] HttpOnly cookie session enabled (dual-mode: Bearer header still accepted)');
  }

  // 5. 请求体大小限制（通过 Content-Length 早期拒绝超大请求）
  app.use((req, res, next) => {
    const raw = req.headers['content-length'];
    const contentLength = Array.isArray(raw) ? raw[0] : raw;
    if (contentLength) {
      // 使用 req.originalUrl 避免子应用挂载场景下路径解析错误
      const limit = bodyLimitForRequest(req.method, req.originalUrl || req.path);
      const size = parseInt(contentLength, 10);
      if (isNaN(size) || size > limit) {
        const traceId = req.traceId ?? 'unknown';
        res.status(413).json(buildApiFailure('FILE_TOO_LARGE', '请求体超过大小限制', traceId));
        return;
      }
    }
    next();
  });

  // ===== 按路由表注册代理 =====
  const authMiddleware = createAuthenticationMiddleware(config, introspectionCache);
  const cookieAuthBridge = createCookieAuthBridge(sessionCookies);
  const serviceMiddleware = createServiceIdentityMiddleware(config);
  const rateLimiters = createRateLimiters(config);

  for (const route of ROUTE_TABLE) {
    const middlewares: express.RequestHandler[] = [];

    // 先鉴权再限流，使限流器能按 userId 计量
    if (route.auth === 'user') {
      middlewares.push(cookieAuthBridge);
      middlewares.push(authMiddleware);
      middlewares.push(rateLimiters[route.rateLimitCategory]);
    } else if (route.auth === 'service') {
      middlewares.push(serviceMiddleware);
      middlewares.push(rateLimiters[route.rateLimitCategory]);
    } else {
      // public 路由不加鉴权，仅限流
      middlewares.push(rateLimiters[route.rateLimitCategory]);
    }

    // 代理（上游失败计入 metrics，供告警）
    const proxy = createProxyForRoute(
      route,
      config,
      (service, kind) => metrics.onUpstreamFailure(service, kind),
      sessionCookies,
    );
    middlewares.push(proxy as unknown as express.RequestHandler);

    if (route.methods && route.methods.length > 0) {
      console.log(`[Gateway Route] ${route.methods.join(',')} ${route.path} -> ${route.service} (auth: ${route.auth})`);
    } else {
      console.log(`[Gateway Route] ANY ${route.path} -> ${route.service} (auth: ${route.auth})`);
    }

    // 有 methods 约束时按精确方法注册，否则前缀匹配
    if (route.methods && route.methods.length > 0) {
      for (const method of route.methods) {
        const verb = method.toLowerCase() as 'get' | 'post' | 'put' | 'patch' | 'delete';
        app[verb](route.path, ...middlewares);
      }
    } else {
      app.use(route.path, ...middlewares);
    }
  }

  // ===== 只读 MCP（方案 §13.4） =====
  // 需要用户令牌；数据范围等于调用者自己的研习册。不提供任何写工具。
  app.use(
    '/mcp',
    cookieAuthBridge,
    authMiddleware,
    rateLimiters.general,
    createMcpRouter(config),
  );

  // ===== 兜底 =====
  app.use(notFoundHandler);
  app.use(errorHandlerMiddleware);

  return app;
}
