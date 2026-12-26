import { blankPlaceholder, parseCloze, restoreClozeText } from '../lib/cloze'

interface ClozePromptProps {
  prompt: string
  /** 用户填的内容：每个空一行。 */
  value: string
  onChange(value: string): void
  /** 作答后为 true：显示原文句子。 */
  revealed?: boolean
  /** 后端返回的正确答案（没有时用用户填的内容回填）。 */
  correctAnswers?: string[] | null
}

/**
 * 挖空题渲染（方案 §7.1）。
 *
 * 题面里只认 {{cN::答案}} 一种语法；空位渲染成下划线 + 输入框，
 * 作答后把原文句子整句显示出来，让用户对照自己写的和资料里的。
 */
export default function ClozePrompt({ prompt, value, onChange, revealed, correctAnswers }: ClozePromptProps) {
  const parsed = parseCloze(prompt)
  const values = value.split('\n')

  function updateBlank(index: number, next: string) {
    const nextValues = [...values]
    while (nextValues.length < parsed.blankCount) nextValues.push('')
    nextValues[index] = next
    onChange(nextValues.join('\n'))
  }

  if (revealed) {
    const replacements: Record<number, string> = {}
    const source = correctAnswers && correctAnswers.length ? correctAnswers : values
    source.forEach((text, index) => { replacements[index + 1] = text })
    return (
      <div className="cloze-prompt cloze-prompt--revealed" data-testid="cloze-original">
        <p>{restoreClozeText(prompt, replacements)}</p>
        {correctAnswers && correctAnswers.length
          ? <small>这是资料里的原句。</small>
          : <small>这是你刚刚填回的句子；正确答案由老师判定。</small>}
      </div>
    )
  }

  if (!parsed.blankCount) {
    // 题面没有挖空语法时退回整题一个输入框，不让用户对着空题面发呆。
    return (
      <div className="cloze-prompt" data-testid="cloze-prompt">
        <p>{prompt}</p>
        <input
          className="cloze-prompt__input"
          aria-label="挖空答案"
          data-testid="cloze-input-1"
          value={values[0] ?? ''}
          onChange={(event) => onChange(event.target.value)}
        />
      </div>
    )
  }

  return (
    <div className="cloze-prompt" data-testid="cloze-prompt">
      <p>
        {parsed.segments.map((segment, index) => {
          if (segment.kind === 'text') return <span key={'t' + index}>{segment.text}</span>
          const slot = segment.index ?? index + 1
          return (
            <span className="cloze-prompt__blank" key={'b' + index}>
              <input
                className="cloze-prompt__input"
                aria-label={'第 ' + slot + ' 空'}
                data-testid={'cloze-input-' + slot}
                size={Math.max(2, (segment.answer || '').length)}
                placeholder={blankPlaceholder(segment.answer)}
                value={values[slot - 1] ?? ''}
                onChange={(event) => updateBlank(slot - 1, event.target.value)}
              />
            </span>
          )
        })}
      </p>
    </div>
  )
}
