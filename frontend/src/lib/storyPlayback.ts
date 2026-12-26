/**
 * 剧情回响的播放状态（方案 §12.1 / §12.2 / §12.3）。
 *
 * 播放位置 = 场景 + 对白序号；已选分支用栈记录。
 * 关键约束：「回到上一句」只回退播放位置，不撤销计分；
 * 「回到上一个选择点」才恢复当时的快照，并把那一题的作答状态重置为未答。
 * 所以「位置」「计分」是两套状态，这里只描述前者与快照，不碰分数。
 */

/** 对话日志最多保留的行数（超过就丢最旧的）。 */
export const DIALOGUE_LOG_LIMIT = 50
/** 存档槽数量。 */
export const SAVE_SLOT_COUNT = 3
/** 打字机默认速度（字符/秒）。 */
export const DEFAULT_CPS = 30
/** 自动播放的默认停顿（毫秒）。 */
export const DEFAULT_AUTO_PAUSE_MS = 800

export interface PlaybackPosition {
  sceneId: string
  dialogueIndex: number
}

/** 某个选择点的状态快照：用于「回到上一个选择点」。 */
export interface PlaybackSnapshot {
  position: PlaybackPosition
  /** 已选分支栈（走到这个选择点时的分支路径）。 */
  branchStack: string[]
  /** 走到这个选择点时已经答过的题目。 */
  answeredQuestionIds: string[]
  visitedSceneIds: string[]
}

export interface DialogueLogEntry {
  id: string
  sceneId: string
  dialogueIndex: number
  speakerId: string
  text: string
  at: string
}

export interface SaveSlot {
  slot: number
  sceneId: string
  sceneTitle: string
  firstLine: string
  savedAt: string
}

/** 追加一条对话日志，只保留最近 50 行。 */
export function appendDialogueLog(log: DialogueLogEntry[], entry: DialogueLogEntry): DialogueLogEntry[] {
  const next = [...log, entry]
  return next.length > DIALOGUE_LOG_LIMIT ? next.slice(next.length - DIALOGUE_LOG_LIMIT) : next
}

/** 压入一个选择点快照（同样只保留最近 50 个，避免长时间游玩撑爆内存）。 */
export function pushSnapshot(snapshots: PlaybackSnapshot[], snapshot: PlaybackSnapshot): PlaybackSnapshot[] {
  const next = [...snapshots, snapshot]
  return next.length > DIALOGUE_LOG_LIMIT ? next.slice(next.length - DIALOGUE_LOG_LIMIT) : next
}

/**
 * 回到上一句：只移动播放位置，不动任何计分状态。
 * 已经是对白第一句时返回 null（没有可退的位置）。
 */
export function rewindLine(position: PlaybackPosition, dialogueCount: number): PlaybackPosition | null {
  if (position.dialogueIndex <= 0) return null
  return { sceneId: position.sceneId, dialogueIndex: Math.max(0, position.dialogueIndex - 1) }
}

/**
 * 回到上一个选择点：返回该快照与「截断后」的快照栈。
 * 恢复快照即恢复当时的分支栈与已答题集合——那一题的作答被重置为未答，
 * 重新作答会被记为额外作答（由后端按 attemptNumber 处理）。
 */
export function rewindToChoicePoint(snapshots: PlaybackSnapshot[]): {
  snapshot: PlaybackSnapshot
  snapshots: PlaybackSnapshot[]
} | null {
  if (!snapshots.length) return null
  const snapshot = snapshots[snapshots.length - 1]
  return { snapshot, snapshots: snapshots.slice(0, snapshots.length - 1) }
}

/**
 * 写入存档槽（覆盖同槽位）。
 * 槽位编号 1..3，与服务端 SaveSlotManager.SlotCount 保持一致，避免两边错位。
 */
