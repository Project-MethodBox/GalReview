import { useState } from 'react'
import { Link, useParams } from 'react-router'
import AppShell, { PageHeader } from '../components/AppShell'
import GameGalleryPanel from '../components/GameGalleryPanel'
import StoryPackagePanel from '../components/StoryPackagePanel'
import { readWorkflow } from '../lib/workflow'

/**
 * 画廊页（方案 §12.4）。
 *
 * CG 网格 + 结局列表；未解锁显示剪影。故事包在本地工作流里，
 * 还没生成过故事时显示空态而不是报错。
 */
export default function GameGalleryPage() {
  const { projectId = '' } = useParams()
  const [packageId] = useState(() => readWorkflow().gamePackage?.packageId || '')

  return (
    <AppShell>
      <main className="page game-gallery-page">
        <PageHeader title="画廊" description="收集到的画面与走到的结局" actions={<Link className="button button--quiet" to={`/projects/${projectId}`}>返回研习册</Link>} />
        {packageId ? (
          <>
            <GameGalleryPanel packageId={packageId} />
            <StoryPackagePanel packageId={packageId} />
          </>
        ) : (
          <section className="workspace-card" data-testid="game-gallery-empty">
            <h2>还没有可看的画廊</h2>
            <p>先在研习册里进入一次故事回响，画廊会自动出现。</p>
            <Link className="button button--primary" to={`/projects/${projectId}`}>去研习册</Link>
          </section>
        )}
      </main>
    </AppShell>
  )
}
