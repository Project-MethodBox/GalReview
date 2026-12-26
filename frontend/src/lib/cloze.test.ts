import { describe, expect, it } from 'vitest'
import { blankPlaceholder, parseCloze, restoreClozeText } from './cloze'

describe('挖空题解析（方案 §7.1）', () => {
  it('只认 {{cN::答案}} 一种语法，拆成文本段与空段', () => {
    const parsed = parseCloze('热力学第一定律：{{c1::能量}}守恒。')
    expect(parsed.blankCount).toBe(1)
    expect(parsed.answers).toEqual(['能量'])
    expect(parsed.segments[0]).toEqual({ kind: 'text', text: '热力学第一定律：' })
    expect(parsed.segments[1]).toMatchObject({ kind: 'blank', index: 1, answer: '能量' })
    expect(parsed.segments[2]).toEqual({ kind: 'text', text: '守恒。' })
  })

  it('没有挖空语法时退回纯文本，不报错', () => {
    const parsed = parseCloze('这是一道普通题')
    expect(parsed.blankCount).toBe(0)
    expect(parsed.segments).toEqual([{ kind: 'text', text: '这是一道普通题' }])
  })

  it('多个空按出现顺序编号', () => {
    const parsed = parseCloze('{{c1::甲}}与{{c2::乙}}')
    expect(parsed.blankCount).toBe(2)
    expect(parsed.answers).toEqual(['甲', '乙'])
    expect(parsed.segments.filter((segment) => segment.kind === 'blank').map((segment) => segment.index)).toEqual([1, 2])
  })

  it('下划线占位宽度稳定且有上限', () => {
    expect(blankPlaceholder('能量').length).toBe(2)
    expect(blankPlaceholder('很长的一个答案用来撑版面').length).toBe(12)
    expect(blankPlaceholder('一二三四五六七八九十十一十二十三十四十五十六十七十八').length).toBe(24)
    expect(blankPlaceholder(undefined).length).toBe(4)
  })

  it('还原原文句子：填了就用填的，没填就回原文', () => {
    expect(restoreClozeText('{{c1::能量}}守恒', { 1: '能量' })).toBe('能量守恒')
    expect(restoreClozeText('{{c1::能量}}守恒', {})).toBe('能量守恒')
    expect(restoreClozeText('{{c1::能量}}守恒', { 1: '  ' })).toBe('能量守恒')
  })
})
