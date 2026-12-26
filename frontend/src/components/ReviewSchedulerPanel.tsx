import { useEffect, useState } from 'react'
import { api } from '../lib/api'
import type { ReviewSchedulerSettings, SchedulerKind } from '../types/api'

interface ReviewSchedulerPanelProps {
  studyProjectId: string
}

/**
 * 册级复习调度设置（方案 §6.1 / §14）。
 *
 * 设置只作用于当前研习册：scheduler 为 sm2 | fsrs，目标保留率 0.8–0.97（默认 0.9），
 * 每日新卡与复习预算。切换调度器不会迁移历史数据；旧卡在首次 FSRS 复习时按迁移口径换算。
 */
export default function ReviewSchedulerPanel({ studyProjectId }: ReviewSchedulerPanelProps) {
  const [settings, setSettings] = useState<ReviewSchedulerSettings | null>(null)
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let active = true
    void api.getReviewScheduler(studyProjectId)
      .then((value) => { if (active) setSettings(value) })
      .catch((reason: unknown) => {
        if (active) setMessage(reason instanceof Error ? reason.message : '调度设置读取失败。')
      })
    return () => { active = false }
  }, [studyProjectId])

  async function save() {
    if (!settings) return
    setBusy(true)
    setMessage('')
    try {
      const saved = await api.updateReviewScheduler(studyProjectId, {
        scheduler: settings.scheduler,
        desiredRetention: settings.desiredRetention,
        dailyNew: settings.dailyNew,
        dailyReview: settings.dailyReview,
      })
      setSettings(saved)
      setMessage('已保存本册的复习调度设置。')
    } catch (reason) {
      setMessage(reason instanceof Error ? reason.message : '保存失败，请稍后重试。')
    } finally {
      setBusy(false)
    }
  }

  if (!settings) {
    return (
      <section className="workspace-card review-scheduler-panel" data-testid="review-scheduler-panel">
        <span className="section-label">复习调度</span>
        <p className="status-line" role="status">{message || '正在读取调度设置…'}</p>
      </section>
    )
  }

  return (
    <section className="workspace-card review-scheduler-panel" data-testid="review-scheduler-panel">
      <span className="section-label">复习调度</span>
      <h3>这一册怎么安排复习</h3>
      <p className="review-scheduler-panel__hint">
        设置只影响本册，不做全局切换。切换到 FSRS 后，旧卡会在第一次复习时按迁移口径换算，不会丢失历史。
      </p>
      <div className="review-scheduler-panel__controls">
        <label>
          <span>调度器</span>
          <select
            value={settings.scheduler}
            data-testid="scheduler-kind"
            onChange={(event) => setSettings({ ...settings, scheduler: event.target.value as SchedulerKind })}
          >
            <option value="sm2">SM-2（稳定基线）</option>
            <option value="fsrs">FSRS（目标保留率）</option>
          </select>
        </label>
        <label>
          <span>目标保留率</span>
          <input
            type="number"
            min={0.8}
            max={0.97}
            step={0.01}
            data-testid="desired-retention"
            value={settings.desiredRetention}
            onChange={(event) => setSettings({ ...settings, desiredRetention: Number(event.target.value) })}
          />
        </label>
        <label>
          <span>每日新知识点</span>
          <input
            type="number"
            min={1}
            max={100}
            data-testid="daily-new"
            value={settings.dailyNew}
            onChange={(event) => setSettings({ ...settings, dailyNew: Number(event.target.value) })}
          />
        </label>
        <label>
          <span>每日复习预算</span>
          <input
            type="number"
            min={1}
            max={200}
            data-testid="daily-review"
            value={settings.dailyReview}
            onChange={(event) => setSettings({ ...settings, dailyReview: Number(event.target.value) })}
          />
        </label>
      </div>
      <div className="review-scheduler-panel__actions">
        <button className="button button--primary" type="button" disabled={busy} onClick={save} data-testid="save-scheduler">
          {busy ? '保存中…' : '保存设置'}
        </button>
        {message ? <p className="status-line" role="status">{message}</p> : null}
      </div>
    </section>
  )
}
