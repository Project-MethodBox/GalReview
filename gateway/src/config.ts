import 'dotenv/config';
import { DEFAULT_SESSION_COOKIE_OPTIONS, type SessionCookieOptions } from './middleware/sessionCookies.js';

export interface ServiceTarget {
  name: string;
  url: string;
  /** 每服务独立密钥；省略则回退到全局 gatewayKey */
  serviceKey?: string;
}

export interface GatewayConfig {
  port: number;
  host?: string;
  gatewayKey: string;
  /**
   * Express `trust proxy` 设置：决定是否根据 X-Forwarded-For 还原客户端 IP。
   * 默认 false —— 只认 socket 对端地址，客户端自带的 XFF 一律忽略，否则任何人
   * 都能靠轮换该头拿到全新的匿名限流桶（登录爆破防护失效）。
   * 网关位于可信反向代理之后时，用 TRUST_PROXY 显式列出该代理的地址/网段
   * （如 `172.18.0.0/16`）或 Express 预设（`loopback` / `uniquelocal`）。
   */
  trustProxy: boolean | number | string;
  corsOrigins: string[];
  defaultTimeoutMs: number;
  uploadTimeoutMs: number;
  /** /readyz 必须可达的核心服务 key；省略时兼容性地探测全部服务 */
  readinessServices?: string[];
  services: Record<string, ServiceTarget>;
  introspectionCache: {
    /** active=true 结果最大缓存时间，会被 token expiresAt 截短 */
    positiveTtlMs: number;
    /** active=false 负缓存时间 */
    negativeTtlMs: number;
    maxEntries: number;
  };
  /**
   * P2-2 HttpOnly Cookie 会话；省略或 enabled=false 即纯 Bearer 模式（向后兼容）。
   */
  sessionCookies?: SessionCookieOptions;
  rateLimit: {
    anonymous: { windowMs: number; max: number };
    upload: { windowMs: number; max: number };
    generation: { windowMs: number; max: number };
    general: { windowMs: number; max: number };
  };
}

function env(key: string, fallback: string): string {
  return process.env[key] ?? fallback;
}

function envInt(key: string, fallback: number): number {
  const v = process.env[key];
  if (!v) return fallback;
  const n = parseInt(v, 10);
  return Number.isNaN(n) ? fallback : n;
}

/**
 * 解析 TRUST_PROXY：未设置或 false/0 → 不信任任何 XFF（默认，最安全）；
 * 纯数字 → 信任的代理跳数；其余按 Express 语法原样传递（IP、CIDR、
 * 逗号分隔列表、loopback/linklocal/uniquelocal 预设）。
 */
function envTrustProxy(key: string): boolean | number | string {
  const raw = process.env[key]?.trim();
  if (!raw) return false;
  const lowered = raw.toLowerCase();
  if (lowered === 'false' || lowered === 'off' || lowered === 'no') return false;
  if (lowered === 'true') return true;
  if (/^\d+$/.test(raw)) return Number.parseInt(raw, 10);
  return raw;
}