export function writeSaveSlot(
  slots: SaveSlot[],
  slot: number,
  payload: { sceneId: string; sceneTitle: string; firstLine: string; savedAt?: string },
): SaveSlot[] {
  const index = Math.max(1, Math.min(SAVE_SLOT_COUNT, Math.round(slot)))
  const entry: SaveSlot = {
    slot: index,
    sceneId: payload.sceneId,
    sceneTitle: payload.sceneTitle,
    firstLine: payload.firstLine,
    savedAt: payload.savedAt ?? new Date().toISOString(),
  }
  const next = slots.filter((item) => item.slot !== index)
  next.push(entry)
  return next.sort((a, b) => a.slot - b.slot)
}

/** 读取存档槽。 */
export function readSaveSlot(slots: SaveSlot[], slot: number): SaveSlot | undefined {
  return slots.find((item) => item.slot === slot)
}

/** 存档槽的展示文案（未存档时给出明确提示）。 */
export function describeSaveSlot(slot: SaveSlot | undefined): string {
  if (!slot) return '空存档位'
  return slot.sceneTitle + ' · ' + (slot.firstLine || '（无对白）')
}

/** 打字机每字的间隔；cps 为 null 表示关掉打字机（立即整句显示）。 */
export function typingDelayMs(cps: number | null): number {
  if (!cps || cps <= 0) return 0
  return Math.max(16, Math.round(1000 / cps))
}

/** 一次心跳后应该显示多少字；关掉打字机时直接显示整句。 */
export function nextTypedLength(textLength: number, typedLength: number, cps: number | null): number {
  if (!cps || cps <= 0) return textLength
  return Math.min(textLength, typedLength + 1)
}

/**
 * 自动播放的节奏：等 TTS 播完（或打字打完，取更长者），再加一段停顿。
 * 语音还没合成时退回纯打字时长，不会卡住剧情。
 */
export function autoAdvanceDelayMs(options: {
  textLength: number
  cps: number | null
  audioDurationMs?: number | null
  pauseMs?: number
}): number {
  const cps = options.cps && options.cps > 0 ? options.cps : DEFAULT_CPS
  const typingMs = (options.textLength / cps) * 1000
  const audioMs = options.audioDurationMs && options.audioDurationMs > 0 ? options.audioDurationMs : 0
  const pause = options.pauseMs ?? DEFAULT_AUTO_PAUSE_MS
  return Math.round(Math.max(typingMs, audioMs) + pause)
}

/** 对白行的唯一标识：跨场景也要能区分。 */
export function lineKey(sceneId: string, dialogueIndex: number): string {
  return sceneId + ':' + String(dialogueIndex)
}

/**
 * 快进：只跳过已读的行，返回下一个「没读过」的行号；没有则返回 null。
 * 未读的内容永远不会被快进跳过（§12.2「跳过未读」默认禁止）。
 */
export function nextUnreadLine(
  readLines: Iterable<string>,
  sceneId: string,
  fromIndex: number,
  dialogueCount: number,
): number | null {
  const read = new Set(readLines)
  for (let index = fromIndex + 1; index < dialogueCount; index += 1) {
    if (!read.has(lineKey(sceneId, index))) return index
  }
  return null
}

/** 是否还有可快进的已读内容。 */
export function canFastForward(readLines: Iterable<string>, sceneId: string, fromIndex: number, dialogueCount: number): boolean {
  return nextUnreadLine(readLines, sceneId, fromIndex, dialogueCount) !== null
}

export type StoryKeyAction =
  | { type: 'advance' }
  | { type: 'choose'; index: number }
  | { type: 'history' }
  | { type: 'menu' }

/**
 * 键盘映射（方案 §12.3）：空格下一句、数字选选项、H 历史、Esc 菜单。
 * 数字超出选项数量时忽略（避免误触）。
 */
export function matchStoryKey(key: string, choiceCount: number): StoryKeyAction | null {
  if (key === ' ' || key === 'Spacebar' || key === 'Enter') return { type: 'advance' }
  if (key === 'Escape') return { type: 'menu' }
  if (key === 'h' || key === 'H') return { type: 'history' }
  if (/^[1-9]$/.test(key)) {
    const index = Number(key) - 1
    if (index < choiceCount) return { type: 'choose', index }
  }
  return null
}
