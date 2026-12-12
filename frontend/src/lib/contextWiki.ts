/**
 * 语境化 Wiki 入口（P3-4.3）：按当前路由把用户带到对应的使用手册章节。
 * 页面文件名与 wiki/ 下的 Markdown 同名（构建产物为 /wiki/<名称>.html，中文名经 URL 编码）。
 * 未列出的路由不显示入口，避免给出无关手册。顺序即优先级（更具体的路由在前）。
 */
const CONTEXT_WIKI_PAGES: Array<{ test: (pathname: string) => boolean; page: string; label: string }> = [
  { test: (p) => p.startsWith('/materials'), page: '藏书阁与资料解析', label: '资料上传与解析' },
  { test: (p) => /^\/projects\/[^/]+\/story/.test(p), page: '故事回响', label: '故事回响' },
  { test: (p) => p.startsWith('/projects'), page: '研习册与自动成题', label: '研习册与自动成题' },
  { test: (p) => p.startsWith('/practice/'), page: '答题与智能复习', label: '答题与智能复习' },
  { test: (p) => p.startsWith('/knowledge'), page: '识网与知识点', label: '识网与知识点' },
  { test: (p) => p.startsWith('/settings'), page: '个人设置', label: '个人设置' },
  { test: (p) => p === '/home', page: '快速开始', label: '快速开始' },
]

export function contextWikiHref(pathname: string): { href: string; label: string } | null {
  const entry = CONTEXT_WIKI_PAGES.find((item) => item.test(pathname))
  if (!entry) return null
  return { href: `/wiki/${encodeURIComponent(entry.page)}.html`, label: entry.label }
}
