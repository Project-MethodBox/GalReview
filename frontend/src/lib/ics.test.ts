import { describe, expect, it } from 'vitest'
import { buildIcs, buildStudyPlanEvents, escapeIcsText, formatIcsDateTime } from './ics'

describe('学习计划导出：ICS（方案 §11.5）', () => {
  it('生成合法的 VCALENDAR 骨架', () => {
    const ics = buildIcs([{ uid: 'a@1', title: '复习：能量守恒', start: '2026-09-30T08:00:00.000Z' }], '本册计划')
    expect(ics.startsWith('BEGIN:VCALENDAR')).toBe(true)
    expect(ics.endsWith('END:VCALENDAR')).toBe(true)
    expect(ics).toContain('SUMMARY:复习：能量守恒')
    expect(ics).toContain('DTSTART:20260930T080000Z')
    expect(ics).toContain('END:VEVENT')
  })

  it('特殊字符要转义，否则会破坏行结构', () => {
    expect(escapeIcsText('a,b;c\nd')).toBe('a\\,b\\;c\\nd')
  })

  it('时间格式化成 UTC 的 ICS 时间', () => {
    expect(formatIcsDateTime('2026-09-30T08:00:00.000Z')).toBe('20260930T080000Z')
    expect(formatIcsDateTime('不是时间')).toBe('')
  })

  it('没有下次复习时间的知识点不进日历', () => {
    const events = buildStudyPlanEvents([
      { pointId: 'p1', title: '能量守恒', nextReviewAt: '2026-09-30T08:00:00.000Z' },
      { pointId: 'p2', title: '没有安排', nextReviewAt: null },
    ])
    expect(events).toHaveLength(1)
    expect(events[0].title).toBe('复习：能量守恒')
    expect(events[0].start).toBe('2026-09-30T08:00:00.000Z')
  })
})
