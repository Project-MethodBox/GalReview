/**
 * 错题轮（方案 §7.6「两对即出」）。
 *
 * 每轮最多 20 题；同一题连续答对两次才出轮，答错把计数清零。
 * 这是「额外练习」，不改掌握度、不改复习时间，所以前端只算轮内计数。
 */

export const WRONG_ROUND_LIMIT = 20
/** 连续答对几次即出轮。 */
export const WRONG_ROUND_TARGET_STREAK = 2

export interface WrongRoundItemState {
  questionId: string
  correctStreak: number
}

/** 记录一次作答后的轮内状态：答对 +1（到 2 即出轮），答错清零。 */
export function applyRoundAnswer(
  items: WrongRoundItemState[],
  questionId: string,
  correct: boolean,
): WrongRoundItemState[] {
  return items.map((item) => {
    if (item.questionId !== questionId) return item
    return { questionId: item.questionId, correctStreak: correct ? item.correctStreak + 1 : 0 }
  })
}

/** 还没出轮的题目数量。 */
export function remainingCount(items: WrongRoundItemState[]): number {
  return items.filter((item) => item.correctStreak < WRONG_ROUND_TARGET_STREAK).length
}

/** 轮是否结束：所有题都连对两次，或一轮里已经没有待做题目。 */
export function isRoundFinished(items: WrongRoundItemState[]): boolean {
  if (!items.length) return true
  return remainingCount(items) === 0
}

/** 下一题：优先挑连对次数少的（最需要练的先练）。 */
export function nextRoundItem(items: WrongRoundItemState[]): WrongRoundItemState | undefined {
  return items
    .filter((item) => item.correctStreak < WRONG_ROUND_TARGET_STREAK)
    .sort((a, b) => a.correctStreak - b.correctStreak)[0]
}

/** 轮内进度百分比（用于进度条）。 */
export function roundProgress(items: WrongRoundItemState[]): number {
  if (!items.length) return 0
  const done = items.filter((item) => item.correctStreak >= WRONG_ROUND_TARGET_STREAK).length
  return Math.round((done / items.length) * 100)
}
