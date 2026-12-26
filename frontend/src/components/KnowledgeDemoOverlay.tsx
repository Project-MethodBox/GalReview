import { useEffect, useState } from 'react'
import { api } from '../lib/api'
import type { KnowledgeDemo } from '../types/api'

interface KnowledgeDemoOverlayProps {
  projectId: string
  pointId: string
  onClose(): void
}

/**
 * 知识演示（方案 §11.7）。
 *
 * 全屏静态演示：定义卡 → 公式/表格 → 流程图（有则显示）→ 一道自测。
 * 内容全部来自后端预先生成的静态数据，播放过程中不调用模型。
 */
export default function KnowledgeDemoOverlay({ projectId, pointId, onClose }: KnowledgeDemoOverlayProps) {
  const [demo, setDemo] = useState<KnowledgeDemo | null>(null)
  const [message, setMessage] = useState('')
  const [picked, setPicked] = useState<number | null>(null)

  useEffect(() => {
    let active = true
    void api.getKnowledgeDemo(projectId, pointId)
      .then((value) => { if (active) setDemo(value) })
      .catch((reason: unknown) => {
        if (active) setMessage(reason instanceof Error ? reason.message : '演示内容暂时不可用。')
      })
    return () => { active = false }
  }, [projectId, pointId])

  return (
    <div className="preview-overlay" role="presentation" onMouseDown={(event) => { if (event.target === event.currentTarget) onClose() }}>
      <section className="knowledge-demo" role="dialog" aria-modal="true" aria-label="知识演示" data-testid="knowledge-demo">
        <header>
          <div>
            <span>知识演示</span>
            <h2 data-testid="knowledge-demo-title">{demo?.title || '正在准备演示…'}</h2>
          </div>
          <button type="button" aria-label="关闭演示" data-testid="knowledge-demo-close" onClick={onClose}>关闭</button>
        </header>

        {demo ? (
          <div className="knowledge-demo__body">
            <section className="knowledge-demo__card" data-testid="knowledge-demo-definition">
              <h3>{demo.definition.title}</h3>
              <p>{demo.definition.body}</p>
            </section>

            {demo.formula?.rows?.length ? (
              <section className="knowledge-demo__card" data-testid="knowledge-demo-formula">
                <h3>{demo.formula.title}</h3>
                <dl>{demo.formula.rows.map((row) => (<div key={row.label}><dt>{row.label}</dt><dd>{row.value}</dd></div>))}</dl>
              </section>
            ) : null}

            {demo.table?.rows?.length ? (
              <section className="knowledge-demo__card" data-testid="knowledge-demo-table">
                <h3>{demo.table.title}</h3>
                <table>
                  <thead><tr>{demo.table.headers.map((header) => (<th key={header}>{header}</th>))}</tr></thead>
                  <tbody>{demo.table.rows.map((row, index) => (<tr key={index}>{row.map((cell, cellIndex) => (<td key={cellIndex}>{cell}</td>))}</tr>))}</tbody>
                </table>
              </section>
            ) : null}

            {demo.flow?.steps?.length ? (
              <section className="knowledge-demo__card" data-testid="knowledge-demo-flow">
                <h3>{demo.flow.title}</h3>
                <ol>{demo.flow.steps.map((step, index) => (<li key={index}>{step}</li>))}</ol>
              </section>
            ) : null}

            {demo.selfTest ? (
              <section className="knowledge-demo__card knowledge-demo__selftest" data-testid="knowledge-demo-selftest">
                <h3>自测</h3>
                <p>{demo.selfTest.prompt}</p>
                <div className="knowledge-demo__options">
                  {demo.selfTest.options.map((option, index) => (
                    <button
                      key={index}
                      type="button"
                      className="button button--quiet"
                      data-testid={'knowledge-demo-option-' + index}
                      onClick={() => setPicked(index)}
                    >
                      {option}
                    </button>
                  ))}
                </div>
                {picked !== null ? (
                  <p className="knowledge-demo__answer" data-testid="knowledge-demo-answer">
                    {picked === demo.selfTest.answerIndex ? '答对了。' : '再看看上面的定义卡。'}
                  </p>
                ) : null}
              </section>
            ) : null}
          </div>
        ) : <p className="status-line" role="status">{message || '正在准备演示…'}</p>}
      </section>
    </div>
  )
}
