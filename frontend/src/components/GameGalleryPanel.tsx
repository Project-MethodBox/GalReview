import { useEffect, useState } from 'react'
import { api } from '../lib/api'
import type { GameGallery } from '../types/api'

interface GameGalleryPanelProps {
  packageId: string
}

/**
 * CG 与结局画廊（方案 §12.4）。
 *
 * 未解锁的条目只显示剪影，不泄露内容；后端未就绪时显示空态而不是报错。
 */
export default function GameGalleryPanel({ packageId }: GameGalleryPanelProps) {
  const [gallery, setGallery] = useState<GameGallery | null>(null)
  const [message, setMessage] = useState('')

  useEffect(() => {
    let active = true
    void api.getGameGallery(packageId)
      .then((value) => { if (active) setGallery(value) })
      .catch((reason: unknown) => {
        if (active) setMessage(reason instanceof Error ? reason.message : '画廊暂时不可用。')
      })
    return () => { active = false }
  }, [packageId])

  const cg = gallery?.cg ?? []
  const endings = gallery?.endings ?? []

  return (
    <div className="game-gallery" data-testid="game-gallery">
      <section className="workspace-card">
        <span className="section-label">CG</span>
        <h2>收集到的画面</h2>
        <div className="game-gallery__grid">
          {cg.map((item) => (
            <figure key={item.cgId} data-testid={'gallery-cg-' + item.cgId} className={item.unlocked ? 'is-unlocked' : 'is-locked'}>
              {item.unlocked ? <img src={item.assetId} alt={item.title || item.cgId} /> : <div className="game-gallery__silhouette" aria-label="未解锁" />}
              <figcaption>{item.unlocked ? (item.title || item.cgId) : '未解锁'}</figcaption>
            </figure>
          ))}
          {cg.length === 0 ? <p className="empty-row">还没有收集到画面。</p> : null}
        </div>
      </section>

      <section className="workspace-card">
        <span className="section-label">结局</span>
        <h2>走到的结局</h2>
        <ul className="game-gallery__endings">
          {endings.map((item) => (
            <li key={item.endingId} data-testid={'gallery-ending-' + item.endingId} className={item.unlocked ? 'is-unlocked' : 'is-locked'}>
              {item.unlocked ? item.title : '？？？（未解锁）'}
            </li>
          ))}
          {endings.length === 0 ? <li className="empty-row">还没有走到任何结局。</li> : null}
        </ul>
      </section>

      {message ? <p className="status-line" role="status" data-testid="game-gallery-message">{message}</p> : null}
    </div>
  )
}
