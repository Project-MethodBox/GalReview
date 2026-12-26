import { describe, expect, it } from 'vitest'
import { splitHighlight } from './highlight'

describe('资料原文高亮（方案 §7.3）', () => {
  it('命中片段单独成段，其余保持原样', () => {
    expect(splitHighlight('能量守恒定律很重要', '守恒')).toEqual([
      { text: '能量', hit: false },
      { text: '守恒', hit: true },
      { text: '定律很重要', hit: false },
    ])
  })

  it('多处命中都会标出来', () => {
    const segments = splitHighlight('守恒，守恒', '守恒')
    expect(segments.filter((segment) => segment.hit)).toHaveLength(2)
  })

  it('没有引用片段时整段返回且不产生高亮', () => {
    expect(splitHighlight('一段资料', '  ')).toEqual([{ text: '一段资料', hit: false }])
    expect(splitHighlight('', '守恒')).toEqual([])
  })
})
