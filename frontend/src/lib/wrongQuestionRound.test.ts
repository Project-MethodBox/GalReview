import { describe, expect, it } from 'vitest'
import {
  WRONG_ROUND_LIMIT,
  WRONG_ROUND_TARGET_STREAK,
  applyRoundAnswer,
  isRoundFinished,
  nextRoundItem,
  remainingCount,
  roundProgress,
} from './wrongQuestionRound'

describe('错题轮「两对即出」（方案 §7.6）', () => {
  const base = [
    { questionId: 'q1', correctStreak: 0 },
    { questionId: 'q2', correctStreak: 1 },
  ]

  it('答对一次连对计数加一', () => {
    const items = applyRoundAnswer(base, 'q1', true)
    expect(items[0].correctStreak).toBe(1)
    expect(remainingCount(items)).toBe(2)
  })

  it('连对两次即出轮', () => {
    const items = applyRoundAnswer(applyRoundAnswer(base, 'q1', true), 'q1', true)
    expect(items[0].correctStreak).toBe(WRONG_ROUND_TARGET_STREAK)
    expect(remainingCount(items)).toBe(1)
    expect(roundProgress(items)).toBe(50)
  })

  it('答错把连对计数清零', () => {
    const items = applyRoundAnswer(base, 'q2', false)
    expect(items[1].correctStreak).toBe(0)
    expect(isRoundFinished(items)).toBe(false)
  })

  it('全部出轮后这一轮结束', () => {
    const items = applyRoundAnswer(applyRoundAnswer(base, 'q1', true), 'q1', true)
    const finished = applyRoundAnswer(items, 'q2', true)
    expect(isRoundFinished(finished)).toBe(true)
    expect(nextRoundItem(finished)).toBeUndefined()
  })

  it('下一题优先挑连对次数少的', () => {
    expect(nextRoundItem(base)?.questionId).toBe('q1')
  })

  it('单轮上限 20 题', () => {
    expect(WRONG_ROUND_LIMIT).toBe(20)
  })
})
