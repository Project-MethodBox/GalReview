import { useState } from 'react'
import { api } from '../lib/api'
import { HINT_LEVEL_LABELS, describeHintUsage, hintLadderState, nextHintLevel } from '../lib/hintLadder'
import type { HintLevel } from '../types/api'

interface HintLadderPanelProps {
  sessionId: string
  questionId: string
  disabled?: boolean
  /** 提示档数变化时通知外层：提示要写进作答记录，但不扣分。 */
  onHintCountChange?(count: number): void
}

/**
 * 提示阶梯（方案 §11.1）。
 *
 * 四档提示逐级给出；「给个方向就行」随时可停——用户不再点「再给一点」，
 * 阶梯就停在当前档，不会自动把答案塞过来。使用提示不扣分。
 */
export default function HintLadderPanel({ sessionId, questionId, disabled, onHintCountChange }: HintLadderPanelProps) {
  const [used, setUsed] = useState<HintLevel[]>([])
  const [texts, setTexts] = useState<Record<string, string>>({})
  const [exhausted, setExhausted] = useState(false)
  const [stopped, setStopped] = useState(false)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')

  const state = hintLadderState(used, exhausted)
  const next = stopped ? null : state.next

  async function requestHint() {
    const level = nextHintLevel(used)
    if (!level) return
    setBusy(true)
    setMessage('')
    try {
      const hint = await api.requestPracticeHint(sessionId, questionId, level)
      setUsed((current) => (current.includes(hint.level) ? current : [...current, hint.level]))
      setTexts((current) => ({ ...current, [hint.level]: hint.text }))
      setExhausted(hint.exhausted)
      onHintCountChange?.(used.length + 1)
      setMessage('提示已给出，不影响本题得分。')
    } catch (reason) {
      setMessage(reason instanceof Error ? reason.message : '提示暂时拿不到，请稍后再试。')
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="hint-ladder" data-testid="hint-ladder">
      {used.length === 0 ? (
        <button className="button button--quiet" type="button" disabled={disabled || busy} data-testid="hint-stuck" onClick={() => void requestHint()}>
          卡住了
        </button>
      ) : (
        <>
          <div className="hint-ladder__levels" data-testid="hint-levels">
            {used.map((level) => (
              <span key={level} className="hint-ladder__badge" data-testid={'hint-level-' + level}>{HINT_LEVEL_LABELS[level]}</span>
            ))}
          </div>
          <p className="hint-ladder__text" data-testid="hint-text">{texts[state.current ?? 'DIRECTION']}</p>
          <p className="hint-ladder__usage" data-testid="hint-usage">{describeHintUsage(used)}</p>
          <div className="hint-ladder__actions">
            <button className="button button--quiet" type="button" disabled={busy} data-testid="hint-stop" onClick={() => { setStopped(true); setMessage('好，就到这里。') }}>
              给个方向就行
            </button>
            {next ? (
              <button className="button button--quiet" type="button" disabled={busy} data-testid="hint-next" onClick={() => void requestHint()}>
                再给一点（下一档：{HINT_LEVEL_LABELS[next]}）
              </button>
            ) : (
              <span className="hint-ladder__done">提示已经到顶了。</span>
            )}
          </div>
        </>
      )}
      {message ? <p className="status-line" role="status" data-testid="hint-message">{message}</p> : null}
    </div>
  )
}
