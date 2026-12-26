import { useCallback, useEffect, useRef, useState } from 'react'
import { api } from '../../lib/api'
import {
  DEFAULT_CPS,
  appendDialogueLog,
  nextUnreadLine,
  pushSnapshot,
  readSaveSlot,
  rewindLine,
  rewindToChoicePoint,
  writeSaveSlot,
} from '../../lib/storyPlayback'
import type { DialogueLogEntry, PlaybackSnapshot, SaveSlot } from '../../lib/storyPlayback'
import type { StoryPlaybackSettings, StorySaveSlot } from '../../types/api'
import type { GameScene } from '../../types/api'

const SLOT_KEY = 'galreview.story-slots'

const DEFAULT_SETTINGS: StoryPlaybackSettings = {
  textSpeedCps: DEFAULT_CPS,
  typewriterEnabled: true,
  autoPlayEnabled: false,
  voiceVolume: 1,
  forbidSkippingUnread: true,
  synthesizeNarration: false,
  autoPlayPauseMilliseconds: 1000,
}

function readSlots(): SaveSlot[] {
  try {
    const raw = localStorage.getItem(SLOT_KEY)
    const parsed = raw ? (JSON.parse(raw) as SaveSlot[]) : []
    return Array.isArray(parsed) ? parsed : []
  } catch {
    return []
  }
}

function persistSlots(slots: SaveSlot[]) {
  try {
    localStorage.setItem(SLOT_KEY, JSON.stringify(slots))
  } catch {
    // 本地存储不可用时存档只在服务端留存，不阻断播放。
  }
}

/** 服务端存档槽 → 本地形状。 */
function toLocalSlot(slot: StorySaveSlot): SaveSlot {
  return {
    slot: slot.slot,
    sceneId: slot.sceneId,
    sceneTitle: slot.sceneTitle,
    firstLine: slot.firstDialogueText,
    savedAt: slot.savedAt ?? '',
  }
}

/** 本地存档槽 → 服务端形状。 */
function toServerSlot(slot: SaveSlot): StorySaveSlot {
  return {
    slot: slot.slot,
    sceneId: slot.sceneId,
    sceneTitle: slot.sceneTitle,
    firstDialogueText: slot.firstLine,
  }
}

/**
 * 剧情播放控制（方案 §12.1 / §12.2）。
 *
 * 位置、计分是两套状态：这里只管「播到哪」「读过哪些行」「存了哪些档」，
 * 计分仍然由 ReviewService 记录，回跳不会撤销已经发生的作答。
 *
 * 存档槽与播放设置以服务端为准（GET/PUT /game-packages/{id}/playback），
 * localStorage 只是写穿缓存：服务端不可用时播放不至于开天窗。
 */
