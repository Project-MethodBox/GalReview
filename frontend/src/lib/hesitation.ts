/**
 * 作答信号（方案 §11.2，来源 synthesis 的焦虑信号）。
 *
 * 只做一件事：识别「这题可能值得先看讲解再练」。
 * 不做诊断、不扣分、不改掌握度——它只是给用户一条温和的建议。
 */

export interface AnswerSignals {
  /** 本题已用时长（毫秒）。 */
  elapsedMs: number
  /** 改答次数（提交过一次之后再改）。 */
  editCount: number
  /** 用过的提示档数。 */
  hintsUsed: number
  /** 判定「超时」的阈值，默认 120 秒。 */
  timeoutMs?: number
}

export const DEFAULT_TIMEOUT_MS = 120_000

export interface HesitationResult {
  hesitant: boolean
  reasons: string[]
  /** 给用户看的一句话建议。 */
  advice: string | null
}

/** 识别犹豫信号。任一命中即视为「建议先看讲解再练」。 */
export function detectHesitation(signals: AnswerSignals): HesitationResult {
  const reasons: string[] = []
  const timeout = signals.timeoutMs ?? DEFAULT_TIMEOUT_MS
  if (signals.elapsedMs > timeout) reasons.push('作答超时')
  if (signals.editCount >= 2) reasons.push('多次改答')
  if (signals.hintsUsed >= 1) reasons.push('用过提示')
  if (!reasons.length) return { hesitant: false, reasons, advice: null }
  return {
    hesitant: true,
    reasons,
    advice: '建议先看讲解再练：这道题值得回头过一遍资料再继续。',
  }
}
