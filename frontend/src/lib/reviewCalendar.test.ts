import { describe, expect, it } from 'vitest'
import {
  HEATMAP_WEEKS,
  formatInterval,
  heatOpacity,
  heatmapCells,
  monthCells,
  toDateKey,
} from './reviewCalendar'

describe('复习日历纯计算', () => {
  it('toDateKey 用本地日期，不受 UTC 偏移影响', () => {
    expect(toDateKey(new Date(2026, 11, 26, 23, 30))).toBe('2026-12-26')
    expect(toDateKey(new Date(2026, 0, 1, 0, 5))).toBe('2026-01-01')
  })

  it('monthCells 补齐首尾，整月行数是 7 的倍数', () => {
    const cells = monthCells(new Date(2026, 11, 26))
    expect(cells.length % 7).toBe(0)
    expect(cells.filter((cell) => cell.inMonth).length).toBe(31)
    expect(cells[0].key < '2026-12-01').toBe(true)
  })

  it('heatmapCells 恰好覆盖 26 周并从周日开始', () => {
    const counts = new Map([['2026-12-20', 3]])
    const cells = heatmapCells(new Date(2026, 11, 26), counts)
    expect(cells.length).toBe(HEATMAP_WEEKS * 7)
    expect(new Date(cells[0].key + 'T00:00:00').getDay()).toBe(0)
    expect(cells.find((cell) => cell.key === '2026-12-20')?.count).toBe(3)
    expect(cells.find((cell) => cell.key === '2026-12-21')?.count).toBe(0)
  })

  it('heatOpacity 对无作答的日子返回 undefined', () => {
    expect(heatOpacity(0, 10)).toBeUndefined()
    expect(heatOpacity(10, 10)).toBeCloseTo(1, 5)
    expect(heatOpacity(5, 10)).toBeCloseTo(0.675, 5)
  })

  it('formatInterval 按分钟/小时/天分档', () => {
    expect(formatInterval(10 / 1440)).toBe('10 分钟')
    expect(formatInterval(0.5)).toBe('12 小时')
    expect(formatInterval(6)).toBe('6 天')
    expect(formatInterval(Number.NaN)).toBe('—')
  })
})
