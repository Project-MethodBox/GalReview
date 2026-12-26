import { request, requestBlob, json, collectPages, UPLOAD_TIMEOUT_MS, QUESTION_BANK_TIMEOUT_MS } from './client'
import { createUuidV4 } from '../uuid'
import type {
  StudyProject,
  PracticeProjectDetails,
  PracticeQuestion,
  PracticeQuestionKind,
  PracticeSession,
  PracticeAnswer,
  ExamPaper,
  PracticeJob,
  QuestionHelp,
  SharedPracticePackage,
  CoverageAudit,
  ReviewInboxItem,
  WrongQuestionRound,
  HintLevel,
  PracticeHint,
  TeachingSession,
  TeachingQuestionDraft,
  ProjectOverview,
  ProjectSummary,
  KnowledgeDemo,
} from '../../types/api'

export function listPracticeProjects(): Promise<{ items: StudyProject[]; nextCursor: string | null }> {
  return request('/practice-projects')
}

export function createPracticeProject(input: { name: string; subjectCode?: string; materialIds: string[]; graphId?: null }): Promise<StudyProject> {
  return request('/practice-projects', { method: 'POST', body: json(input) })
}

export function updatePracticeProject(project: StudyProject, input: { name?: string; subjectCode?: string; materialIds?: string[]; graphId?: string }): Promise<StudyProject> {
  return request(`/practice-projects/${encodeURIComponent(project.projectId)}`, {
    method: 'PATCH', body: json({ ...input, version: project.version }),
  })
}

export function getPracticeProject(projectId: string): Promise<PracticeProjectDetails> {
  return request(`/practice-projects/${encodeURIComponent(projectId)}`)
}

export function listPracticeQuestions(projectId: string): Promise<{ items: PracticeQuestion[]; nextCursor: string | null }> {
  return request(`/practice-projects/${encodeURIComponent(projectId)}/questions`)
}

export function createPracticeQuestion(projectId: string, input: {
  kind: PracticeQuestionKind; prompt: string; options: Array<{ id: string; text: string }>; correctAnswers: string[]
  explanation?: string; score: number; difficulty: number; knowledgePointId?: string; status: 'DRAFT' | 'READY'
}): Promise<PracticeQuestion> {
  return request(`/practice-projects/${encodeURIComponent(projectId)}/questions`, { method: 'POST', body: json({ ...input, sourceReferences: [] }) })
}

export function updatePracticeQuestion(question: PracticeQuestion, status: 'DRAFT' | 'READY'): Promise<PracticeQuestion> {
  return request(`/practice-questions/${encodeURIComponent(question.questionId)}`, {
    method: 'PATCH', body: json({ kind: question.kind, prompt: question.prompt, options: question.options,
      correctAnswers: question.correctAnswers, explanation: question.explanation, score: question.score,
      difficulty: question.difficulty, knowledgePointId: question.knowledgePointId,
      sourceReferences: question.sourceReferences, status, version: question.version }),
  })
}

export function createPracticeSession(input: { projectId: string; mode: 'RANDOM' | 'SMART_REVIEW' | 'EXAM'; questionCount?: number; examPaperId?: string; reviewPlanId?: string; snapshotVersion?: string }): Promise<PracticeSession> {
  return request('/practice-sessions', { method: 'POST', body: json({ ...input, kinds: [] }) })
}

export function getPracticeSession(sessionId: string): Promise<PracticeSession> {
  return request(`/practice-sessions/${encodeURIComponent(sessionId)}`)
}

export function savePracticeAnswer(sessionId: string, questionId: string, answer: string[], responseTimeMs: number, attemptNumber = 1, hintsUsed = 0): Promise<PracticeAnswer> {
  return request(`/practice-sessions/${encodeURIComponent(sessionId)}/answers/${encodeURIComponent(questionId)}`, {
    method: 'PUT', body: json({ answer, responseTimeMs, attemptNumber, hintsUsed, idempotencyKey: createUuidV4() }),
  })
}

export function completePracticeSession(sessionId: string): Promise<{ session: PracticeSession; evidence: unknown }> {
  return request(`/practice-sessions/${encodeURIComponent(sessionId)}/completion`, { method: 'POST', body: json({ idempotencyKey: createUuidV4() }) })
}

export function createExamPaper(projectId: string, input: { title: string; questionCount: number; durationSeconds: number; reviewPlanId: string; snapshotVersion: string }): Promise<ExamPaper> {
  return request(`/practice-projects/${encodeURIComponent(projectId)}/exam-papers`, { method: 'POST', body: json(input) })
}

export function generatePracticeQuestions(projectId: string, input: { reviewPlanId: string; snapshotVersion: string; kinds: PracticeQuestionKind[]; targetCount?: number }): Promise<PracticeJob> {
  return request(`/practice-projects/${encodeURIComponent(projectId)}/question-generations`, {
    method: 'POST', body: json({ ...input, idempotencyKey: createUuidV4(), generatorVersion: 'recite-question-v2' }), timeoutMs: QUESTION_BANK_TIMEOUT_MS,
  })
}

export function importExam(projectId: string, materialId: string): Promise<PracticeJob> {
  return request('/exam-import-jobs', { method: 'POST', body: json({ projectId, materialId, idempotencyKey: createUuidV4() }), timeoutMs: UPLOAD_TIMEOUT_MS })
}

export function getQuestionHelp(questionId: string, generateExplanation = false): Promise<QuestionHelp> {
  return request(`/practice-questions/${encodeURIComponent(questionId)}/help`, { method: 'POST', body: json({ generateExplanation }) })
}

