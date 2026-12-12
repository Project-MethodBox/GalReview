import { describe, it, expect, beforeEach, vi } from 'vitest'
import { clearSession, isCookieSession, readSession, saveSession, updateSessionTokens } from './session'
import type { AuthSessionResponse, TokenPair } from '../types/api'

/**
 * vitest 跑在 node 环境（见 vitest.config.ts）。这里**不依赖任何 Node 内置全局**：
 *  - Node 22 没有 Storage / sessionStorage / window；
 *  - Node 26 开始内置了实验性的全局 Storage 与 sessionStorage。
 * 两种运行时下测试行为必须一致，因此全部使用本文件自己持有的内存实现与事件桩，
 * 且不写 `implements Storage`（那会引用随 Node 版本而异的全局构造函数）。
 */
interface StorageLike {
  readonly length: number
  clear(): void
  getItem(key: string): string | null
  key(index: number): string | null
  removeItem(key: string): void
  setItem(key: string, value: string): void
}

class MemoryStorage implements StorageLike {
  private data = new Map<string, string>()
  get length() { return this.data.size }
  clear() { this.data.clear() }
  getItem(key: string) { return this.data.get(key) ?? null }
  key(index: number) { return [...this.data.keys()][index] ?? null }
  removeItem(key: string) { this.data.delete(key) }
  setItem(key: string, value: string) { this.data.set(key, String(value)) }
}

// session.ts 用 window.dispatchEvent 广播会话变化；提供最小事件目标
const listeners = new Map<string, Set<EventListener>>()
const windowStub = {
  addEventListener(type: string, fn: EventListener) { listeners.set(type, (listeners.get(type) ?? new Set()).add(fn)) },
  removeEventListener(type: string, fn: EventListener) { listeners.get(type)?.delete(fn) },
  dispatchEvent(event: Event) { for (const fn of listeners.get(event.type) ?? []) fn(event); return true },
}

const sessionStore = new MemoryStorage()
const localStore = new MemoryStorage()
// 强制覆盖：即便运行时自带这些全局（Node 26+），也保证被测代码用的是本文件持有的实例，
// 这样下面的故障注入才能精确命中，而不是打在原生实现上。
Object.defineProperty(globalThis, 'sessionStorage', { value: sessionStore, configurable: true, writable: true })
Object.defineProperty(globalThis, 'localStorage', { value: localStore, configurable: true, writable: true })
Object.defineProperty(globalThis, 'window', { value: windowStub, configurable: true, writable: true })

function resetStorage() {
  sessionStore.clear()
  localStore.clear()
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
    // 作用于自己持有的实例，而不是 Storage.prototype（后者在 Node 22 上不存在）
    vi.spyOn(sessionStore, 'getItem').mockImplementation(() => { throw new Error('blocked') })
    expect(isCookieSession()).toBe(false)
  })

  it('storage 读失败时 readSession 安全返回 null', () => {
    saveSession(cookieSession())
    vi.spyOn(sessionStore, 'getItem').mockImplementation(() => { throw new Error('blocked') })
    expect(readSession()).toBeNull()
  })

  it('登出时 sessionStorage 不可用：不抛出，仍清理 localStorage 并广播会话变化', () => {
    saveSession(cookieSession())
    localStore.setItem('galreview.profile', '{"userId":"x"}')
    let broadcast = 0
    window.addEventListener('galreview:session', () => { broadcast += 1 })
    // 模拟隐私模式/存储被禁用：sessionStorage 的删除全部失败
    vi.spyOn(sessionStore, 'removeItem').mockImplementation(() => { throw new Error('SecurityError') })
    expect(() => clearSession()).not.toThrow()
    // Protected/AppShell 依赖该事件来失效界面；漏发会停留在死会话
    expect(broadcast).toBe(1)
    // 其它存储的清理不因 sessionStorage 失败而被跳过
    expect(localStore.getItem('galreview.profile')).toBeNull()
  })

  it('登出时 localStorage 不可用：sessionStorage 仍被清理且广播会话变化', () => {
    saveSession(bearerSession())
    let broadcast = 0
    window.addEventListener('galreview:session', () => { broadcast += 1 })
    vi.spyOn(localStore, 'removeItem').mockImplementation(() => { throw new Error('SecurityError') })
    expect(() => clearSession()).not.toThrow()
    expect(readSession()).toBeNull()
    expect(broadcast).toBe(1)
  })

  // 仅让指定键的写入失败，其余键走真实实现（mockImplementation 会整体替换方法，
  // 不透传会让无关写入被静默丢弃，使断言失真）
  function failWritesTo(failingKey: string, message: string) {
    const realSetItem = sessionStore.setItem.bind(sessionStore)
    vi.spyOn(sessionStore, 'setItem').mockImplementation((key: string, value: string) => {
      if (key === failingKey) throw new Error(message)
      realSetItem(key, value)
    })
  }

  it('会话写入失败时不留下半写入的 cookie 模式标记', () => {
    failWritesTo('galreview.session', 'QuotaExceededError')
    expect(() => saveSession(cookieSession())).toThrow('QuotaExceededError')
    // 会话没保存成功，就绝不能被判定为有效 Cookie 会话
    expect(isCookieSession()).toBe(false)
    expect(readSession()).toBeNull()
  })

  it('cookie 模式标记写入失败时会话仍被保存（回落为无令牌的 Bearer 语义）', () => {
    failWritesTo('galreview.cookie-session', 'QuotaExceededError')
    expect(() => saveSession(cookieSession())).not.toThrow()
    expect(readSession()?.session.sessionId).toBe(sessionMeta.sessionId)
    expect(isCookieSession()).toBe(false)
  })
})
