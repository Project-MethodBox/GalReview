import { describe, expect, it } from 'vitest'
import {
  DIALOGUE_LOG_LIMIT,
  DEFAULT_CPS,
  SAVE_SLOT_COUNT,
  appendDialogueLog,
  autoAdvanceDelayMs,
  canFastForward,
  describeSaveSlot,
  lineKey,
  matchStoryKey,
  nextTypedLength,
  nextUnreadLine,
  pushSnapshot,
  readSaveSlot,
  rewindLine,
  rewindToChoicePoint,
  typingDelayMs,
  writeSaveSlot,
} from './storyPlayback'

describe('剧情播放状态（方案 §12）', () => {
  it('对话日志只保留最近 50 行', () => {
    let log: ReturnType<typeof appendDialogueLog> = []
    for (let index = 0; index < 60; index += 1) {
      log = appendDialogueLog(log, {
        id: 'e' + String(index), sceneId: 's1', dialogueIndex: index, speakerId: 'n', text: '台词' + index, at: '2026-01-01T00:00:00.000Z',
      })
    }
    expect(log).toHaveLength(DIALOGUE_LOG_LIMIT)
    expect(log[0].text).toBe('台词10')
    expect(log[log.length - 1].text).toBe('台词59')
  })

  it('回到上一句只回退播放位置', () => {
    expect(rewindLine({ sceneId: 's1', dialogueIndex: 3 }, 5)).toEqual({ sceneId: 's1', dialogueIndex: 2 })
    expect(rewindLine({ sceneId: 's1', dialogueIndex: 0 }, 5)).toBeNull()
  })

  it('回到上一个选择点会恢复当时的快照并截断后面的选择点', () => {
    const first = { position: { sceneId: 's1', dialogueIndex: 1 }, branchStack: [], answeredQuestionIds: [], visitedSceneIds: ['s1'] }
    const second = { position: { sceneId: 's2', dialogueIndex: 0 }, branchStack: ['c1'], answeredQuestionIds: ['q1'], visitedSceneIds: ['s1', 's2'] }
    const snapshots = pushSnapshot(pushSnapshot([], first), second)
    const rewound = rewindToChoicePoint(snapshots)
    expect(rewound).not.toBeNull()
    expect(rewound?.snapshot.branchStack).toEqual(['c1'])
    expect(rewound?.snapshots).toHaveLength(1)
    expect(rewound?.snapshot.answeredQuestionIds).toEqual(['q1'])
  })

  it('没有选择点时无法回跳', () => {
    expect(rewindToChoicePoint([])).toBeNull()
  })

  it('存档槽共 3 个，可写可读（槽位编号 1..3，与服务端一致）', () => {
    const slots = writeSaveSlot([], 1, { sceneId: 's1', sceneTitle: '第一幕', firstLine: '准备好了吗？' })
    expect(slots).toHaveLength(1)
    expect(readSaveSlot(slots, 1)?.sceneTitle).toBe('第一幕')
    expect(describeSaveSlot(readSaveSlot(slots, 1))).toBe('第一幕 · 准备好了吗？')
    expect(describeSaveSlot(undefined)).toBe('空存档位')
    const overwritten = writeSaveSlot(slots, 1, { sceneId: 's2', sceneTitle: '第二幕', firstLine: '再来一次' })
    expect(overwritten).toHaveLength(1)
    expect(SAVE_SLOT_COUNT).toBe(3)
  })

  it('存档槽越界会被夹到合法范围', () => {
    const slots = writeSaveSlot([], 9, { sceneId: 's1', sceneTitle: '第一幕', firstLine: 'x' })
    expect(slots[0].slot).toBe(SAVE_SLOT_COUNT)
  })

  it('打字机默认 30 CPS，可关', () => {
    expect(DEFAULT_CPS).toBe(30)
    expect(typingDelayMs(30)).toBe(33)
    expect(typingDelayMs(null)).toBe(0)
    expect(nextTypedLength(10, 3, 30)).toBe(4)
    expect(nextTypedLength(10, 3, null)).toBe(10)
  })

  it('自动播放按 TTS 时长与停顿计算节奏', () => {
    expect(autoAdvanceDelayMs({ textLength: 60, cps: 30, audioDurationMs: null, pauseMs: 0 })).toBe(2000)
    expect(autoAdvanceDelayMs({ textLength: 60, cps: 30, audioDurationMs: 3000, pauseMs: 500 })).toBe(3500)
  })

  it('快进只跳过已读的行', () => {
    const read = [lineKey('s1', 0), lineKey('s1', 1)]
    expect(nextUnreadLine(read, 's1', 0, 4)).toBe(2)
    expect(canFastForward(read, 's1', 0, 4)).toBe(true)
    expect(nextUnreadLine(read, 's1', 2, 2)).toBeNull()
    expect(canFastForward(read, 's1', 2, 2)).toBe(false)
  })

  it('键盘映射：空格下一句、数字选选项、H 历史、Esc 菜单', () => {
    expect(matchStoryKey(' ', 2)).toEqual({ type: 'advance' })
    expect(matchStoryKey('1', 2)).toEqual({ type: 'choose', index: 0 })
    expect(matchStoryKey('2', 2)).toEqual({ type: 'choose', index: 1 })
    expect(matchStoryKey('9', 2)).toBeNull()
    expect(matchStoryKey('h', 0)).toEqual({ type: 'history' })
    expect(matchStoryKey('Escape', 0)).toEqual({ type: 'menu' })
    expect(matchStoryKey('x', 0)).toBeNull()
  })
})
