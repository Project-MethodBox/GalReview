import type { AnswerDiff } from '../types/api'

interface AnswerDiffViewProps {
  /** 后端返回的字符级比对；字段未就绪时为空，界面不显示（优雅降级）。 */
  diff?: AnswerDiff | null
}

const kindLabels = { correct: '正确', wrong: '写错', missing: '缺少' } as const

/**
 * 输入比对的展示（方案 §7.2）。
 *
 * 只展示、不参与判分：后端没返回 diff 时整个组件不渲染，
 * 用户不会看到「比对功能坏了」的提示，也不会阻断答题流程。
 */
export default function AnswerDiffView({ diff }: AnswerDiffViewProps) {
  if (!diff || !diff.segments?.length) return null
  const counts = diff.segments.reduce(
    (acc, segment) => {
      acc[segment.kind] += Array.from(segment.text).length
      return acc
    },
    { correct: 0, wrong: 0, missing: 0 },
  )
  return (
    <div className="answer-diff" data-testid="answer-diff">
      <strong>逐字比对</strong>
      <p className="answer-diff__segments">
        {diff.segments.map((segment, index) => (
          <span
            key={index}
            className={'answer-diff__segment answer-diff__segment--' + segment.kind}
            title={kindLabels[segment.kind]}
          >
            {segment.text}
          </span>
        ))}
      </p>
      <small>正确 {counts.correct} 字 · 写错 {counts.wrong} 字 · 缺少 {counts.missing} 字（只作参考，不影响判分）</small>
    </div>
  )
}
