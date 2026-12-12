import express from 'express';
import type { Request, Response, NextFunction } from 'express';
import { fixRequestBody } from 'http-proxy-middleware';

/**
 * P2-2 HttpOnly Cookie 会话（网关侧）。
 *
 * 模式：令牌仍由 AuthService 签发，网关不持有任何服务端状态；Cookie 只是令牌的
 * 「JS 不可读的存放处」。登录/注册/刷新响应经网关时，把 tokens 写入 HttpOnly Cookie
 * 并从响应体剥离；受保护路由无 Authorization 头时从 Cookie 取令牌走既有内省链。
 * 前端因此读不到令牌（XSS 拿不到），并获得真正的跨标签共享与「记住我」。
 *
 * 双轨：带 Authorization 头、或在 body 里带 refreshToken 的旧客户端完全不受影响；
 * SESSION_COOKIE_ENABLED=false 即回滚纯 Bearer，无需整版回退。
 */

export const ACCESS_COOKIE_NAME = 'gr_at';
export const REFRESH_COOKIE_NAME = 'gr_rt';

export interface SessionCookieOptions {
  enabled: boolean;
  /** 访问令牌 Cookie 的 Max-Age（秒）；null 表示会话 Cookie。 */
  maxAgeSeconds: number | null;
  secure: boolean;
  domain: string | null;
  path: string;
}

export const DEFAULT_SESSION_COOKIE_OPTIONS: SessionCookieOptions = {
  enabled: false,
  maxAgeSeconds: null,
  secure: false,
  domain: null,
  // Path 收窄到 /api/：Cookie 不会随静态资源请求发送
  path: '/api/',
};

/** 刷新 Cookie 不设 Max-Age：寿命交给 AuthService 的轮换/撤销语义控制。 */
export const REFRESH_COOKIE_MAX_AGE_SECONDS = 30 * 24 * 60 * 60;

function serializeCookie(name: string, value: string, options: SessionCookieOptions, maxAgeSeconds: number | null, expire: boolean): string {
  const parts = [`${name}=${expire ? '' : encodeURIComponent(value)}`];
  parts.push(`Path=${options.path}`);
  parts.push('HttpOnly');
  parts.push('SameSite=Lax');
  if (options.secure) parts.push('Secure');
  if (options.domain) parts.push(`Domain=${options.domain}`);
  if (expire) parts.push('Max-Age=0');
  else if (maxAgeSeconds !== null) parts.push(`Max-Age=${Math.floor(maxAgeSeconds)}`);
  return parts.join('; ');
}

function appendSetCookie(res: Response, cookie: string): void {
  const existing = res.getHeader('Set-Cookie');
  if (existing === undefined) {
    res.setHeader('Set-Cookie', cookie);
    return;
  }
  const list = Array.isArray(existing) ? [...existing] : [String(existing)];
  list.push(cookie);
  res.setHeader('Set-Cookie', list);
}

/** 从请求 Cookie 头解析命名值；不存在或为空返回 null。 */
export function readCookie(req: Request, name: string): string | null {
  const header = req.headers.cookie;
  if (!header) return null;
  for (const pair of header.split(';')) {
    const index = pair.indexOf('=');
    if (index < 0 || pair.slice(0, index).trim() !== name) continue;
    const raw = pair.slice(index + 1).trim();
    if (!raw) return null;
    try {
      return decodeURIComponent(raw) || null;
    } catch {
      return raw;
    }
  }
  return null;
}

export function issueSessionCookies(res: Response, tokens: TokenPairLike, options: SessionCookieOptions): void {
  appendSetCookie(res, serializeCookie(ACCESS_COOKIE_NAME, tokens.accessToken, options, options.maxAgeSeconds, false));
  appendSetCookie(res, serializeCookie(REFRESH_COOKIE_NAME, tokens.refreshToken, options, REFRESH_COOKIE_MAX_AGE_SECONDS, false));
}

export function clearSessionCookies(res: Response, options: SessionCookieOptions): void {
  appendSetCookie(res, serializeCookie(ACCESS_COOKIE_NAME, '', options, null, true));
  appendSetCookie(res, serializeCookie(REFRESH_COOKIE_NAME, '', options, null, true));
}

/** 受保护路由前置：无 Authorization 头但有访问 Cookie 时补成 Bearer；后续认证/代理零改动。 */
export function createCookieAuthBridge(options: SessionCookieOptions) {
  return (req: Request, _res: Response, next: NextFunction): void => {
    if (options.enabled && !req.headers.authorization) {
      const token = readCookie(req, ACCESS_COOKIE_NAME);
      if (token) req.headers.authorization = `Bearer ${token}`;
    }
    next();
  };
}

export interface TokenPairLike {
  accessToken: string;
  refreshToken: string;
  expiresInSeconds?: number;
}

