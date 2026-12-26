import { request, json, query, collectPages } from './client'
import { createUuidV4 } from '../uuid'
import type {
  Chapter,
  GraphBuildJob,
  KnowledgeGraphSummary,
  KnowledgeGraphPage,
  KnowledgePoint,
  KnowledgePointPage,
  KnowledgeRelation,
  KnowledgeRelationPage,
  MasteryRecord,
  MasteryRecordPage,
  PlanGraph,
  Uuid,
  DateTime,
  DailyTask,
  ReviewAdjustment,
  ReviewCalendarDay,
  ReviewSchedulerSettings,
  SchedulerKind,
  StageReport,
  StreakState,
} from '../../types/api'

export function createGraphBuild(studyProjectId: string, materialId: string, subjectHint?: string): Promise<GraphBuildJob> {
  return request('/knowledge-graph-builds', {
    method: 'POST',
    headers: { 'Idempotency-Key': createUuidV4() },
    body: json({
      materialId,
      studyProjectId,
      subjectHint: subjectHint?.trim().toUpperCase() || undefined,
      segmentationMode: 'AUTO',
      extractorVersion: 'knowledge-extractor-v3',
    }),
  })
}

export function getGraphBuild(buildId: string): Promise<GraphBuildJob> {
  return request(`/knowledge-graph-builds/${encodeURIComponent(buildId)}`)
}

export function getKnowledgeGraph(graphId: string): Promise<KnowledgeGraphSummary> {
  return request(`/knowledge-graphs/${encodeURIComponent(graphId)}`)
}

export function listKnowledgeGraphs(studyProjectId: string, cursor?: string): Promise<KnowledgeGraphPage> {
  return request(`/knowledge-graphs${query({ studyProjectId, limit: 100, cursor })}`)
}

export function getAllKnowledgeGraphs(studyProjectId: string): Promise<KnowledgeGraphSummary[]> {
  return collectPages<KnowledgeGraphSummary>((cursor) =>
    request(`/knowledge-graphs${query({ studyProjectId, limit: 100, cursor })}`),
  )
}

export function getChapters(graphId: string): Promise<Chapter[]> {
  return request(`/knowledge-graphs/${encodeURIComponent(graphId)}/chapters`)
}

export function getPoints(graphId: string, cursor?: string): Promise<KnowledgePointPage> {
  return request(`/knowledge-graphs/${encodeURIComponent(graphId)}/points${query({ limit: 100, cursor })}`)
}

export function getAllPoints(graphId: string): Promise<KnowledgePoint[]> {
  return collectPages<KnowledgePoint>((cursor) =>
    request(`/knowledge-graphs/${encodeURIComponent(graphId)}/points${query({ limit: 100, cursor })}`),
  )
}

export function getKnowledgePoint(pointId: string): Promise<KnowledgePoint> {
  return request(`/knowledge-points/${encodeURIComponent(pointId)}`)
}

export function getRelations(graphId: string, cursor?: string): Promise<KnowledgeRelationPage> {
  return request(`/knowledge-graphs/${encodeURIComponent(graphId)}/relations${query({ limit: 100, cursor })}`)
}

export function getAllRelations(graphId: string): Promise<KnowledgeRelation[]> {
  return collectPages<KnowledgeRelation>((cursor) =>
    request(`/knowledge-graphs/${encodeURIComponent(graphId)}/relations${query({ limit: 100, cursor })}`),
  )
}

export function getMasteryRecords(graphId: string, cursor?: string): Promise<MasteryRecordPage> {
  return request(`/mastery-records${query({ graphId, limit: 100, cursor })}`)
}

export function getAllMasteryRecords(graphId: string): Promise<MasteryRecord[]> {
  return collectPages<MasteryRecord>((cursor) =>
    request(`/mastery-records${query({ graphId, limit: 100, cursor })}`),
  )
}

export function createAssessmentPlan(
  graphId: string,
  chapterIds: string[],
  options: { maxQuestions?: number; coverageTarget?: number; maximumInferenceDepth?: number } = {},
): Promise<PlanGraph> {
  return request('/assessment-plans', {
    method: 'POST',
    body: json({
      graphId,
      chapterIds,
      maxQuestions: options.maxQuestions ?? 6,
      coverageTarget: options.coverageTarget ?? 0.8,
      maximumInferenceDepth: options.maximumInferenceDepth ?? 3,
    }),
  })
}

export function createLearningPlan(
  graphId: string,
  chapterIds: string[],
  options: { maxPoints?: number; maximumDependencyDepth?: number } = {},
): Promise<PlanGraph> {
  return request('/learning-plans', {
    method: 'POST',
    body: json({
      graphId,
      chapterIds,
      maxPoints: options.maxPoints ?? 12,
      maximumDependencyDepth: options.maximumDependencyDepth ?? 5,
    }),
  })
}

/* ===== 复习调度与连续性（方案 §6 / §8） ===== */

/** 读取册级调度设置：scheduler + 目标保留率 + 每日预算。 */
export function getReviewScheduler(studyProjectId: string): Promise<ReviewSchedulerSettings> {
  return request('/study-projects/' + encodeURIComponent(studyProjectId) + '/review-scheduler')
}

/** 保存册级调度设置（每册独立，不做全局切换）。 */
export function updateReviewScheduler(
  studyProjectId: string,
  settings: { scheduler: SchedulerKind; desiredRetention: number; dailyNew: number; dailyReview: number },
): Promise<ReviewSchedulerSettings> {
  return request('/study-projects/' + encodeURIComponent(studyProjectId) + '/review-scheduler', {
    method: 'PUT',
    body: json(settings),
  })
}

/** 复习日历数据：每天的作答数与逾期数（月视图与热力共用）。 */
export function getReviewCalendar(studyProjectId: string, from: string, to: string): Promise<ReviewCalendarDay[]> {
  return request('/study-projects/' + encodeURIComponent(studyProjectId) + '/review-calendar' + query({ from, to }))
}

/** 改期：把某个知识点推迟若干天，不改历史与掌握度。 */
export function adjustReviewSchedule(
  studyProjectId: string,
  adjustment: ReviewAdjustment,
): Promise<{ pointId: Uuid; nextReviewAt: DateTime }> {
  return request('/study-projects/' + encodeURIComponent(studyProjectId) + '/review-adjustments', {
    method: 'POST',
    body: json(adjustment),
  })
}

/** 连续天数与每日任务（当前用户）。 */
export function getStreaks(): Promise<StreakState> {
  return request('/streaks')
}

/** 某个研习册的每日任务。 */
export function getDailyTasks(studyProjectId: string): Promise<{ tasks: DailyTask[] }> {
  return request('/study-projects/' + encodeURIComponent(studyProjectId) + '/daily-tasks')
}

/** 阶段报告：最近 N 天与前 N 天的对比。 */
export function getStageReport(studyProjectId: string, days = 14): Promise<StageReport> {
  return request('/study-projects/' + encodeURIComponent(studyProjectId) + '/stage-reports' + query({ days }))
}
