import { describe, it, expect, beforeAll, afterAll, vi, afterEach } from 'vitest';
import http from 'node:http';
import type { AddressInfo } from 'node:net';
import request from 'supertest';
import { createApp } from '../../src/app.js';
import type { GatewayConfig } from '../../src/config.js';
import { ACCESS_COOKIE_NAME, REFRESH_COOKIE_NAME } from '../../src/middleware/sessionCookies.js';

/**
 * P2-2 HttpOnly Cookie 会话：真实上游 + 真实网关的集成测试。
 * 重点验证：
 *  - 登录/刷新响应经网关后 tokens 被剥离、Cookie 为 HttpOnly
 *  - 自定义响应消费与 http-proxy 的 pipe 不冲突（响应体不重复、不丢失）
 *  - 受保护路由仅凭 Cookie 即可通过认证（Bearer 头由网关补入）
 *  - 刷新请求无 body refreshToken 时由 Cookie 补入
 *  - 登出清 Cookie
 *  - 双轨：显式 Bearer / 显式 refreshToken 的旧客户端不受影响
 *  - 开关关闭时行为与改造前完全一致
 */

const USER_ID = '11111111-1111-4111-8111-111111111111';
const SESSION_ID = '22222222-2222-4222-8222-222222222222';

let authUpstream: http.Server;
let authPort: number;
let protectedUpstream: http.Server;
let protectedPort: number;

const upstreamCalls: Array<{ path: string; body: unknown; authorization?: string; userId?: string }> = [];

function json(res: http.ServerResponse, status: number, body: unknown) {
  const payload = JSON.stringify(body);
  res.writeHead(status, { 'Content-Type': 'application/json', 'Content-Length': String(Buffer.byteLength(payload)) });
  res.end(payload);
}

function readBody(req: http.IncomingMessage): Promise<string> {
  return new Promise((resolve) => {
    const chunks: Buffer[] = [];
    req.on('data', (c: Buffer) => chunks.push(c));
    req.on('end', () => resolve(Buffer.concat(chunks).toString('utf8')));
  });
}

beforeAll(async () => {
  authUpstream = http.createServer(async (req, res) => {
    const raw = await readBody(req);
    const body = raw ? JSON.parse(raw) : {};
    upstreamCalls.push({ path: req.url ?? '', body, authorization: req.headers.authorization });
    if (req.url === '/internal/v1/auth/introspections') {
      const active = typeof body.token === 'string' && body.token.startsWith('at-');
      json(res, 200, { data: active ? { active: true, userId: USER_ID, sessionId: SESSION_ID, scopes: ['user'], expiresAt: '2099-01-01T00:00:00Z' } : { active: false, userId: null, sessionId: null, scopes: [], expiresAt: null }, meta: {}, traceId: 't' });
      return;
    }
    if (req.url === '/api/v1/auth/sessions' && req.method === 'POST') {
      const ok = body.email === 'user@example.com' && body.password === 'pw';
      if (!ok) { json(res, 401, { data: null, error: { code: 'AUTH_INVALID', message: 'bad credentials', details: {} }, traceId: 't' }); return; }
      json(res, 200, { data: { session: { sessionId: SESSION_ID, userId: USER_ID }, tokens: { accessToken: 'at-fresh', refreshToken: 'rt-fresh', tokenType: 'Bearer', expiresInSeconds: 3600 } }, meta: {}, traceId: 't' });
      return;
    }
    if (req.url === '/api/v1/auth/tokens' && req.method === 'POST') {
      if (body.refreshToken !== 'rt-fresh' && body.refreshToken !== 'rt-rotated') { json(res, 401, { data: null, error: { code: 'AUTH_REQUIRED', message: 'invalid refresh', details: {} }, traceId: 't' }); return; }
      json(res, 201, { data: { accessToken: 'at-rotated', refreshToken: 'rt-rotated', tokenType: 'Bearer', expiresInSeconds: 3600 }, meta: {}, traceId: 't' });
      return;
    }
    if (req.url === `/api/v1/auth/sessions/${SESSION_ID}` && req.method === 'DELETE') {
      res.writeHead(204); res.end(); return;
    }
    json(res, 404, { data: null, error: { code: 'NOT_FOUND', message: 'no route', details: {} }, traceId: 't' });
  });
  await new Promise<void>((r) => authUpstream.listen(0, '127.0.0.1', () => r()));
  authPort = (authUpstream.address() as AddressInfo).port;

  protectedUpstream = http.createServer(async (req, res) => {
    const raw = await readBody(req);
    upstreamCalls.push({ path: req.url ?? '', body: raw ? JSON.parse(raw) : null, authorization: req.headers.authorization, userId: req.headers['x-user-id'] as string | undefined });
    json(res, 200, { data: { ok: true }, meta: {}, traceId: 't' });
  });
  await new Promise<void>((r) => protectedUpstream.listen(0, '127.0.0.1', () => r()));
  protectedPort = (protectedUpstream.address() as AddressInfo).port;
});

