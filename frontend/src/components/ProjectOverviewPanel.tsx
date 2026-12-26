import type { ProjectOverview } from '../types/api'

interface ProjectOverviewPanelProps {
  overview: ProjectOverview
  /** pointId → 标题，用来把「各部分链接」落到总结页的具体知识点。 */
  pointTitles: Record<string, string>
}

/**
 * 研习册总览（方案 §11.4）。
 *
 * 说清「这册讲什么、分几部分」，每一部分都能点到具体知识点。
 */
export default function ProjectOverviewPanel({ overview, pointTitles }: ProjectOverviewPanelProps) {
  return (
    <section className="workspace-card project-overview" data-testid="project-overview">
      <span className="section-label">总览</span>
      <h2>{overview.title}</h2>
      <p className="project-overview__summary">{overview.summary}</p>
      <p className="project-overview__count">共 {overview.sections.length} 部分</p>
      <ul className="project-overview__sections">
        {overview.sections.map((section) => (
          <li key={section.id} data-testid={'project-overview-section-' + section.id}>
            <h3>{section.title}</h3>
            <p>{section.summary}</p>
            <ul>
              {section.pointIds.map((pointId) => (
                <li key={pointId}>
                  <a href={'#point-' + pointId}>{pointTitles[pointId] || pointId}</a>
                </li>
              ))}
            </ul>
          </li>
        ))}
        {overview.sections.length === 0 ? <li className="project-overview__empty">总览还没整理出来。</li> : null}
      </ul>
    </section>
  )
}
