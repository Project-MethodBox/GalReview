import { useEffect, useState } from 'react'
import { api } from '../../lib/api'
import { readSaveSlot, describeSaveSlot, SAVE_SLOT_COUNT } from '../../lib/storyPlayback'
import type { DialogueLogEntry, SaveSlot } from '../../lib/storyPlayback'
import type { StoryChapter, StoryLocaleCoverage } from '../../types/api'

interface StoryControlsProps {
  packageId?: string
  log: DialogueLogEntry[]
  slots: SaveSlot[]
  autoPlay: boolean
  cps: number | null
  historyOpen: boolean
  settingsOpen: boolean
  sceneTitle: string
  /** 当前对白位置：重试合成这一句语音时要用。 */
  currentSceneId: string
  currentDialogueIndex: number
  onToggleHistory(): void
  onToggleAuto(): void
  onFastForward(): void
  onSave(slot: number): void
  onLoad(slot: number): void
  onCpsChange(cps: number | null): void
  onToggleSettings(): void
  onOpenGallery(): void
  onOpenChapter(sceneId: string): void
}

/**
 * 剧情播放器的底部控制条（方案 §12.2 / §12.5 / §12.8 / §12.9 / §12.10 / §14）。
 *
 * 历史（最近 50 行）、自动播放、快进（只跳过已读）、3 个存档槽与设置（打字机 CPS）；
 * 设置里还放章节回看（§12.5）、多语言完成度（§12.9）、钩子开关（§12.8）与
 * 「重试合成此句」（§12.10）。Esc 打开设置菜单，H 打开历史。
 */
