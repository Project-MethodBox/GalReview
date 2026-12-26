import { describe, expect, it } from 'vitest'
import { HINT_LEVELS, describeHintUsage, hintLadderState, isHintExhausted, nextHintLevel } from './hintLadder'

describe('提示阶梯（方案 §11.1）', () => {
  it('四档顺序固定：方向 → 关键词 → 最小例子 → 完整答案', () => {
    expect(HINT_LEVELS).toEqual(['DIRECTION', 'KEYWORD', 'EXAMPLE', 'ANSWER'])
  })

  it('每次只往上走一档', () => {
    expect(nextHintLevel([])).toBe('DIRECTION')
    expect(nextHintLevel(['DIRECTION'])).toBe('KEYWORD')
    expect(nextHintLevel(['DIRECTION', 'KEYWORD'])).toBe('EXAMPLE')
    expect(nextHintLevel(['DIRECTION', 'KEYWORD', 'EXAMPLE'])).toBe('ANSWER')
    expect(nextHintLevel(['DIRECTION', 'KEYWORD', 'EXAMPLE', 'ANSWER'])).toBeNull()
  })

  it('「给个方向就行」= 不再请求下一档，阶梯就停在方向', () => {
    const state = hintLadderState(['DIRECTION'])
    expect(state.current).toBe('DIRECTION')
    expect(state.usedCount).toBe(1)
    expect(state.canAdvance).toBe(true)
    expect(describeHintUsage(['DIRECTION'])).toBe('已使用提示：方向')
  })

  it('后端说用尽时不再提供下一档', () => {
    const state = hintLadderState(['DIRECTION'], true)
    expect(state.next).toBeNull()
    expect(state.canAdvance).toBe(false)
    expect(state.exhausted).toBe(true)
  })

  it('拿到完整答案即视为用尽', () => {
    expect(isHintExhausted(['DIRECTION', 'KEYWORD', 'EXAMPLE', 'ANSWER'])).toBe(true)
    expect(isHintExhausted(['DIRECTION'])).toBe(false)
  })
})
