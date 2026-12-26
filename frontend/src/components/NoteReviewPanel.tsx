import { useEffect, useState } from 'react'
import { api } from '../lib/api'
import type { KnowledgePoint } from '../types/api'

interface NoteReviewPanelProps {
  questionId: string
  knowledgePointId: string | null
}

type NoteRating = 'remembered' | 'fuzzy' | 'forgotten'

const RATING_KEY = 'galreview.note-review'
const ratingLabels: Record<NoteRating, string> = { remembered: '记住了', fuzzy: '模糊', forgotten: '忘了' }

function readRatings(): Record<string, NoteRating> {
  try {
    const raw = localStorage.getItem(RATING_KEY)
    return raw ? (JSON.parse(raw) as Record<string, NoteRating>) : {}
  } catch {
    return {}
  }
}

function writeRating(questionId: string, rating: NoteRating) {
  const next = { ...readRatings(), [questionId]: rating }
  try {
    localStorage.setItem(RATING_KEY, JSON.stringify(next))
  } catch {
    // 浏览器禁用了本地存储时，自评只在这一页有效，不影响其它流程。
  }
}

/**
 * 笔记复习（方案 §7.3）。
 *
 * 「回看原段落」跳到资料页并高亮该知识点的引用片段；
 * 看完回来评「记住了 / 模糊 / 忘了」——只写本地记录与提示，不改掌握度。
 */
export default function NoteReviewPanel({ questionId, knowledgePointId }: NoteReviewPanelProps) {
  const [point, setPoint] = useState<KnowledgePoint | null>(null)
  const [referenceError, setReferenceError] = useState('')
  const [rating, setRating] = useState<NoteRating | undefined>(() => readRatings()[questionId])

  useEffect(() => {
    if (!knowledgePointId) return
    let active = true
    void api.getKnowledgePoint(knowledgePointId)
      .then((value) => { if (active) setPoint(value) })
      .catch((reason: unknown) => {
        if (active) setReferenceError(reason instanceof Error ? reason.message : '暂时拿不到这段资料的出处。')
      })
    return () => { active = false }
  }, [knowledgePointId])

  const reference = point?.sourceReferences?.find((item) => item.quote && item.quote.trim())

  function rate(next: NoteRating) {
    setRating(next)
    writeRating(questionId, next)
  }

  return (
    <div className="note-review" data-testid="note-review">
      <div className="note-review__actions">
        {reference ? (
          <a
            className="button button--quiet"
            data-testid="note-review-source"
            href={`/materials?materialId=${encodeURIComponent(reference.materialId)}&highlight=${encodeURIComponent(reference.quote ?? '')}`}
          >
            回看原段落
          </a>
        ) : (
          <span className="note-review__hint" data-testid="note-review-source-missing">
            {referenceError || (knowledgePointId ? '这段资料暂时没有可回看的引用片段。' : '这道题还没有绑定知识点，无法回看原文。')}
          </span>
        )}
      </div>
      <div className="note-review__rating">
        <span>看完回来评一句：</span>
        {(['remembered', 'fuzzy', 'forgotten'] as NoteRating[]).map((option) => (
          <button
            key={option}
            type="button"
            className={'button button--quiet' + (rating === option ? ' is-active' : '')}
            data-testid={'note-rating-' + option}
            aria-pressed={rating === option}
            onClick={() => rate(option)}
          >
            {ratingLabels[option]}
          </button>
        ))}
      </div>
      {rating ? <p className="note-review__recorded" data-testid="note-review-recorded">已记录：{ratingLabels[rating]}（只写本地记录，不改变掌握度）</p> : null}
    </div>
  )
}
