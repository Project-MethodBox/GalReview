import { useEffect, useState } from 'react'
import { api } from '../lib/api'
import { remainingCount, roundProgress } from '../lib/wrongQuestionRound'
import type { WrongQuestionRound } from '../types/api'

interface WrongQuestionRoundPanelProps {
  projectId: string
}

/**
 * 错题轮（方案 §7.6「两对即出」）。
 *
 * 展示当前错题轮的剩余数量与每题连对次数；开始/继续一轮走后端接口。
 * 后端未就绪时只显示一句说明，不阻断页面其它部分。
 */
export default function WrongQuestionRoundPanel({ projectId }: WrongQuestionRoundPanelProps) {
  const [round, setRound] = useState<WrongQuestionRound | null>(null)
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let active = true
    void api.getWrongQuestionRound(projectId)
      .then((value) => { if (active) setRound(value) })
      .catch((reason: unknown) => {
        if (active) setMessage(reason instanceof Error ? reason.message : '错题轮暂时不可用。')
      })
    return () => { active = false }
  }, [projectId])

  async function start() {
    setBusy(true)
    setMessage('')
    try {
      const next = await api.startWrongQuestionRound(projectId)
      setRound(next)
      setMessage(next.roundId ? '错题轮已就绪，做完一题记一次连对。' : '暂时没有需要重做的错题。')
    } catch (reason) {
      setMessage(reason instanceof Error ? reason.message : '错题轮暂时不可用。')
    } finally {
      setBusy(false)
    }
  }

  const items = round?.items ?? []
  const remaining = round ? remainingCount(items) : 0

  return (
    <section className="workspace-card wrong-round" data-testid="wrong-round-panel">
      <header><span className="section-label">错题轮</span><h3>做错两次就不再出</h3>
        <p>每轮最多 {round?.limit ?? 20} 题；同一题连续答对两次即出轮，答错重新计。错题轮只是额外练习，不改掌握度。</p>
      </header>
      <div className="wrong-round__stats">
        <span>剩余 <strong data-testid="wrong-round-remaining">{remaining}</strong> 题</span>
        <span>进度 <strong data-testid="wrong-round-progress">{roundProgress(items)}%</strong></span>
        <span>轮次 <strong data-testid="wrong-round-id">{round?.roundId || '未开始'}</strong></span>
      </div>
      <ul className="wrong-round__items">
        {items.map((item) => (
          <li key={item.questionId} data-testid={'wrong-round-item-' + item.questionId}>
            <span>{item.questionId.slice(0, 8)}</span>
            <span>连对 {item.correctStreak} / 2</span>
          </li>
        ))}
        {items.length === 0 ? <li className="wrong-round__empty">这一轮还没有题目。</li> : null}
      </ul>
      <button className="button button--primary" type="button" disabled={busy} data-testid="wrong-round-start" onClick={() => void start()}>
        {busy ? '正在准备…' : round?.roundId ? '继续这一轮' : '开始一轮'}
      </button>
      {message ? <p className="status-line" role="status" data-testid="wrong-round-message">{message}</p> : null}
    </section>
  )
}