export function loadConfig(): GatewayConfig {
  // 生产环境必须显式配置 GATEWAY_KEY，禁止静默使用开发默认密钥。
  const configuredGatewayKey = process.env.GATEWAY_KEY?.trim();
  if (!configuredGatewayKey && process.env.NODE_ENV === 'production') {
    throw new Error('GATEWAY_KEY must be configured when NODE_ENV=production.');
  }
  // 联调/测试兜底：仅非生产环境允许回退到已知开发密钥。
  const gatewayKey = configuredGatewayKey || 'moonstone-local-gateway-key';

  /** 读取每服务独立密钥，回退到全局密钥 */
  const svcKey = (envName: string) => env(envName, gatewayKey);

  const services: Record<string, ServiceTarget> = {
    userService: {
      name: 'UserService',
      url: env('USER_SERVICE_URL', 'http://localhost:5101'),
      serviceKey: svcKey('USER_SERVICE_KEY'),
    },
    authService: {
      name: 'AuthService',
      url: env('AUTH_SERVICE_URL', 'http://localhost:5102'),
      serviceKey: svcKey('AUTH_SERVICE_KEY'),
    },
    fileService: {
      name: 'FileService',
      url: env('FILE_SERVICE_URL', 'http://localhost:5103'),
      serviceKey: svcKey('FILE_SERVICE_KEY'),
    },
    knowledgeService: {
      name: 'KnowledgeService',
      // KnowledgeService 按契约在宿主机统一暴露 5104。
      url: env('KNOWLEDGE_SERVICE_URL', 'http://localhost:5104'),
      serviceKey: svcKey('KNOWLEDGE_SERVICE_KEY'),
    },
    galGameService: {
      name: 'GalGameService',
      url: env('GALGAME_SERVICE_URL', 'http://localhost:5105'),
      serviceKey: svcKey('GALGAME_SERVICE_KEY'),
    },
    renderService: {
      name: 'RenderService',
      url: env('RENDER_SERVICE_URL', 'http://localhost:5106'),
      serviceKey: svcKey('RENDER_SERVICE_KEY'),
    },
    practiceService: {
      name: 'PracticeService',
      url: env('PRACTICE_SERVICE_URL', 'http://localhost:5107'),
      serviceKey: svcKey('PRACTICE_SERVICE_KEY'),
    },
    creditService: {
      name: 'CreditService',
      url: env('CREDIT_SERVICE_URL', 'http://localhost:5108'),
      serviceKey: svcKey('CREDIT_SERVICE_KEY'),
    },
    modelService: {
      name: 'ModelService',
      url: env('MODEL_SERVICE_URL', 'http://localhost:5109'),
      serviceKey: svcKey('MODEL_SERVICE_KEY'),
    },
  };
  const readinessServices = env(
    'READINESS_SERVICES',
    'userService,authService,fileService,knowledgeService,modelService',
  )
    .split(',')
    .map((value) => value.trim())
    .filter(Boolean);
  const unknownReadinessServices = readinessServices.filter(
    (serviceKey) => !services[serviceKey],
  );
  if (unknownReadinessServices.length > 0) {
    throw new Error(
      `READINESS_SERVICES contains unknown service keys: ${unknownReadinessServices.join(', ')}`,
    );
  }

  return {
    port: envInt('GATEWAY_PORT', 5000),
    // Native/local deployments must not become publicly reachable merely by
    // starting the process. Containers explicitly override this to 0.0.0.0.
    host: env('GATEWAY_HOST', '127.0.0.1'),
    gatewayKey,
    trustProxy: envTrustProxy('TRUST_PROXY'),
    corsOrigins: env('CORS_ORIGINS', 'http://localhost:5120,http://localhost:5121,http://localhost:5122')
      .split(',')
      .map((s) => s.trim())
      .filter(Boolean),
    defaultTimeoutMs: envInt('DEFAULT_TIMEOUT_MS', 30_000),
    uploadTimeoutMs: envInt('UPLOAD_TIMEOUT_MS', 120_000),
    readinessServices,
    services,
    introspectionCache: {
      // 默认 30s：登录后高频读接口不必每请求内省；吊销最多延迟一个 TTL。
      positiveTtlMs: envInt('INTROSPECTION_CACHE_TTL_MS', 30_000),
      negativeTtlMs: envInt('INTROSPECTION_NEGATIVE_TTL_MS', 5_000),
      maxEntries: envInt('INTROSPECTION_CACHE_MAX', 10_000),
    },
    sessionCookies: {
      ...DEFAULT_SESSION_COOKIE_OPTIONS,
      enabled: env('SESSION_COOKIE_ENABLED', 'false').toLowerCase() === 'true',
      // SESSION_COOKIE_MAX_AGE 为空 → 会话 Cookie（关浏览器即失效）；设为秒数即「记住我」
      maxAgeSeconds: env('SESSION_COOKIE_MAX_AGE', '') ? envInt('SESSION_COOKIE_MAX_AGE', 0) : null,
      secure: env('SESSION_COOKIE_SECURE', 'false').toLowerCase() === 'true',
      domain: env('SESSION_COOKIE_DOMAIN', '') || null,
    },
    rateLimit: {
      anonymous: {
        windowMs: envInt('RL_ANONYMOUS_WINDOW_MS', 60_000),
        max: envInt('RL_ANONYMOUS_MAX', 20),
      },
      upload: {
        windowMs: envInt('RL_UPLOAD_WINDOW_MS', 60_000),
        max: envInt('RL_UPLOAD_MAX', 10),
      },
      generation: {
        windowMs: envInt('RL_GENERATION_WINDOW_MS', 60_000),
        max: envInt('RL_GENERATION_MAX', 5),
      },
      general: {
        windowMs: envInt('RL_GENERAL_WINDOW_MS', 60_000),
        max: envInt('RL_GENERAL_MAX', 120),
      },
    },
  };
}