export function importPracticePackage(file: File, materialIds: string[]): Promise<{ project: StudyProject; importedQuestionCount: number; importedFromSchema: string; diagnostics: string[] }> {
  const body = new FormData(); body.append('file', file); materialIds.forEach((id) => body.append('materialIds', id))
  return request('/practice-packages/imports', { method: 'POST', body, timeoutMs: UPLOAD_TIMEOUT_MS })
}

export function exportPracticePackage(projectId: string): Promise<Blob> {
  return requestBlob(`/practice-projects/${encodeURIComponent(projectId)}/package`)
}

export function publishPracticePackage(projectId: string, version: string, visibility: 'PRIVATE' | 'UNLISTED' | 'PUBLIC'): Promise<SharedPracticePackage> {
  return request(`/practice-projects/${encodeURIComponent(projectId)}/publications`, { method: 'POST', body: json({ version, visibility }) })
}

export function listSharedPracticePackages(queryParam?: string): Promise<{ items: SharedPracticePackage[]; nextCursor: string | null }> {
  const params = new URLSearchParams(); if (queryParam?.trim()) params.set('query', queryParam.trim())
  return request(`/shared-practice-packages${params.size ? `?${params}` : ''}`)
}

export function getSharedPracticePackageContent(packageId: string): Promise<Blob> {
  return requestBlob(`/shared-practice-packages/${encodeURIComponent(packageId)}/content`)
}

/* ===== 待复核 Inbox、覆盖审计与错题轮（方案 §9 / §7.6） ===== */

/** 待复核题目：自动成题先进这里，验收后才进正式题库。 */
export function listReviewInbox(projectId: string): Promise<{ items: ReviewInboxItem[] }> {
  return request('/practice-projects/' + encodeURIComponent(projectId) + '/review-inbox')
}

/** 接受一条待复核题目 → 进入正式题库。 */
export function acceptReviewInboxItem(projectId: string, questionId: string): Promise<ReviewInboxItem> {
  return request(
    '/practice-projects/' + encodeURIComponent(projectId) + '/review-inbox/' + encodeURIComponent(questionId) + '/accept',
    { method: 'POST', body: json({}) },
  )
}

/** 驳回一条待复核题目（必须带原因）。 */
export function rejectReviewInboxItem(projectId: string, questionId: string, reason: string): Promise<ReviewInboxItem> {
  return request(
    '/practice-projects/' + encodeURIComponent(projectId) + '/review-inbox/' + encodeURIComponent(questionId) + '/reject',
    { method: 'POST', body: json({ reason }) },
  )
}

/** 覆盖审计：哪些资料页已被知识点引用，未覆盖的给出原因。 */
export function getCoverageAudit(projectId: string): Promise<CoverageAudit> {
  return request('/practice-projects/' + encodeURIComponent(projectId) + '/coverage-audit')
}

/** 当前错题轮（两对即出）。 */
export function getWrongQuestionRound(projectId: string): Promise<WrongQuestionRound> {
  return request('/practice-projects/' + encodeURIComponent(projectId) + '/wrong-question-rounds/current')
}

/** 开始或继续一轮错题重做。 */
export function startWrongQuestionRound(projectId: string): Promise<WrongQuestionRound> {
  return request('/practice-projects/' + encodeURIComponent(projectId) + '/wrong-question-rounds', {
    method: 'POST',
    body: json({}),
  })
}

/* ===== 学习闭环：提示、讲一讲、总览总结、计划导出、知识演示（方案 §11） ===== */

/** 提示阶梯：按档位请求；后端按 level 返回对应内容。 */
export function requestPracticeHint(
  sessionId: string,
  questionId: string,
  level: HintLevel,
): Promise<PracticeHint> {
  return request(
    '/practice-sessions/' + encodeURIComponent(sessionId) + '/answers/' + encodeURIComponent(questionId) + '/hints',
    { method: 'POST', body: json({ level }) },
  )
}

/** 讲一讲（六拍）：返回先修检查 → 定义 → 直观解释 → 例子 → 常见误解 → 自测。 */
export function createTeachingSession(
  projectId: string,
  input: { knowledgePointId?: string } = {},
): Promise<TeachingSession> {
  return request('/practice-projects/' + encodeURIComponent(projectId) + '/teaching-sessions', {
    method: 'POST',
    body: json(input),
  })
}

/** 「练三题」：把讲解落成 3 道待复核题目。 */
export function createTeachingQuestions(
  projectId: string,
  teachingSessionId: string,
): Promise<{ createdCount: number; questions: TeachingQuestionDraft[] }> {
  return request(
    '/practice-projects/' + encodeURIComponent(projectId) + '/teaching-sessions/' + encodeURIComponent(teachingSessionId) + '/questions',
    { method: 'POST', body: json({}) },
  )
}

/** 研习册总览：这册讲什么、分几部分。 */
export function getProjectOverview(projectId: string): Promise<ProjectOverview> {
  return request('/practice-projects/' + encodeURIComponent(projectId) + '/overview')
}

/** 研习册总结：知识点逐条 / 易错 / 对照表 / 考前清单。 */
export function getProjectSummary(projectId: string): Promise<ProjectSummary> {
  return request('/practice-projects/' + encodeURIComponent(projectId) + '/summary')
}

/** 学习计划 PDF 导出（后端未就绪时前端会给出明确提示）。 */
export function exportStudyPlanPdf(projectId: string): Promise<Blob> {
  return requestBlob(
    '/practice-projects/' + encodeURIComponent(projectId) + '/study-plans/export?format=pdf',
    true,
    'application/pdf',
    '学习计划 PDF',
  )
}

/** 知识演示：全屏静态演示（定义卡 → 公式/表格 → 流程图 → 自测）。 */
export function getKnowledgeDemo(projectId: string, pointId: string): Promise<KnowledgeDemo> {
  return request('/practice-projects/' + encodeURIComponent(projectId) + '/knowledge-demos/' + encodeURIComponent(pointId))
}
