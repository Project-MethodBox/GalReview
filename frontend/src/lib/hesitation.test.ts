import { describe, expect, it } from 'vitest'
import { detectHesitation } from './hesitation'

describe('作答信号（方案 §11.2）', () => {
  it('一切正常时不提建议', () => {
    const result = detectHesitation({ elapsedMs: 5_000, editCount: 0, hintsUsed: 0 })
    expect(result.hesitant).toBe(false)
    expect(result.advice).toBeNull()
  })

  it('超时会被识别', () => {
    const result = detectHesitation({ elapsedMs: 200_000, editCount: 0, hintsUsed: 0 })
    expect(result.hesitant).toBe(true)
    expect(result.reasons).toContain('作答超时')
  })

  it('多次改答会被识别', () => {
    const result = detectHesitation({ elapsedMs: 1_000, editCount: 2, hintsUsed: 0 })
    expect(result.reasons).toContain('多次改答')
  })

  it('用过提示会被识别', () => {
    const result = detectHesitation({ elapsedMs: 1_000, editCount: 0, hintsUsed: 1 })
    expect(result.hesitant).toBe(true)
    expect(result.reasons).toEqual(['用过提示'])
    expect(result.advice).toContain('建议先看讲解再练')
  })

  it('多个信号会一起列出', () => {
    const result = detectHesitation({ elapsedMs: 200_000, editCount: 3, hintsUsed: 2 })
    expect(result.reasons).toHaveLength(3)
  })
})
