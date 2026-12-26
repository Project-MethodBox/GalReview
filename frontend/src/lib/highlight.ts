/**
 * 资料原文的高亮切分（方案 §7.3「回看原段落」）。
 *
 * 纯字符串处理，不依赖 DOM：资料页拿到引用片段后用它切出命中段，
 * 渲染成 <mark>，让用户一眼看到「这句就是出题依据」。
 */

export interface HighlightSegment {
  text: string
  hit: boolean
}

/** 按 needle 切分文本；needle 为空时整段原样返回（不产生高亮）。 */
export function splitHighlight(text: string, needle: string): HighlightSegment[] {
  const target = needle.trim()
  if (!target) return text ? [{ text, hit: false }] : []
  const segments: HighlightSegment[] = []
  let cursor = 0
  for (;;) {
    const found = text.indexOf(target, cursor)
    if (found < 0) break
    if (found > cursor) segments.push({ text: text.slice(cursor, found), hit: false })
    segments.push({ text: target, hit: true })
    cursor = found + target.length
  }
  if (cursor < text.length) segments.push({ text: text.slice(cursor), hit: false })
  return segments
}
