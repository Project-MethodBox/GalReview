/**
 * 输入答案的字符级比对（方案 §7.2，来源 recall-deck）。
 *
 * 只做展示：diff 不参与判分，也不再回传后端。前端自己算，
 * 目的是让用户看见「错在哪、缺了哪几个字」，而不是只看到一个分数。
 */

export type DiffSegmentKind = 'correct' | 'wrong' | 'missing'

export interface DiffSegment {
  text: string
  kind: DiffSegmentKind
}

/** 过长的答案不做逐字比对：O(n²) 的 LCS 会卡住页面。 */
export const DIFF_MAX_CHARS = 400

function clip(value: string): string {
  return value.length > DIFF_MAX_CHARS ? value.slice(0, DIFF_MAX_CHARS) : value
}

/**
 * 逐字比对：相同 → correct；标准答案里有、用户没写 → missing；用户多写/写错 → wrong。
 * 用 LCS 保证「对的部分」不会被误判成错。
 */
export function diffAnswer(expected: string, actual: string): DiffSegment[] {
  const left = Array.from(clip(expected))
  const right = Array.from(clip(actual))
  const rows = left.length + 1
  const columns = right.length + 1
  const table: number[][] = Array.from({ length: rows }, () => new Array<number>(columns).fill(0))
  for (let i = left.length - 1; i >= 0; i -= 1) {
    for (let j = right.length - 1; j >= 0; j -= 1) {
      table[i][j] = left[i] === right[j]
        ? table[i + 1][j + 1] + 1
        : Math.max(table[i + 1][j], table[i][j + 1])
    }
  }
  const segments: DiffSegment[] = []
  const push = (kind: DiffSegmentKind, text: string) => {
    const last = segments[segments.length - 1]
    if (last && last.kind === kind) last.text += text
    else segments.push({ kind, text })
  }
  let i = 0
  let j = 0
  while (i < left.length && j < right.length) {
    if (left[i] === right[j]) {
      push('correct', left[i])
      i += 1
      j += 1
    } else if (table[i + 1][j] >= table[i][j + 1]) {
      push('missing', left[i])
      i += 1
    } else {
      push('wrong', right[j])
      j += 1
    }
  }
  while (i < left.length) {
    push('missing', left[i])
    i += 1
  }
  while (j < right.length) {
    push('wrong', right[j])
    j += 1
  }
  return segments
}

/** 各类字符数，用于「对了几个字、错了几个字、缺了几个字」的摘要。 */
export function diffSummary(segments: DiffSegment[]): { correct: number; wrong: number; missing: number } {
  return segments.reduce((acc, segment) => {
    const size = Array.from(segment.text).length
    if (segment.kind === 'correct') acc.correct += size
    else if (segment.kind === 'wrong') acc.wrong += size
    else acc.missing += size
    return acc
  }, { correct: 0, wrong: 0, missing: 0 })
}
