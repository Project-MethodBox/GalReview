/**
 * 复习日历与预览间隔的纯计算（方案 §7.4 / §6.2）。
 *
 * 抽成独立模块是为了能脱离 React 组件直接单测：
 * 渲染只负责摆放，日期换算与强度分档都在这里。
 */

export const HEATMAP_WEEKS = 26
export const WEEKDAY_LABELS = ['日', '一', '二', '三', '四', '五', '六']

export interface CalendarDayCell {
  key: string
  day: number
  inMonth: boolean
}

export interface HeatmapCell {
  key: string
  count: number
}

/** 本地日期 → YYYY-MM-DD（不使用 toISOString，避免时区偏移把日期挪一天）。 */
export function toDateKey(date: Date): string {
  const year = date.getFullYear()
  const month = String(date.getMonth() + 1).padStart(2, '0')
  const day = String(date.getDate()).padStart(2, '0')
  return year + '-' + month + '-' + day
}

/** 当月格子：前面补上上月尾部，后面补到完整周。 */
export function monthCells(today: Date): CalendarDayCell[] {
  const first = new Date(today.getFullYear(), today.getMonth(), 1)
  const offset = first.getDay()
  const cells: CalendarDayCell[] = []
  for (let index = 0; index < offset; index += 1) {
    const date = new Date(first)
    date.setDate(first.getDate() - (offset - index))
    cells.push({ key: toDateKey(date), day: date.getDate(), inMonth: false })
  }
  const lastDay = new Date(today.getFullYear(), today.getMonth() + 1, 0).getDate()
  for (let day = 1; day <= lastDay; day += 1) {
    const date = new Date(today.getFullYear(), today.getMonth(), day)
    cells.push({ key: toDateKey(date), day, inMonth: true })
  }
  while (cells.length % 7 !== 0) {
    const last = cells[cells.length - 1]
    const date = new Date(last.key + 'T00:00:00')
    date.setDate(date.getDate() + 1)
    cells.push({ key: toDateKey(date), day: date.getDate(), inMonth: false })
  }
  return cells
}

/** 近 26 周热力格：从最近一个周日往前推 26 周。 */
export function heatmapCells(today: Date, counts: Map<string, number>): HeatmapCell[] {
  const start = new Date(today)
  start.setDate(start.getDate() - (HEATMAP_WEEKS * 7 - 1))
  start.setDate(start.getDate() - start.getDay())
  const cells: HeatmapCell[] = []
  for (let index = 0; index < HEATMAP_WEEKS * 7; index += 1) {
    const date = new Date(start)
    date.setDate(start.getDate() + index)
    const key = toDateKey(date)
    cells.push({ key, count: counts.get(key) ?? 0 })
  }
  return cells
}

/** 热力强度：0 表示没有作答；其余按当日次数相对最大值折算。 */
export function heatOpacity(count: number, maxCount: number): number | undefined {
  if (count <= 0) return undefined
  const ceiling = Math.max(1, maxCount)
  return 0.35 + 0.65 * (count / ceiling)
}

/** 间隔展示：小于 1 天按小时/分钟显示，其余按天显示。 */
export function formatInterval(days: number): string {
  if (!Number.isFinite(days)) return '—'
  if (days < 1 / 24) return Math.max(1, Math.round(days * 24 * 60)) + ' 分钟'
  if (days < 1) return Math.round(days * 24) + ' 小时'
  return Math.round(days) + ' 天'
}
