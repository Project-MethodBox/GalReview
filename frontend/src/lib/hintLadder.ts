/**
 * 提示阶梯（方案 §11.1，来源 StudyHarness）。
 *
 * 四档：方向 → 关键词 → 最小例子 → 完整答案。
 * 规则是「能指出漏了哪一步，不能替你说那一步」，所以「给个方向就行」随时可以停：
 * 用户不再往上要提示，前端就停在当前档位，不做任何自动补齐。
 */

export type HintLevel = 'DIRECTION' | 'KEYWORD' | 'EXAMPLE' | 'ANSWER'

export const HINT_LEVELS: HintLevel[] = ['DIRECTION', 'KEYWORD', 'EXAMPLE', 'ANSWER']

export const HINT_LEVEL_LABELS: Record<HintLevel, string> = {
  DIRECTION: '方向',
  KEYWORD: '关键词',
  EXAMPLE: '最小例子',
  ANSWER: '完整答案',
}

/**
 * 下一档要请求的提示；已经到顶返回 null（不再有更多提示）。
 * 「给个方向就行」= 用户不再调用这个函数，阶梯就停在当前档。
 */
export function nextHintLevel(used: HintLevel[]): HintLevel | null {
  const usedSet = new Set(used)
  return HINT_LEVELS.find((level) => !usedSet.has(level)) ?? null
}

/** 提示是否已经用尽（拿到「完整答案」这一档）。 */
export function isHintExhausted(used: HintLevel[]): boolean {
  return used.includes('ANSWER')
}

/** 已使用档位的可读描述，用于在答题卡上展示「提示用到第几档」。 */
export function describeHintUsage(used: HintLevel[]): string {
  if (!used.length) return '还没有使用提示'
  return '已使用提示：' + used.map((level) => HINT_LEVEL_LABELS[level]).join(' → ')
}

/**
 * 阶梯状态：当前档位、能否继续往上要、是否已用尽。
 * exhausted 是后端给的信号（提示内容可能已被后端提前用完）。
 */
export function hintLadderState(used: HintLevel[], exhausted = false): {
  current: HintLevel | null
  next: HintLevel | null
  canAdvance: boolean
  exhausted: boolean
  usedCount: number
} {
  const next = exhausted ? null : nextHintLevel(used)
  return {
    current: used.length ? used[used.length - 1] : null,
    next,
    canAdvance: Boolean(next),
    exhausted: exhausted || isHintExhausted(used),
    usedCount: used.length,
  }
}