export function useStoryPlayback(packageId?: string) {
  const [log, setLog] = useState<DialogueLogEntry[]>([])
  const [snapshots, setSnapshots] = useState<PlaybackSnapshot[]>([])
  const [slots, setSlots] = useState<SaveSlot[]>(readSlots)
  const [branchStack, setBranchStack] = useState<string[]>([])
  const [readLines, setReadLines] = useState<string[]>([])
  const [autoPlay, setAutoPlayState] = useState(false)
  const [cps, setCpsState] = useState<number | null>(DEFAULT_CPS)
  const [settings, setSettings] = useState<StoryPlaybackSettings>(DEFAULT_SETTINGS)
  const [historyOpen, setHistoryOpen] = useState(false)
  const [settingsOpen, setSettingsOpen] = useState(false)
  // 同一句只记录一次：组件重渲染也会再次调用 recordLine。
  const lastRecordedKey = useRef('')

  /** 服务端播放档案：权威的存档槽与设置。 */
  useEffect(() => {
    if (!packageId) return
    let active = true
    void api.getGamePlayback(packageId)
      .then((profile) => {
        if (!active) return
        setSlots(profile.slots.map(toLocalSlot))
        setSettings(profile.settings)
        setCpsState(profile.settings.typewriterEnabled ? profile.settings.textSpeedCps : null)
        setAutoPlayState(profile.settings.autoPlayEnabled)
      })
      .catch(() => {
        // 服务端不可用：继续用本地缓存，不打断播放。
      })
    return () => { active = false }
  }, [packageId])

  /** 记录读到过的对白行：对话日志与「快进只跳过已读」都靠它。 */
  const recordLine = useCallback((scene: GameScene | undefined, dialogueIndex: number) => {
    const line = scene?.dialogue[dialogueIndex]
    if (!scene || !line) return
    const key = scene.sceneId + ':' + String(dialogueIndex)
    if (lastRecordedKey.current === key) return
    lastRecordedKey.current = key
    setReadLines((current) => (current.includes(key) ? current : [...current, key]))
    setLog((current) => appendDialogueLog(current, {
      id: key,
      sceneId: scene.sceneId,
      dialogueIndex,
      speakerId: line.speakerId,
      text: line.text,
      at: new Date().toISOString(),
    }))
  }, [])

  /**
   * 用服务端的「已读行」补齐本地集合（键格式与服务端一致：sceneId:dialogueIndex）。
   * 服务端进度是权威来源：换设备回来时，快进不能跳过上次读过的句子。
   */
  const seedReadLines = useCallback((lines: string[]) => {
    if (!lines.length) return
    setReadLines((current) => {
      const merged = [...current]
      for (const line of lines) if (!merged.includes(line)) merged.push(line)
      return merged
    })
  }, [])

  /** 记录一个选择点：回到它就能恢复当时的分支栈与作答状态。 */
  const markChoicePoint = useCallback((snapshot: PlaybackSnapshot) => {
    setSnapshots((current) => pushSnapshot(current, snapshot))
  }, [])

  const pushBranch = useCallback((choiceId: string) => {
    setBranchStack((current) => [...current, choiceId])
  }, [])

  const restoreBranchStack = useCallback((stack: string[]) => {
    setBranchStack(stack)
  }, [])

  /** 回到上一句：只移动播放位置。 */
  const stepBack = useCallback((position: { sceneId: string; dialogueIndex: number }, dialogueCount: number) => {
    return rewindLine(position, dialogueCount)
  }, [])

  /** 回到上一个选择点：返回要恢复的快照。 */
  const stepBackToChoice = useCallback(() => {
    return rewindToChoicePoint(snapshots)
  }, [snapshots])

  /** 快进：跳到下一个没读过的行；没有未读行时停在最后一行。 */
  const fastForwardTarget = useCallback((scene: GameScene | undefined, dialogueIndex: number) => {
    if (!scene) return null
    const next = nextUnreadLine(readLines, scene.sceneId, dialogueIndex, scene.dialogue.length)
    if (next !== null) return next
    return Math.max(dialogueIndex, scene.dialogue.length - 1)
  }, [readLines])

  const saveSlot = useCallback((slot: number, scene: GameScene | undefined) => {
    if (!scene) return
    setSlots((current) => {
      const next = writeSaveSlot(current, slot, {
        sceneId: scene.sceneId,
        sceneTitle: scene.title || scene.sceneId,
        firstLine: scene.dialogue[0]?.text || '',
      })
      persistSlots(next)
      if (packageId) void api.updateGamePlayback(packageId, { slots: next.map(toServerSlot) }).catch(() => undefined)
      return next
    })
  }, [packageId])

  const loadSlot = useCallback((slot: number): SaveSlot | undefined => {
    return readSaveSlot(slots, slot)
  }, [slots])

  /** 打字机速度：写穿到服务端设置里。 */
  const setCps = useCallback((value: number | null) => {
    setCpsState(value)
    setSettings((current) => {
      const next: StoryPlaybackSettings = {
        ...current,
        textSpeedCps: value ?? current.textSpeedCps,
        typewriterEnabled: value !== null,
      }
      if (packageId) void api.updateGamePlayback(packageId, { settings: next }).catch(() => undefined)
      return next
    })
  }, [packageId])

  /** 自动播放开关：同样写穿到服务端设置里。 */
  const setAutoPlay = useCallback((value: boolean | ((current: boolean) => boolean)) => {
    setAutoPlayState((current) => {
      const next = typeof value === 'function' ? value(current) : value
      setSettings((currentSettings) => {
        const nextSettings = { ...currentSettings, autoPlayEnabled: next }
        if (packageId) void api.updateGamePlayback(packageId, { settings: nextSettings }).catch(() => undefined)
        return nextSettings
      })
      return next
    })
  }, [packageId])

  // 存档槽写进本地存储后，其它标签页也能读到同一份缓存。
  useEffect(() => { persistSlots(slots) }, [slots])

  return {
    log, snapshots, slots, branchStack, readLines,
    autoPlay, setAutoPlay,
    cps, setCps,
    settings,
    historyOpen, setHistoryOpen,
    settingsOpen, setSettingsOpen,
    recordLine, seedReadLines, markChoicePoint, pushBranch, restoreBranchStack,
    stepBack, stepBackToChoice, fastForwardTarget, saveSlot, loadSlot,
  }
}
