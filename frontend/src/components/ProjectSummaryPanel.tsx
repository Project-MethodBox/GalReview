import type { ProjectSummary } from '../types/api'

interface ProjectSummaryPanelProps {
  summary: ProjectSummary
  onOpenDemo(pointId: string): void
}

/**
 * 研习册总结（方案 §11.4）。
 *
 * 知识点逐条 / 易错 / 对照表 / 考前清单四块；每个知识点可以直接开知识演示。
 */
export default function ProjectSummaryPanel({ summary, onOpenDemo }: ProjectSummaryPanelProps) {
  return (
    <section className="workspace-card project-summary" data-testid="project-summary">
      <span className="section-label">总结</span>
      <h2>这册要记住的东西</h2>

      <section className="project-summary__block" data-testid="project-summary-points">
        <h3>知识点逐条</h3>
        <ul>
          {summary.points.map((point) => (
            <li key={point.pointId} id={'point-' + point.pointId} data-testid={'project-summary-point-' + point.pointId}>
              <div>
                <strong>{point.title}</strong>
                <p>{point.summary}</p>
                {point.masteryScore !== null ? <small>当前熟练度 {Math.round(point.masteryScore * 100)} / 100</small> : null}
              </div>
              <button className="button button--quiet" type="button" onClick={() => onOpenDemo(point.pointId)}>演示</button>
            </li>
          ))}
          {summary.points.length === 0 ? <li className="project-summary__empty">还没有可总结的知识点。</li> : null}
        </ul>
      </section>

      <section className="project-summary__block" data-testid="project-summary-mistakes">
        <h3>易错点</h3>
        <ul>
          {summary.mistakes.map((item) => (
            <li key={item.pointId + item.reason}>
              <strong>{item.title}</strong>
              <span>{item.reason}</span>
            </li>
          ))}
          {summary.mistakes.length === 0 ? <li className="project-summary__empty">暂时没有易错记录。</li> : null}
        </ul>
      </section>

      <section className="project-summary__block" data-testid="project-summary-comparisons">
        <h3>对照表</h3>
        {summary.comparisons.map((comparison) => (
          <div key={comparison.title}>
            <h4>{comparison.title}</h4>
            <table>
              <tbody>
                {comparison.rows.map((row, index) => (
                  <tr key={index}><td>{row.left}</td><td>{row.right}</td></tr>
                ))}
              </tbody>
            </table>
          </div>
        ))}
        {summary.comparisons.length === 0 ? <p className="project-summary__empty">暂时没有对照表。</p> : null}
      </section>

      <section className="project-summary__block" data-testid="project-summary-checklist">
        <h3>考前清单</h3>
        <ul>
          {summary.checklist.map((item) => (<li key={item}>{item}</li>))}
          {summary.checklist.length === 0 ? <li className="project-summary__empty">清单还没生成。</li> : null}
        </ul>
      </section>
    </section>
  )
}
