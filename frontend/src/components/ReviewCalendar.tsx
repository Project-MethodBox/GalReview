import { useEffect, useMemo, useState } from 'react'
import { api } from '../lib/api'
import {
  HEATMAP_WEEKS,
  WEEKDAY_LABELS,
  heatOpacity,
  heatmapCells,
  monthCells,
  toDateKey,
} from '../lib/reviewCalendar'
import type { ReviewCalendarDay } from '../types/api'

interface ReviewCalendarProps {
  studyProjectId: string
}

/**
 * 复习日历与 26 周热力（方案 §7.4 / §14）。
 * 热力只表示「那天有没有作答」，不表示对错——避免把日历变成成绩榜。
 */
export default function ReviewCalendar({ studyProjectId }: ReviewCalendarProps) {
  const [days, setDays] = useState<ReviewCalendarDay[]>([])
  const [message, setMessage] = useState('')
  const today = useMemo(() => new Date(), [])

  useEffect(() => {
    let active = true
    const end = new Date(today)
    const start = new Date(today)
    start.setDate(start.getDate() - HEATMAP_WEEKS * 7)
    void api.getReviewCalendar(studyProjectId, toDateKey(start), toDateKey(end))
      .then((value) => { if (active) setDays(value ?? []) })
      .catch((reason: unknown) => {
        if (active) setMessage(reason instanceof Error ? reason.message : '复习日历读取失败。')
      })
    return () => { active = false }
  }, [studyProjectId, today])

  const byDate = useMemo(() => new Map(days.map((day) => [day.date, day])), [days])

  const month = useMemo(() => monthCells(today), [today])

  const heat = useMemo(() => {
    const counts = new Map(days.map((day) => [day.date, day.answeredCount]))
    return heatmapCells(today, counts)
  }, [days, today])

  const maxCount = Math.max(1, ...heat.map((cell) => cell.count))

  return (
    <section className="workspace-card review-calendar" data-testid="review-calendar">
      <span className="section-label">复习日历</span>
      <h3>这个月的复习足迹</h3>
      <div className="review-calendar__month" role="grid" aria-label="本月复习日历">
        <div className="review-calendar__weekdays">
          {WEEKDAY_LABELS.map((label) => <span key={label}>{label}</span>)}
        </div>
        <div className="review-calendar__grid">
          {month.map((cell) => {
            const entry = byDate.get(cell.key)
            const count = entry?.answeredCount ?? 0
            const overdue = entry?.overdueCount ?? 0
            return (
              <span
                key={cell.key}
                className={[
                  'review-calendar__day',
                  cell.inMonth ? '' : 'is-outside',
                  count > 0 ? 'is-active' : '',
                ].filter(Boolean).join(' ')}
                data-testid={'calendar-day-' + cell.key}
                title={cell.key + '：作答 ' + count + ' 次' + (overdue ? '，逾期 ' + overdue + ' 个' : '')}
              >
                {cell.day}
              </span>
            )
          })}
        </div>
      </div>
      <div className="review-calendar__heatmap" data-testid="review-heatmap">
        <span className="review-calendar__heatmap-label">近 26 周</span>
        <div className="review-calendar__heatmap-grid">
          {heat.map((cell) => (
            <i
              key={cell.key}
              data-testid={'heatmap-' + cell.key}
              className={cell.count > 0 ? 'is-active' : ''}
              style={cell.count > 0 ? { opacity: heatOpacity(cell.count, maxCount) } : undefined}
              title={cell.key + '：' + cell.count + ' 次作答'}
            />
          ))}
        </div>
      </div>
      {message ? <p className="status-line" role="status">{message}</p> : null}
    </section>
  )
}
