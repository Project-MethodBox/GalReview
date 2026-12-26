import { describe, expect, it } from 'vitest'
import { diffAnswer, diffSummary } from './answerDiff'

describe('输入比对 diff（方案 §7.2）', () => {
  it('相同的字标成 correct，不同的字分别标 wrong 与 missing', () => {
    const segments = diffAnswer('压力', '压强')
    expect(segments).toEqual([
      { kind: 'correct', text: '压' },
      { kind: 'missing', text: '力' },
      { kind: 'wrong', text: '强' },
    ])
    expect(diffSummary(segments)).toEqual({ correct: 1, wrong: 1, missing: 1 })
  })

  it('完全一致时只有一段 correct', () => {
    const segments = diffAnswer('能量守恒', '能量守恒')
    expect(segments).toEqual([{ kind: 'correct', text: '能量守恒' }])
    expect(diffSummary(segments).wrong).toBe(0)
  })

  it('用户漏写时标成 missing（标准里有、用户没有）', () => {
    const segments = diffAnswer('第一定律', '定律')
    expect(segments).toEqual([
      { kind: 'missing', text: '第一' },
      { kind: 'correct', text: '定律' },
    ])
  })

  it('相邻同类片段会合并，避免满屏碎标签', () => {
    const segments = diffAnswer('abcd', 'abXXd')
    expect(segments).toEqual([
      { kind: 'correct', text: 'ab' },
      { kind: 'missing', text: 'c' },
      { kind: 'wrong', text: 'XX' },
      { kind: 'correct', text: 'd' },
    ])
  })

  it('超长输入被截断，不会把页面卡死', () => {
    const long = 'x'.repeat(1000)
    const segments = diffAnswer(long, long)
    expect(segments[0].text.length).toBe(400)
  })
})
