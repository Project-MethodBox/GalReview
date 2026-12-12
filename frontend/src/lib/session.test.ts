import { describe, it, expect, beforeEach, vi } from 'vitest'
import { clearSession, isCookieSession, readSession, saveSession, updateSessionTokens } from './session'
import type { AuthSessionResponse, TokenPair } from '../types/api'

// vitest 跑在 node 环境（见 vitest.config.ts），没有 Web Storage：提供最小内存实现。
class MemoryStorage implements Storage {
  private data = new Map<string, string>()
  get length() { return this.data.size }
  clear() { this.data.clear() }
  getItem(key: string) { return this.data.get(key) ?? null }
  key(index: number) { return [...this.data.keys()][index] ?? null }
  removeItem(key: string) { this.data.delete(key) }
  setItem(key: string, value: string) { this.data.set(key, String(value)) }
}
// session.ts 用 window.dispatchEvent 广播会话变化；node 环境提供最小事件目标
const listeners = new Map<string, Set<EventListener>>()
const windowStub = {
  addEventListener(type: string, fn: EventListener) { listeners.set(type, (listeners.get(type) ?? new Set()).add(fn)) },
  removeEventListener(type: string, fn: EventListener) { listeners.get(type)?.delete(fn) },
  dispatchEvent(event: Event) { for (const fn of listeners.get(event.type) ?? []) fn(event); return true },
}
Object.assign(globalThis, { sessionStorage: new MemoryStorage(), localStorage: new MemoryStorage(), window: windowStub })

function resetStorage() {
  sessionStorage.clear()
  localStorage.clear()
  vi.restoreAllMocks()
}

const sessionMeta = { sessionId: '22222222-2222-4222-8222-222222222222', userId: '11111111-1111-4111-8111-111111111111', status: 'ACTIVE' }

function bearerSession(): AuthSessionResponse {
  return { session: sessionMeta, tokens: { accessToken: 'at', refreshToken: 'rt', tokenType: 'Bearer', expiresInSeconds: 3600 } } as AuthSessionResponse
}

function cookieSession(): AuthSessionResponse {
  // 网关剥离令牌后的形状：字符串为空，仅保留过期时间
  return { session: sessionMeta, tokens: { accessToken: '', refreshToken: '', tokenType: 'Bearer', expiresInSeconds: 3600 } } as AuthSessionResponse
}

describe('session cookie-mode detection', () => {
  beforeEach(resetStorage)

  it('Bearer 模式：保存含令牌的会话后不是 cookie 模式', () => {
    saveSession(bearerSession())
    expect(isCookieSession()).toBe(false)
    expect(readSession()?.tokens.accessToken).toBe('at')
  })

  it('Cookie 模式：登录响应令牌为空即进入 cookie 模式，仅保留 session 元信息', () => {
    saveSession(cookieSession())
    expect(isCookieSession()).toBe(true)
    const stored = readSession()
    expect(stored?.session.sessionId).toBe(sessionMeta.sessionId)
    expect(stored?.tokens.accessToken).toBe('')
    expect(JSON.stringify(stored)).not.toContain('at-')
  })

  it('Cookie 模式：刷新只更新过期时间，不写入任何令牌', () => {
    saveSession(cookieSession())
    updateSessionTokens({ accessToken: '', refreshToken: '', tokenType: 'Bearer', expiresInSeconds: 7200 } as TokenPair)
    expect(readSession()?.tokens.expiresInSeconds).toBe(7200)
    expect(isCookieSession()).toBe(true)
  })

  it('Bearer 模式：刷新写入新令牌对', () => {
    saveSession(bearerSession())
    updateSessionTokens({ accessToken: 'at2', refreshToken: 'rt2', tokenType: 'Bearer', expiresInSeconds: 3600 } as TokenPair)
    expect(readSession()?.tokens.accessToken).toBe('at2')
    expect(isCookieSession()).toBe(false)
  })

  it('模式可切换：从 cookie 模式重新以 Bearer 登录会清除标记', () => {
    saveSession(cookieSession())
    expect(isCookieSession()).toBe(true)
    saveSession(bearerSession())
    expect(isCookieSession()).toBe(false)
  })

  it('登出清除 cookie 模式标记', () => {
    saveSession(cookieSession())
    clearSession()
    expect(isCookieSession()).toBe(false)
    expect(readSession()).toBeNull()
  })

  it('storage 不可用时 isCookieSession 安全返回 false', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => { throw new Error('blocked') })
    expect(isCookieSession()).toBe(false)
  })
})
