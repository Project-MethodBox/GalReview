import { useEffect, useState, type ChangeEvent } from 'react'
import { api } from '../lib/api'
import type { StoryPackagePreview } from '../types/api'

interface StoryPackagePanelProps {
  packageId: string
}

/**
 * 剧情包面板（方案 §12.6 / §12.7）。
 *
 * 预览与轻编辑（改对白 → 重新校验）、导出 / 导入 .galpack。
 * 导入的包一律按「未审核」处理，钩子默认关闭。
 */
export default function StoryPackagePanel({ packageId }: StoryPackagePanelProps) {
  const [preview, setPreview] = useState<StoryPackagePreview | null>(null)
  const [edits, setEdits] = useState<Record<string, string>>({})
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let active = true
    void api.getGamePreview(packageId)
      .then((value) => { if (active) setPreview(value) })
      .catch((reason: unknown) => { if (active) setMessage(reason instanceof Error ? reason.message : '剧情包预览暂时不可用。') })
    return () => { active = false }
  }, [packageId])

  async function saveEdits() {
    setBusy(true)
    setMessage('')
    try {
      const list = Object.entries(edits).map(([key, text]) => {
        const [sceneId, index] = key.split(':')
        return { sceneId, dialogueIndex: Number(index), text }
      })
      const result = await api.updateGamePreview(packageId, list)
      setPreview(result)
      setEdits({})
      setMessage(result.validation.valid ? '修改已保存并通过校验。' : '修改已保存，但校验没有通过。')
    } catch (reason) {
      setMessage(reason instanceof Error ? reason.message : '修改保存失败。')
    } finally {
      setBusy(false)
    }
  }

  async function exportPack() {
    setBusy(true)
    setMessage('')
    try {
      const blob = await api.exportGamePackage(packageId, true)
      const url = URL.createObjectURL(blob); const anchor = document.createElement('a')
      anchor.href = url; anchor.download = packageId + '.galpack'; anchor.click(); URL.revokeObjectURL(url)
      setMessage('剧情包已导出为 .galpack。')
    } catch (reason) {
      setMessage(reason instanceof Error ? reason.message : '剧情包导出失败。')
    } finally {
      setBusy(false)
    }
  }

  async function importPack(event: ChangeEvent<HTMLInputElement>) {
    const file = event.target.files?.[0]
    if (!file) return
    setBusy(true)
    setMessage('')
    try {
      const result = await api.importGamePackage(file, false)
      setMessage('已导入剧情包 ' + result.packageId + '（未审核，钩子默认关闭）。')
    } catch (reason) {
      setMessage(reason instanceof Error ? reason.message : '剧情包导入失败。')
    } finally {
      setBusy(false)
      event.target.value = ''
    }
  }

  return (
    <section className="workspace-card story-package-panel" data-testid="story-package-panel">
      <span className="section-label">剧情包</span>
      <h2>预览与携带</h2>
      <p>可以改对白并重新校验，也可以把包导出成 .galpack 或导入别人的包。</p>

      {preview ? (
        <div className="story-package-panel__preview" data-testid="story-preview">
          <small>
            共 {preview.preview.sceneCount} 个场景 · 校验{preview.validation.valid ? '通过' : '未通过'}
            {preview.preview.author ? ' · 作者 ' + preview.preview.author : ''}
            {preview.preview.unreviewed ? ' · 未审核' : ''}
          </small>
          {preview.preview.scenes.map((scene) => (
            <section key={scene.sceneId} data-testid={'story-preview-scene-' + scene.sceneId}>
              <h3>{scene.title || scene.sceneId}</h3>
              {scene.dialogue.map((line) => {
                const key = scene.sceneId + ':' + String(line.index)
                return (
                  <label key={key} className="story-package-panel__line">
                    <span>{line.speakerId}</span>
                    <textarea
                      rows={2}
                      data-testid={'story-preview-line-' + key}
                      value={edits[key] ?? line.text}
                      onChange={(event) => setEdits((current) => ({ ...current, [key]: event.target.value }))}
                    />
                  </label>
                )
              })}
            </section>
          ))}
          {Object.keys(edits).length ? (
            <button className="button button--primary" type="button" disabled={busy} data-testid="story-preview-save" onClick={() => void saveEdits()}>
              保存修改并重新校验
            </button>
          ) : null}
        </div>
      ) : null}

      <div className="story-package-panel__actions">
        <button className="button button--quiet" type="button" disabled={busy} data-testid="story-export" onClick={() => void exportPack()}>
          导出 .galpack
        </button>
        <label className="story-package-panel__import">
          导入 .galpack
          <input type="file" accept=".galpack" disabled={busy} data-testid="story-import" onChange={(event) => void importPack(event)} />
        </label>
      </div>

      {message ? <p className="status-line" role="status" data-testid="story-package-message">{message}</p> : null}
    </section>
  )
}
