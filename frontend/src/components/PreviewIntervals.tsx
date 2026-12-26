import { formatInterval } from '../lib/reviewCalendar'
import type { ReviewPreviewIntervals } from '../types/api'

export type PreviewRating = 'again' | 'hard' | 'good' | 'easy'

interface ReviewPreviewIntervalsProps {
  intervals: ReviewPreviewIntervals | null | undefined
  /** 选择一档评分；不传则组件只展示预览。 */
  onRate?: (rating: PreviewRating) => void
  disabled?: boolean
}

const ratingLabels: Record<PreviewRating, string> = {
  again: '重来',
  hard: '有点难',
  good: '记得',
  easy: '很轻松',
}

/**
 * 四档评分按钮 + 预览间隔（方案 §6.2 / §14）。
 * 间隔是「如果按这一档评分，下次会安排在多久之后」，先答再看间隔。
 */
export default function ReviewPreviewIntervals({ intervals, onRate, disabled }: ReviewPreviewIntervalsProps) {
  if (!intervals) return null
  const order: PreviewRating[] = ['again', 'hard', 'good', 'easy']
  return (
    <div className="review-preview-intervals" data-testid="preview-intervals">
      {order.map((rating) => (
        <button
          key={rating}
          type="button"
          className="review-preview-intervals__button"
          data-testid={'preview-interval-' + rating}
          disabled={disabled}
          onClick={() => onRate?.(rating)}
        >
          <span>{ratingLabels[rating]}</span>
          <small>{formatInterval(intervals[rating])}</small>
        </button>
      ))}
    </div>
  )
}
