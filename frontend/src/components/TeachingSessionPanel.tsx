import { useState } from 'react'
import { api } from '../lib/api'
import type { TeachingSession } from '../types/api'

interface TeachingSessionPanelProps {
  projectId: string
  knowledgePointId: string | null
}

/** 六拍的固定顺序（方案 §11.3）：先修检查 → 定义 → 直观解释 → 例子 → 常见误解 → 自测。 */
const beatOrder = ['先修检查', '定义', '直观解释', '例子', '常见误解', '自测']

/**
 * 讲一讲（六拍）（方案 §11.3）。
 *
 * 「练三题」把讲解落成 3 道题进待复核；后端草稿接口未就绪时明确提示「暂不可用」，
 * 不静默失败——用户需要知道自己的点击有没有生效。
 */
export default function TeachingSessionPanel({ projectId, knowledgePointId }: TeachingSessionPanelProps) {
  const [session, setSession] = useState<TeachingSession | null>(null)
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const [drillBusy, setDrillBusy] = useState(false)

  async function start() {
    setBusy(true)
    setMessage('')
    try {
      setSession(await api.createTeachingSession(projectId, { knowledgePointId: knowledgePointId ?? undefined }))
      setMessage('讲解已生成，按六拍读一遍。')
    } catch (reason) {
      setMessage(reason instanceof Error ? reason.message : '讲解暂时不可用，请稍后再试。')
    } finally {
      setBusy(false)
    }
  }

  async function drill() {
    if (!session) return
    setDrillBusy(true)
    setMessage('')
    try {
      const created = await api.createTeachingQuestions(projectId, session.sessionId)
      setMessage('已落成 ' + created.createdCount + ' 道题，已进待复核。')
    } catch (reason) {
      setMessage('「练三题」暂不可用：' + (reason instanceof Error ? reason.message : '后端草稿接口还没接上。'))
    } finally {
      setDrillBusy(false)
    }
  }

  const beats = session ? [...session.beats].sort((a, b) => {
    const indexA = beatOrder.findIndex((title) => a.title.includes(title))
    const indexB = beatOrder.findIndex((title) => b.title.includes(title))
    return (indexA < 0 ? beatOrder.length : indexA) - (indexB < 0 ? beatOrder.length : indexB)
  }) : []

  return (
    <section className="teaching-session" data-testid="teaching-session">
      <div className="teaching-session__header">
        <span className="section-label">讲一讲</span>
        <h3>先修检查 → 定义 → 直观解释 → 例子 → 常见误解 → 一道自测</h3>
        <button className="button button--quiet" type="button" disabled={busy || !knowledgePointId} data-testid="teaching-start" onClick={() => void start()}>
          {busy ? '正在准备讲解…' : session ? '重新讲一遍' : '讲一讲'}
        </button>
      </div>
      {session ? (
        <>
          <ol className="teaching-session__beats">
            {beats.map((beat) => (
              <li key={beat.id} data-testid={'teaching-beat-' + beat.id}>
                <strong>{beat.title}</strong>
                <p>{beat.body}</p>
              </li>
            ))}
          </ol>
          {session.selfTest ? (
            <div className="teaching-session__selftest" data-testid="teaching-self-test">
              <strong>自测</strong>
              <p>{session.selfTest.prompt}</p>
            </div>
          ) : null}
          <button className="button button--primary" type="button" disabled={drillBusy} data-testid="teaching-drill" onClick={() => void drill()}>
            {drillBusy ? '正在出题…' : '练三题'}
          </button>
        </>
      ) : null}
      {message ? <p className="status-line" role="status" data-testid="teaching-message">{message}</p> : null}
    </section>
  )
}
