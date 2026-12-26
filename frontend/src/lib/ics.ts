/**
 * 学习计划导出：ICS 日历（方案 §11.5）。
 *
 * 后端导出接口未就绪时，前端自己生成纯文本 VCALENDAR 并在浏览器里下载，
 * 保证「导出日历」这件事今天就能用；PDF 仍走后端接口。
 */

export interface IcsEventInput {
  uid: string
  title: string
  /** ISO 8601 开始时间。 */
  start: string
  durationMinutes?: number
  description?: string
}

export const DEFAULT_EVENT_MINUTES = 30

/** ICS 文本里的特殊字符需要转义，否则换行会破坏行结构。 */
export function escapeIcsText(value: string): string {
  return value
    .replace(/\\/g, '\\\\')
    .replace(/;/g, '\\;')
    .replace(/,/g, '\\,')
    .replace(/\r?\n/g, '\\n')
}

/** ISO 时间 → ICS UTC 时间（YYYYMMDDTHHMMSSZ）。 */
export function formatIcsDateTime(iso: string): string {
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) return ''
  const pad = (value: number) => String(value).padStart(2, '0')
  return date.getUTCFullYear()
    + pad(date.getUTCMonth() + 1)
    + pad(date.getUTCDate())
    + 'T'
    + pad(date.getUTCHours())
    + pad(date.getUTCMinutes())
    + pad(date.getUTCSeconds())
    + 'Z'
}

/** 生成完整 VCALENDAR 文本。 */
export function buildIcs(events: IcsEventInput[], calendarName: string): string {
  const lines: string[] = [
    'BEGIN:VCALENDAR',
    'VERSION:2.0',
    'PRODID:-//GalReview//Study Plan//zh-CN',
    'CALSCALE:GREGORIAN',
    'METHOD:PUBLISH',
    'X-WR-CALNAME:' + escapeIcsText(calendarName),
  ]
  for (const event of events) {
    const start = formatIcsDateTime(event.start)
    if (!start) continue
    const startMs = new Date(event.start).getTime()
    const end = new Date(startMs + (event.durationMinutes ?? DEFAULT_EVENT_MINUTES) * 60_000)
    lines.push('BEGIN:VEVENT')
    lines.push('UID:' + escapeIcsText(event.uid))
    lines.push('DTSTAMP:' + formatIcsDateTime(new Date().toISOString()))
    lines.push('DTSTART:' + start)
    lines.push('DTEND:' + formatIcsDateTime(end.toISOString()))
    lines.push('SUMMARY:' + escapeIcsText(event.title))
    if (event.description) lines.push('DESCRIPTION:' + escapeIcsText(event.description))
    lines.push('END:VEVENT')
  }
  lines.push('END:VCALENDAR')
  return lines.join('\r\n')
}

/** 计划事件：把知识点与它下一次复习时间配成一条日历事件。 */
export interface StudyPlanPoint {
  pointId: string
  title: string
  nextReviewAt: string | null
  summary?: string
}

export function buildStudyPlanEvents(points: StudyPlanPoint[]): IcsEventInput[] {
  return points
    .filter((point) => Boolean(point.nextReviewAt))
    .map((point) => ({
      uid: point.pointId + '@' + String(new Date(point.nextReviewAt as string).getTime()),
      title: '复习：' + point.title,
      start: point.nextReviewAt as string,
      durationMinutes: DEFAULT_EVENT_MINUTES,
      description: point.summary,
    }))
}