const TOKEN_ISSUING_ROUTES: ReadonlyArray<{ method: string; path: string }> = [
  { method: 'POST', path: '/api/v1/auth/sessions' },
  { method: 'POST', path: '/api/v1/auth/registrations' },
  { method: 'POST', path: '/api/v1/auth/tokens' },
];

const LOGOUT_ROUTE_PATTERN = /^\/api\/v1\/auth\/sessions\/[^/]+$/i;

export function requestPathname(req: Request): string {
  try {
    return new URL(req.originalUrl || req.url, 'http://gateway').pathname;
  } catch {
    return req.path;
  }
}

export function isTokenIssuingRequest(req: Request): boolean {
  const path = requestPathname(req);
  return TOKEN_ISSUING_ROUTES.some((route) => route.method === req.method && route.path === path);
}

export function isLogoutRequest(req: Request): boolean {
  return req.method === 'DELETE' && LOGOUT_ROUTE_PATTERN.test(requestPathname(req));
}

/** 刷新请求专用 JSON 解析器：只作用于 POST /auth/tokens，其余路径零开销。 */
export function createRefreshTokenBodyParser(): express.RequestHandler {
  const parser = express.json({ limit: '8kb' });
  return (req: Request, res: Response, next: NextFunction): void => {
    if (req.method !== 'POST' || requestPathname(req) !== '/api/v1/auth/tokens') {
      next();
      return;
    }
    parser(req, res, (error?: unknown) => {
      // 畸形 JSON 交给下游 AuthService 返回 400，保持既有错误语义
      if (error) {
        next();
        return;
      }
      next();
    });
  };
}

/** body 无 refreshToken 时用 Cookie 补入；返回是否改写。改写后由 fixRequestBody 重建上游请求体。 */
export function injectRefreshTokenFromCookie(req: Request, options: SessionCookieOptions): boolean {
  if (!options.enabled) return false;
  const body = (req as unknown as { body?: unknown }).body;
  const record = body && typeof body === 'object' ? (body as { refreshToken?: unknown }) : null;
  if (record && typeof record.refreshToken === 'string' && record.refreshToken.length > 0) return false;
  const refreshToken = readCookie(req, REFRESH_COOKIE_NAME);
  if (!refreshToken) return false;
  const nextBody = { ...(record ?? {}), refreshToken };
  (req as unknown as { body: unknown }).body = nextBody;
  return true;
}

/** 在 proxyReq 阶段把改写后的 req.body 写到上游请求（委托 http-proxy-middleware 的 fixRequestBody）。 */
export function rewriteProxyRequestBody(proxyReq: import('http').ClientRequest, req: Request): void {
  fixRequestBody(proxyReq, req as never);
}

function asTokenPair(value: unknown): TokenPairLike | null {
  if (!value || typeof value !== 'object') return null;
  const pair = value as { accessToken?: unknown; refreshToken?: unknown; expiresInSeconds?: unknown };
  if (typeof pair.accessToken !== 'string' || typeof pair.refreshToken !== 'string') return null;
  return {
    accessToken: pair.accessToken,
    refreshToken: pair.refreshToken,
    expiresInSeconds: typeof pair.expiresInSeconds === 'number' ? pair.expiresInSeconds : 0,
  };
}

/**
 * 解析成功信封里的令牌对，兼容 AuthService 的两种响应形状：
 *  - 登录/注册：data = { session, tokens: {…} }
 *  - 刷新（POST /auth/tokens）：data 直接就是 TokenPair
 */
export function extractTokens(body: unknown): TokenPairLike | null {
  if (!body || typeof body !== 'object') return null;
  const data = (body as { data?: unknown }).data;
  if (!data || typeof data !== 'object') return null;
  const nested = (data as { tokens?: unknown }).tokens;
  return asTokenPair(nested) ?? asTokenPair(data);
}

function stripTokenFields(target: Record<string, unknown>, tokens: TokenPairLike): void {
  // 保留 expiresInSeconds：前端据此安排刷新时机，但不暴露任何令牌字符串
  target.accessToken = '';
  target.refreshToken = '';
  (target as { tokenType?: unknown }).tokenType = 'Bearer';
  (target as { expiresInSeconds?: unknown }).expiresInSeconds = tokens.expiresInSeconds;
}

/** 返回剥离令牌后的 JSON 字节；形状不符返回 null（调用方按原样回写）。 */
export function stripTokensFromResponseBody(raw: Buffer): Buffer | null {
  let parsed: unknown;
  try {
    parsed = JSON.parse(raw.toString('utf8'));
  } catch {
    return null;
  }
  const tokens = extractTokens(parsed);
  if (!tokens) return null;
  const body = parsed as { data: Record<string, unknown> };
  const nested = body.data.tokens;
  if (nested && typeof nested === 'object') {
    stripTokenFields(nested as Record<string, unknown>, tokens);
  } else {
    stripTokenFields(body.data, tokens);
  }
  return Buffer.from(JSON.stringify(body), 'utf8');
}
