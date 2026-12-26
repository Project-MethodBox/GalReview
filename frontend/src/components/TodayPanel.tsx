import { useEffect, useState } from 'react'
import { api } from '../lib/api'
import type { DailyTask, StreakState } from '../types/api'

interface TodayPanelProps {
  /** 有研习册时传入，可显示该册的每日任务。 */
  studyProjectId?: string
}

/**
 * 首页「今日」一行（方案 §14 / §8.2）。
 * 显示到期、预算、连续天数、冻结余量与三条每日任务；连续天数只作记录，不与分数挂钩。
 */
export default function TodayPanel({ studyProjectId }: TodayPanelProps) {
  const [streak, setStreak] = useState<StreakState | null>(null)
  const [tasks, setTasks] = useState<DailyTask[]>([])
  const [message, setMessage] = useState('')

  useEffect(() => {
    let active = true
    void api.getStreaks()
      .then((value) => {
        if (!active) return
        setStreak(value)
        setTasks(value.dailyTasks ?? [])
      })
      .catch((reason: unknown) => {
        if (active) setMessage(reason instanceof Error ? reason.message : '今日进度读取失败。')
      })
    return () => { active = false }
  }, [])

  useEffect(() => {
    if (!studyProjectId) return
    let active = true
    void api.getDailyTasks(studyProjectId)
      .then((value) => { if (active) setTasks(value.tasks ?? []) })
      .catch(() => { /* 任务读取失败不阻塞今日面板 */ })
    return () => { active = false }
  }, [studyProjectId])

  return (
    <section className="workspace-card today-panel" data-testid="today-panel" aria-label="今日复习">
      <header className="today-panel__header">
        <span className="section-label">今日</span>
        {streak ? <strong data-testid="streak-days">连续 {streak.currentDays} 天</strong> : null}
      </header>
      <div className="today-panel__stats">
        <span>最长连续 <strong>{streak?.longestDays ?? 0}</strong> 天</span>
        <span>冻结券 <strong data-testid="freeze-remaining">{streak?.freezeAvailable ? '可用' : '暂无'}</strong></span>
        <span>时区 <strong>{streak?.timezone ?? 'UTC'}</strong></span>
      </div>
      <ul className="today-panel__tasks">
        {tasks.length === 0 ? <li className="today-panel__empty">建立研习册后，这里会显示三条每日任务。</li> : null}
        {tasks.map((task) => (
          <li key={task.id} data-testid={'daily-task-' + task.id} className={task.done ? 'is-done' : undefined}>
            <span aria-hidden="true">{task.done ? '☑' : '☐'}</span>
            <span>{task.title}</span>
            {task.target ? <small>目标 {task.target}</small> : null}
          </li>
        ))}
      </ul>
      {message ? <p className="status-line" role="status">{message}</p> : null}
    </section>
  )
}