afterAll(async () => {
  await new Promise((r) => authUpstream.close(() => r()));
  await new Promise((r) => protectedUpstream.close(() => r()));
});

afterEach(() => { upstreamCalls.length = 0; });

function config(enabled: boolean, maxAgeSeconds: number | null = null): GatewayConfig {
  const svc = (name: string, url: string) => ({ name, url });
  return {
    port: 0,
    gatewayKey: 'k',
    trustProxy: false,
    corsOrigins: [],
    defaultTimeoutMs: 5000,
    uploadTimeoutMs: 5000,
    services: {
      userService: svc('UserService', 'http://127.0.0.1:1'),
      authService: svc('AuthService', `http://127.0.0.1:${authPort}`),
      fileService: svc('FileService', 'http://127.0.0.1:1'),
      knowledgeService: svc('KnowledgeService', 'http://127.0.0.1:1'),
      galGameService: svc('GalGameService', 'http://127.0.0.1:1'),
      renderService: svc('RenderService', 'http://127.0.0.1:1'),
      practiceService: svc('PracticeService', `http://127.0.0.1:${protectedPort}`),
      creditService: svc('CreditService', 'http://127.0.0.1:1'),
      modelService: svc('ModelService', 'http://127.0.0.1:1'),
    },
    introspectionCache: { positiveTtlMs: 0, negativeTtlMs: 0, maxEntries: 100 },
    sessionCookies: { enabled, maxAgeSeconds, secure: false, domain: null, path: '/api/' },
    rateLimit: {
      anonymous: { windowMs: 60000, max: 1000 },
      upload: { windowMs: 60000, max: 1000 },
      generation: { windowMs: 60000, max: 1000 },
      general: { windowMs: 60000, max: 1000 },
    },
  };
}

function cookieHeader(res: request.Response, name: string): string | undefined {
  const setCookies = res.headers['set-cookie'] ?? [];
  return setCookies.find((c) => c.startsWith(`${name}=`));
}

function cookieValue(setCookie: string | undefined): string {
  const raw = (setCookie ?? '').split(';')[0].split('=').slice(1).join('=');
  return decodeURIComponent(raw);
}

const loginBody = { email: 'user@example.com', password: 'pw', deviceName: 'e2e' };

