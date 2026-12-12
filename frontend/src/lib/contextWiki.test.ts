import { describe, it, expect } from 'vitest'
import { contextWikiHref } from './contextWiki'

// P3-4.3：路由 → 手册章节映射。wiki 构建产物文件名与 wiki/*.md 同名，中文经 encodeURIComponent。
describe('contextWikiHref', () => {
  it('故事页指向《故事回响》而非《研习册》（更具体的路由优先）', () => {
    expect(contextWikiHref('/projects/abc/story')).toEqual({
      href: `/wiki/${encodeURIComponent('故事回响')}.html`,
      label: '故事回响',
    })
  })

  it('研习册列表与详情指向《研习册与自动成题》', () => {
    expect(contextWikiHref('/projects')?.label).toBe('研习册与自动成题')
    expect(contextWikiHref('/projects/abc')?.label).toBe('研习册与自动成题')
  })

  it('资料、练习、识网、设置、起点各自映射到对应手册', () => {
    expect(contextWikiHref('/materials')?.label).toBe('资料上传与解析')
    expect(contextWikiHref('/practice/session-1')?.label).toBe('答题与智能复习')
    expect(contextWikiHref('/knowledge-graph')?.label).toBe('识网与知识点')
    expect(contextWikiHref('/knowledge')?.label).toBe('识网与知识点')
    expect(contextWikiHref('/settings')?.label).toBe('个人设置')
    expect(contextWikiHref('/home')?.label).toBe('快速开始')
  })

  it('href 指向 /wiki/ 下的中文页面且已做 URL 编码', () => {
    const href = contextWikiHref('/materials')!.href
    expect(href.startsWith('/wiki/')).toBe(true)
    expect(href.endsWith('.html')).toBe(true)
    expect(href).not.toMatch(/[^\x21-\x7e]/)
    expect(decodeURIComponent(href)).toBe('/wiki/藏书阁与资料解析.html')
  })

  it('无对应手册的路由（登录、落地页、管理端、404）不显示入口', () => {
    expect(contextWikiHref('/')).toBeNull()
    expect(contextWikiHref('/login')).toBeNull()
    expect(contextWikiHref('/admin')).toBeNull()
    expect(contextWikiHref('/nope')).toBeNull()
  })
})
