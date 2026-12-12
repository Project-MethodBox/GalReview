import type { AuthSessionResponse, TokenPair, UserProfile } from '../types/api'

const SESSION_KEY = 'galreview.session'
const PROFILE_KEY = 'galreview.profile'

/**
 * 会话存储有两种模式，由网关开关 SESSION_COOKIE_ENABLED 决定，前端自适应：
 *
 *  - Bearer 模式（默认）：会话（含 Access/Refresh Token）存 sessionStorage，
 *    请求手动附带 Authorization 头。关闭标签页即失效。
 *  - Cookie 模式（P2-2）：网关把令牌写入 HttpOnly Cookie 并从响应体剥离，
 *    前端只保存非敏感的 session 元信息（sessionId 等，用于登出与校验），
 *    请求依赖浏览器自动携带 Cookie（credentials: 'include'）。JS 读不到令牌，
 *    跨标签共享天然成立，「记住我」由网关的 Cookie Max-Age 实现。
 *
 * 判定：登录/注册响应里 tokens.accessToken 为空串即 Cookie 模式。
 */
const sessionStore = (): Storage => sessionStorage
/** Cookie 模式标记：与 session 同生命周期（sessionStorage），登出时一并清除。 */
const COOKIE_MODE_KEY = 'galreview.cookie-session'

export type StoredSession = AuthSessionResponse

/** 当前是否处于 HttpOnly Cookie 会话模式。 */
export function isCookieSession(): boolean {
  try {
    return sessionStore().getItem(COOKIE_MODE_KEY) === '1'
  } catch {
    return false
  }
}

export function readSession(): StoredSession | null {
  try {
    const raw = sessionStore().getItem(SESSION_KEY)
    return raw ? (JSON.parse(raw) as StoredSession) : null
  } catch {
    return null
  }
}

export function saveSession(session: StoredSession): void {
  // Cookie 模式判定：网关剥离令牌后 accessToken 为空串
  const cookieMode = !session.tokens?.accessToken
  const store = sessionStore()
  // 先写会话、后写标记：若会话写入失败（配额/隐私模式），不留下半写入的 cookie 模式标记，
  // 否则 isCookieSession() 会误判为有效 Cookie 会话。
  store.setItem(SESSION_KEY, JSON.stringify(session))
  try {
    if (cookieMode) store.setItem(COOKIE_MODE_KEY, '1')
    else store.removeItem(COOKIE_MODE_KEY)
  } catch {
    // 标记写不进去只影响模式判定（回落 Bearer 语义），会话本身已保存
  }
  window.dispatchEvent(new Event('galreview:session'))
}

export function updateSessionTokens(tokens: TokenPair): void {
  const current = readSession()
  if (!current) return
  // Cookie 模式下刷新响应不含令牌，只更新过期时间；令牌已由网关写入 Cookie
  if (isCookieSession() && !tokens.accessToken) {
    saveSession({ ...current, tokens: { ...current.tokens, expiresInSeconds: tokens.expiresInSeconds } })
    return
  }
  saveSession({ ...current, tokens })
}

export function clearSession(): void {
  // 每一步独立容错：任一存储不可用（隐私模式、配额、被禁用）都不能中断后续清理，
  // 更不能跳过最后的广播——Protected/AppShell 依赖 galreview:session 事件来失效界面，
  // 否则会停留在「已登出但界面仍认为已登录」的死会话状态。
  const attempt = (action: () => void) => {
    try {
      action()
    } catch {
      // 单个键清理失败不影响其余清理与广播
    }
  }
  attempt(() => sessionStore().removeItem(SESSION_KEY))
  attempt(() => sessionStore().removeItem(COOKIE_MODE_KEY))
  attempt(() => localStorage.removeItem(PROFILE_KEY))
  // 兼容旧版本误写入 localStorage 的会话
  attempt(() => localStorage.removeItem(SESSION_KEY))
  window.dispatchEvent(new Event('galreview:session'))
}

export function readProfile(): UserProfile | null {
  try {
    const raw = localStorage.getItem(PROFILE_KEY)
    return raw ? (JSON.parse(raw) as UserProfile) : null
  } catch {
    return null
  }
}

export function saveProfile(profile: UserProfile): void {
  localStorage.setItem(PROFILE_KEY, JSON.stringify(profile))
}