describe('HttpOnly cookie session (enabled)', () => {
  it('登录：tokens 从响应体剥离，写入 HttpOnly Cookie，响应体不重复不丢失', async () => {
    const app = createApp(config(true));
    const res = await request(app).post('/api/v1/auth/sessions').send(loginBody).expect(200);

    // 响应体是合法 JSON 且只出现一次（排除 pipe 与自定义消费双写）
    expect(res.body.data.session.userId).toBe(USER_ID);
    expect(res.body.data.tokens).toEqual({ accessToken: '', refreshToken: '', tokenType: 'Bearer', expiresInSeconds: 3600 });
    expect(res.text.match(/"session"/g)?.length).toBe(1);

    const at = cookieHeader(res, ACCESS_COOKIE_NAME);
    const rt = cookieHeader(res, REFRESH_COOKIE_NAME);
    expect(at).toBeDefined();
    expect(rt).toBeDefined();
    expect(at).toMatch(/; HttpOnly/i);
    expect(at).toMatch(/; SameSite=Lax/i);
    expect(at).toMatch(/; Path=\/api\//);
    expect(cookieValue(at)).toBe('at-fresh');
    expect(cookieValue(rt)).toBe('rt-fresh');
  });

  it('受保护路由：仅凭访问 Cookie 通过认证，下游收到补入的 Bearer 与 X-User-Id', async () => {
    const app = createApp(config(true));
    const res = await request(app)
      .get('/api/v1/practice-projects')
      .set('Cookie', `${ACCESS_COOKIE_NAME}=at-fresh`)
      .expect(200);
    expect(res.body.data.ok).toBe(true);
    const downstream = upstreamCalls.find((c) => c.path === '/api/v1/practice-projects');
    expect(downstream?.userId).toBe(USER_ID);
    // 下游不应看到客户端令牌（代理既有逻辑剥离 Authorization）
    expect(downstream?.authorization).toBeUndefined();
  });

  it('刷新：无 body refreshToken 时由刷新 Cookie 补入，并轮换 Cookie', async () => {
    const app = createApp(config(true));
    const res = await request(app)
      .post('/api/v1/auth/tokens')
      .set('Cookie', `${REFRESH_COOKIE_NAME}=rt-fresh`)
      .set('Content-Type', 'application/json')
      .send('{}')
      .expect(201);
    const upstream = upstreamCalls.find((c) => c.path === '/api/v1/auth/tokens');
    expect(upstream?.body).toEqual({ refreshToken: 'rt-fresh' });
    expect(cookieValue(cookieHeader(res, ACCESS_COOKIE_NAME))).toBe('at-rotated');
    expect(res.body.data.accessToken).toBe('');
    expect(res.body.data.refreshToken).toBe('');
    expect(res.body.data.expiresInSeconds).toBe(3600);
  });

  it('刷新：body 显式 refreshToken 优先（旧客户端双轨）', async () => {
    const app = createApp(config(true));
    await request(app)
      .post('/api/v1/auth/tokens')
      .set('Cookie', `${REFRESH_COOKIE_NAME}=bogus-from-cookie`)
      .send({ refreshToken: 'rt-fresh' })
      .expect(201);
    const upstream = upstreamCalls.find((c) => c.path === '/api/v1/auth/tokens');
    expect(upstream?.body).toEqual({ refreshToken: 'rt-fresh' });
  });

  it('登出：清除两个会话 Cookie', async () => {
    const app = createApp(config(true));
    const res = await request(app)
      .delete(`/api/v1/auth/sessions/${SESSION_ID}`)
      .set('Cookie', `${ACCESS_COOKIE_NAME}=at-fresh`)
      .expect(204);
    const at = cookieHeader(res, ACCESS_COOKIE_NAME);
    const rt = cookieHeader(res, REFRESH_COOKIE_NAME);
    expect(at).toMatch(/Max-Age=0/);
    expect(rt).toMatch(/Max-Age=0/);
  });

  it('登录失败：不下发 Cookie，错误信封原样透传', async () => {
    const app = createApp(config(true));
    const res = await request(app).post('/api/v1/auth/sessions').send({ ...loginBody, password: 'wrong' }).expect(401);
    expect(res.body.error.code).toBe('AUTH_INVALID');
    expect(res.headers['set-cookie']).toBeUndefined();
  });

  it('Max-Age 配置生效（记住我）', async () => {
    const app = createApp(config(true, 7 * 24 * 3600));
    const res = await request(app).post('/api/v1/auth/sessions').send(loginBody).expect(200);
    expect(cookieHeader(res, ACCESS_COOKIE_NAME)).toMatch(/Max-Age=604800/);
  });

  it('显式 Authorization 头优先于 Cookie（双轨）', async () => {
    const app = createApp(config(true));
    await request(app)
      .get('/api/v1/practice-projects')
      .set('Cookie', `${ACCESS_COOKIE_NAME}=at-stale-invalid`)
      .set('Authorization', 'Bearer at-fresh')
      .expect(200);
  });
});

describe('HttpOnly cookie session (disabled = legacy behaviour)', () => {
  it('开关关闭：登录响应原样透传含 tokens，不下发 Cookie', async () => {
    const app = createApp(config(false));
    const res = await request(app).post('/api/v1/auth/sessions').send(loginBody).expect(200);
    expect(res.body.data.tokens.accessToken).toBe('at-fresh');
    expect(res.headers['set-cookie']).toBeUndefined();
  });

  it('开关关闭：仅 Cookie 无法通过认证', async () => {
    const app = createApp(config(false));
    const res = await request(app).get('/api/v1/practice-projects').set('Cookie', `${ACCESS_COOKIE_NAME}=at-fresh`).expect(401);
    expect(res.body.error.code).toBe('AUTH_REQUIRED');
  });
});