export default function StoryControls({
  packageId, log, slots, autoPlay, cps, historyOpen, settingsOpen, sceneTitle,
  currentSceneId, currentDialogueIndex,
  onToggleHistory, onToggleAuto, onFastForward, onSave, onLoad, onCpsChange, onToggleSettings, onOpenGallery, onOpenChapter,
}: StoryControlsProps) {
  const [chapters, setChapters] = useState<StoryChapter[]>([])
  const [locales, setLocales] = useState<StoryLocaleCoverage[]>([])
  const [hooksEnabled, setHooksEnabled] = useState(false)
  const [declaredHooks, setDeclaredHooks] = useState<string[]>([])
  const [message, setMessage] = useState('')

  // 章节（§12.5）与多语言完成度（§12.9）：只在打开设置时读取。
  useEffect(() => {
    if (!packageId || !settingsOpen) return
    let active = true
    void api.getGameChapters(packageId)
      .then((value) => { if (active) setChapters(value.chapters ?? []) })
      .catch(() => { if (active) setChapters([]) })
    void api.getGameI18n(packageId)
      .then((value) => { if (active) setLocales(value.locales ?? []) })
      .catch(() => { if (active) setLocales([]) })
    return () => { active = false }
  }, [packageId, settingsOpen])

  async function toggleHooks(enabled: boolean) {
    if (!packageId) return
    setMessage('')
    try {
      const result = await api.setGameHooks(packageId, enabled)
      setHooksEnabled(result.hooksEnabled)
      setDeclaredHooks(result.declaredHooks ?? [])
      setMessage(result.hooksEnabled ? '钩子已启用。' : '钩子已关闭。')
    } catch (reason) {
      setMessage(reason instanceof Error ? reason.message : '钩子开关暂不可用。')
    }
  }

  async function retryVoice() {
    if (!packageId) return
    setMessage('')
    try {
      const result = await api.retryGameVoice(packageId, { sceneId: currentSceneId, dialogueIndex: currentDialogueIndex })
      setMessage('这一句语音已重新合成（' + result.assetId + '）。')
    } catch (reason) {
      setMessage(reason instanceof Error ? reason.message : '这句语音暂时合成不了。')
    }
  }

  return (
    <section className="story-controls" data-testid="story-controls" aria-label="播放控制">
      <div className="story-controls__bar">
        <button type="button" className="story-controls__button" data-testid="story-history" aria-pressed={historyOpen} onClick={onToggleHistory}>历史</button>
        <button type="button" className={'story-controls__button' + (autoPlay ? ' is-active' : '')} data-testid="story-auto" aria-pressed={autoPlay} onClick={onToggleAuto}>{autoPlay ? '自动播放中' : '自动播放'}</button>
        <button type="button" className="story-controls__button" data-testid="story-fast-forward" onClick={onFastForward}>快进</button>
        <button type="button" className="story-controls__button" data-testid="story-settings" aria-pressed={settingsOpen} onClick={onToggleSettings}>设置</button>
        <button type="button" className="story-controls__button" data-testid="story-gallery" onClick={onOpenGallery}>画廊</button>
      </div>

      {historyOpen ? (
        <div className="story-controls__panel story-controls__history" data-testid="story-history-panel">
          <header><strong>对话日志</strong><small>最近 {log.length} 行</small></header>
          <ol>
            {log.slice().reverse().map((entry) => (
              <li key={entry.id} data-testid={'story-log-' + entry.id}>
                <span>{entry.speakerId}</span>
                <p>{entry.text}</p>
              </li>
            ))}
            {log.length === 0 ? <li className="story-controls__empty">还没有可回看的对白。</li> : null}
          </ol>
        </div>
      ) : null}

      {settingsOpen ? (
        <div className="story-controls__panel story-controls__settings" data-testid="story-settings-panel">
          <header><strong>播放设置</strong><small>当前场景：{sceneTitle || '未命名'}</small></header>
          <label>
            <span>打字机速度（字/秒）</span>
            <input
              type="number"
              min={5}
              max={120}
              step={5}
              data-testid="story-cps"
              value={cps ?? 0}
              onChange={(event) => {
                const next = Number(event.target.value)
                onCpsChange(next > 0 ? next : null)
              }}
            />
          </label>
          <button type="button" className="button button--quiet" data-testid="story-cps-off" onClick={() => onCpsChange(null)}>
            关闭打字机
          </button>

          <div className="story-controls__slots">
            <strong>存档槽</strong>
            <ul>
              {Array.from({ length: SAVE_SLOT_COUNT }, (_unused, index) => {
                const slotNumber = index + 1
                const slot = readSaveSlot(slots, slotNumber)
                return (
                  <li key={slotNumber} data-testid={'story-slot-' + slotNumber}>
                    <span>{describeSaveSlot(slot)}</span>
                    <button type="button" className="button button--quiet" data-testid={'story-save-' + slotNumber} onClick={() => onSave(slotNumber)}>存档</button>
                    <button type="button" className="button button--quiet" disabled={!slot} data-testid={'story-load-' + slotNumber} onClick={() => onLoad(slotNumber)}>读取</button>
                  </li>
                )
              })}
            </ul>
          </div>

          {chapters.length ? (
            <div className="story-controls__chapters" data-testid="story-chapters">
              <strong>章节（已读可回看）</strong>
              <ul>
                {chapters.map((chapter) => (
                  <li key={chapter.sceneId} data-testid={'story-chapter-' + chapter.sceneId}>
                    <span>{chapter.title || chapter.sceneId} · {chapter.dialogueCount} 句</span>
                    <button
                      type="button"
                      className="button button--quiet"
                      disabled={!chapter.replayable}
                      data-testid={'story-chapter-open-' + chapter.sceneId}
                      onClick={() => onOpenChapter(chapter.sceneId)}
                    >
                      {chapter.read ? '回看' : '未读'}
                    </button>
                  </li>
                ))}
              </ul>
            </div>
          ) : null}

          {locales.length ? (
            <div className="story-controls__locales" data-testid="story-locales">
              <strong>翻译完成度</strong>
              <ul>
                {locales.map((locale) => (
                  <li key={locale.locale} data-testid={'story-locale-' + locale.locale}>
                    {locale.locale} · {locale.translatedKeys}/{locale.totalKeys} 键 · {locale.completionPercent}%
                  </li>
                ))}
              </ul>
            </div>
          ) : null}

          <div className="story-controls__hooks">
            <strong>剧情包钩子</strong>
            <p>钩子默认关闭；开启前请确认你信任这个包。</p>
            <button
              type="button"
              className="button button--quiet"
              data-testid="story-hooks-toggle"
              aria-pressed={hooksEnabled}
              onClick={() => void toggleHooks(!hooksEnabled)}
            >
              {hooksEnabled ? '关闭钩子' : '启用钩子'}
            </button>
            {declaredHooks.length ? <small>包声明：{declaredHooks.join('、')}</small> : null}
          </div>

          <button type="button" className="button button--quiet" data-testid="story-voice-retry" onClick={() => void retryVoice()}>
            重试合成此句
          </button>

          {message ? <p className="status-line" role="status" data-testid="story-controls-message">{message}</p> : null}
        </div>
      ) : null}
    </section>
  )
}
