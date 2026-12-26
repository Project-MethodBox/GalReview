import { useEffect, useMemo, useState } from 'react'
import { Link, useParams } from 'react-router'
import AppShell, { PageHeader } from '../components/AppShell'
import KnowledgeDemoOverlay from '../components/KnowledgeDemoOverlay'
import ProjectOverviewPanel from '../components/ProjectOverviewPanel'
import ProjectSummaryPanel from '../components/ProjectSummaryPanel'
import { api } from '../lib/api'
import type { ProjectOverview, ProjectSummary } from '../types/api'

/**
 * 研习册总览与总结（方案 §11.4）。
 *
 * 总览说清「这册讲什么、分几部分」；总结给知识点逐条、易错、对照表与考前清单。
 * 两个接口各自失败时只显示一句说明，另一块照常可用。
 */
export default function ProjectOverviewPage() {
  const { projectId = '' } = useParams()
  const [overview, setOverview] = useState<ProjectOverview | null>(null)
  const [summary, setSummary] = useState<ProjectSummary | null>(null)
  const [message, setMessage] = useState('')
  const [demoPointId, setDemoPointId] = useState<string | null>(null)

  useEffect(() => {
    let active = true
    void api.getProjectOverview(projectId)
      .then((value) => { if (active) setOverview(value) })
      .catch((reason: unknown) => { if (active) setMessage(reason instanceof Error ? reason.message : '总览暂时不可用。') })
    void api.getProjectSummary(projectId)
      .then((value) => { if (active) setSummary(value) })
      .catch((reason: unknown) => { if (active) setMessage(reason instanceof Error ? reason.message : '总结暂时不可用。') })
    return () => { active = false }
  }, [projectId])

  const pointTitles = useMemo(
    () => Object.fromEntries((summary?.points ?? []).map((point) => [point.pointId, point.title])),
    [summary],
  )

  return (
    <AppShell>
      <main className="page project-overview-page">
        <PageHeader title="研习册总览与总结" description="先看这册讲什么，再看要记住什么" actions={<Link className="button button--quiet" to={`/projects/${projectId}`}>返回研习册</Link>} />
        {message ? <p className="status-line" role="status" data-testid="project-overview-message">{message}</p> : null}
        {overview ? <ProjectOverviewPanel overview={overview} pointTitles={pointTitles} /> : <p className="empty-row">正在读取总览…</p>}
        {summary ? <ProjectSummaryPanel summary={summary} onOpenDemo={(pointId) => setDemoPointId(pointId)} /> : <p className="empty-row">正在读取总结…</p>}
        {demoPointId ? (
          <KnowledgeDemoOverlay projectId={projectId} pointId={demoPointId} onClose={() => setDemoPointId(null)} />
        ) : null}
      </main>
    </AppShell>
  )
}
