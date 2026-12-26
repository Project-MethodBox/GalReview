/**
 * 挖空题渲染的纯计算（方案 §7.1）。
 *
 * 语法只有一种：{{c1::答案}}。多写几种语法会让「哪一段是空」变得有歧义，
 * 解析失败时整题都会显示不出来，所以这里只认这一种，其余按普通文本处理。
 */

export interface ClozeSegment {
  kind: 'text' | 'blank'
  text: string
  /** 空的序号（1 起），文本段没有。 */
  index?: number
  /** 挖空里的原文（渲染下划线时用来量宽度，答后显示原句）。 */
  answer?: string
}

export interface ClozePrompt {
  segments: ClozeSegment[]
  /** 挖空个数；0 表示题面没有写挖空语法，界面退回「整题一个输入框」。 */
  blankCount: number
  /** 按出现顺序的挖空答案。 */
  answers: string[]
}

const CLOZE_PATTERN = /\{\{c(\d+)::([\s\S]*?)\}\}/g

/** 解析题面里的挖空语法；未识别的花括号按普通文本原样保留。 */
export function parseCloze(prompt: string): ClozePrompt {
  const segments: ClozeSegment[] = []
  const answers: string[] = []
  let cursor = 0
  let blankCount = 0
  CLOZE_PATTERN.lastIndex = 0
  let match = CLOZE_PATTERN.exec(prompt)
  while (match) {
    if (match.index > cursor) {
      segments.push({ kind: 'text', text: prompt.slice(cursor, match.index) })
    }
    blankCount += 1
    answers.push(match[2])
    segments.push({ kind: 'blank', text: '', index: blankCount, answer: match[2] })
    cursor = match.index + match[0].length
    match = CLOZE_PATTERN.exec(prompt)
  }
  if (cursor < prompt.length) segments.push({ kind: 'text', text: prompt.slice(cursor) })
  return { segments, blankCount, answers }
}

/** 挖空下划线的占位宽度：用原答案的字符数，答前就能保持版面稳定。 */
export function blankPlaceholder(answer: string | undefined): string {
  const width = Math.max(2, Math.min(24, (answer || '').length || 4))
  return '＿'.repeat(width)
}

/**
 * 答完后把原文句子还原出来（把用户填的内容换回原句）。
 * 只用于展示，不参与判分。
 */
export function restoreClozeText(prompt: string, replacements: Record<number, string>): string {
  CLOZE_PATTERN.lastIndex = 0
  return prompt.replace(CLOZE_PATTERN, (_whole, index: string, answer: string) => {
    const slot = Number(index)
    const typed = replacements[slot]
    return typed && typed.trim() ? typed.trim() : answer
  })
}
