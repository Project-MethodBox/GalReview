import type { Page, Route } from '@playwright/test'

/**
 * T11 E2E 的 API mock 层。
 *
 * 全部请求走 `page.route('** /api/v1/**')` 拦截，返回与
 * frontend/src/lib/api/client.ts 契约一致的成功信封
 * `{ data, meta, traceId }`，因此冒烟不依赖本机起后端。
 *
 * 状态是可变的（create 项目后列表会变、答题后 session 会带上 answers），
 * 以便「创建项目 → 答题 → 看结果」全链路在同一次浏览器会话内连贯通过。
 */

const TRACE_ID = 'e2e-smoke-trace'

export const ids = {
  userId: '11111111-1111-4111-8111-111111111111',
  authSessionId: '22222222-2222-4222-8222-222222222222',
  materialId: '33333333-3333-4333-8333-333333333333',
  existingProjectId: '44444444-4444-4444-8444-444444444444',
  createdProjectId: '55555555-5555-4555-8555-555555555555',
  graphId: '66666666-6666-4666-8666-666666666666',
  buildId: '77777777-7777-4777-8777-777777777777',
  chapterId: '88888888-8888-4888-8888-888888888888',
  pointId: '99999999-9999-4999-8999-999999999999',
  questionId: 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',
  planId: 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb',
  practiceSessionId: 'cccccccc-cccc-4ccc-8ccc-cccccccccccc',
  attemptId: 'dddddddd-dddd-4ddd-8ddd-dddddddddddd',
  uploadedMaterialId: 'abababab-abab-4bab-8bab-abababababab',
  ingestionJobId: 'cdcdcdcd-cdcd-4dcd-8dcd-cdcdcdcdcdcd',
  generationJobId: 'efefefef-efef-4fef-8fef-efefefefefef',
  packageId: 'f1f1f1f1-f1f1-4f1f-8f1f-f1f1f1f1f1f1',
  reviewSessionId: 'f2f2f2f2-f2f2-4f2f-8f2f-f2f2f2f2f2f2',
}

const NOW = '2026-09-30T08:00:00.000Z'
const PROJECT_NAME = 'E2E 冒烟研习册'
const QUESTION_PROMPT = '冒烟测试用题：正确的选项是哪一个？'
const OPTION_A_TEXT = '正确答案选项'
const OPTION_B_TEXT = '干扰选项'

export const fixtures = {
  projectName: PROJECT_NAME,
  questionPrompt: QUESTION_PROMPT,
  optionAText: OPTION_A_TEXT,
  optionBText: OPTION_B_TEXT,
  /** 选项 A 是正确答案 */
  correctOptionId: 'A',
}

function envelope(data: unknown): string {
  return JSON.stringify({ data, meta: {}, traceId: TRACE_ID })
}

function json(data: unknown, status = 200) {
  return { status, contentType: 'application/json', body: envelope(data) }
}

function failure(status: number, code: string, message: string) {
  return {
    status,
    contentType: 'application/json',
    body: JSON.stringify({ data: null, error: { code, message, details: {} }, traceId: TRACE_ID }),
  }
}

function makeMaterial() {
  return {
    materialId: ids.materialId,
    ownerUserId: ids.userId,
    displayName: 'E2E 冒烟资料',
    originalFileName: 'e2e-smoke.md',
    mediaType: 'text/markdown',
    sizeBytes: 256,
    checksum: 'sha256-e2e',
    status: 'READY',
    latestIngestionJobId: null,
    ocrUsed: false,
    createdAt: NOW,
    updatedAt: NOW,
  }
}

function makeProject(projectId: string, withGraph: boolean) {
  return {
    projectId,
    ownerUserId: ids.userId,
    name: projectId === ids.createdProjectId ? 'E2E 新建研习册' : PROJECT_NAME,
    subjectCode: 'CS_DS',
    materialIds: [ids.materialId],
    graphId: withGraph ? ids.graphId : null,
    questionBankId: `qb-${projectId}`,
    status: 'ACTIVE',
    version: 1,
    createdAt: NOW,
    updatedAt: NOW,
  }
}

function makeQuestion(projectId: string) {
  return {
    questionId: ids.questionId,
    projectId,
    questionBankId: `qb-${projectId}`,
    kind: 'SINGLE_CHOICE',
    prompt: QUESTION_PROMPT,
    options: [
      { id: 'A', text: OPTION_A_TEXT },
      { id: 'B', text: OPTION_B_TEXT },
    ],
    correctAnswers: ['A'],
    explanation: '选项 A 与资料原文一致。',
    score: 5,
    difficulty: 2,
    knowledgePointId: ids.pointId,
    sourceReferences: [],
    status: 'READY',
    version: 1,
    createdAt: NOW,
    updatedAt: NOW,
  }
}

function makeSessionQuestion() {
  return {
    questionId: ids.questionId,
    kind: 'SINGLE_CHOICE',
    prompt: QUESTION_PROMPT,
    options: [
      { id: 'A', text: OPTION_A_TEXT },
      { id: 'B', text: OPTION_B_TEXT },
    ],
    score: 5,
    difficulty: 2,
    knowledgePointId: ids.pointId,
  }
}

function makeGraph(studyProjectId: string) {
  return {
    graphId: ids.graphId,
    materialId: ids.materialId,
    studyProjectId,
    version: 1,
    subjectCode: 'CS_DS',
    chapterCount: 1,
    pointCount: 1,
    relationCount: 0,
    status: 'READY',
    textChecksum: 'sha256-e2e-text',
    createdAt: NOW,
  }
}

function makeChapter() {
  return {
    chapterId: ids.chapterId,
    graphId: ids.graphId,
    parentChapterId: null,
    title: '第一章 冒烟章节',
    ordinal: 1,
    depth: 0,
    startOffset: 0,
    endOffset: 128,
    segmentationMode: 'AUTO',
  }
}

function makePoint() {
  return {
    pointId: ids.pointId,
    graphId: ids.graphId,
    chapterId: ids.chapterId,
    conceptKey: 'smoke-point',
    title: '冒烟知识点',
    summary: 'E2E 冒烟用知识点',
    subjectCode: 'CS_DS',
    tags: ['冒烟'],
    confidence: 0.9,
    sourceReferences: [],
    mastery: {
      userId: ids.userId,
      pointId: ids.pointId,
      score: 0.4,
      reason: 'seed',
      repetitions: 0,
      easinessFactor: 2.5,
      intervalDays: 1,
      nextReviewAt: NOW,
      lastReviewedAt: null,
      lapses: 0,
      version: 1,
    },
    createdAt: NOW,
    updatedAt: NOW,
  }
}

function makePlan(reviewPlanId: string, estimatedQuestionCount: number) {
  return {
    schemaVersion: '1.0',
    reviewPlanId,
    type: 'ASSESSMENT',
    status: 'OPEN',
    graphId: ids.graphId,
    graphVersion: 1,
    ownerUserId: ids.userId,
    selectedChapterIds: [ids.chapterId],
    snapshotVersion: 'snap-e2e-1',
    algorithmVersion: 'plan-e2e-v1',
    nodes: [
      {
        pointId: ids.pointId,
        chapterId: ids.chapterId,
        title: '冒烟知识点',
        summary: 'E2E 冒烟用知识点',
        tags: ['冒烟'],
        masteryScore: 0.4,
        role: 'TARGET',
        weight: 1,
        selectionReason: 'e2e',
        dependencyDepth: 0,
        questionTarget: true,
        outsideRequestedChapters: false,
        coversPointIds: [ids.pointId],
        supportsPointIds: [],
      },
    ],
    edges: [],
    rootPointIds: [ids.pointId],
    estimatedQuestionCount,
    estimatedCoverage: 1,
    totalWeight: 1,
    createdAt: NOW,
    expiresAt: '2026-10-01T08:00:00.000Z',
  }
}

/**
 * 最小可用游戏包（严格按 GamePackage 契约）：引导场景 + 一道单选题挑战 + 尾声。
 * 题目挂在 choices 上（每个选项对应一个 choiceId），correct 标在正确选项上。
 */
function makeGamePackage() {
  return {
    packageId: ids.packageId,
    schemaVersion: '1.0',
    generatorVersion: 'generator-e2e',
    reviewPlanId: ids.planId,
    snapshotVersion: 'snap-e2e-1',
    entrySceneId: 'scene-1',
    scenes: [
      {
        sceneId: 'scene-1',
        title: '第一幕',
        dialogue: [{ speakerId: 'chr-1', text: '准备好了吗？我们开始吧。' }],
        choices: [
          { choiceId: 'c-start', questionId: ids.questionId, text: '开始挑战', nextSceneId: 'challenge-1', scoreDelta: 0, knowledgePointId: ids.pointId, answerKind: null, correct: null },
        ],
        knowledgeBindings: [{ knowledgePointId: ids.pointId, questionId: null, purpose: 'EXPLAIN' }],
      },
      {
        sceneId: 'challenge-1',
        title: '挑战',
        dialogue: [{ speakerId: 'chr-1', text: QUESTION_PROMPT }],
        choices: [
          { choiceId: 'c-a', questionId: ids.questionId, text: OPTION_A_TEXT, nextSceneId: 'scene-end', scoreDelta: 5, knowledgePointId: ids.pointId, answerKind: 'CHOICE', correct: true },
          { choiceId: 'c-b', questionId: ids.questionId, text: OPTION_B_TEXT, nextSceneId: 'scene-end', scoreDelta: 0, knowledgePointId: ids.pointId, answerKind: 'CHOICE', correct: false },
        ],
        knowledgeBindings: [{ knowledgePointId: ids.pointId, questionId: ids.questionId, purpose: 'QUESTION' }],
      },
      {
        sceneId: 'scene-end',
        title: '尾声',
        dialogue: [{ speakerId: 'chr-1', text: '这一幕到这里。' }],
        choices: [],
        knowledgeBindings: [{ knowledgePointId: ids.pointId, questionId: ids.questionId, purpose: 'FEEDBACK' }],
      },
    ],
    assets: [],
  }
}

function makeAnswer() {
  return {
    attemptId: ids.attemptId,
    questionId: ids.questionId,
    gradingStatus: 'DECIDED',
    outcome: 'PERFECT',
    correct: true,
    similarity: 0.95,
    quality: 1,
    awardedScore: 5,
    answerJudgeVersion: 'judge-e2e-v1',
    abstainReason: null,
    facets: [],
  }
}

/** 掌握度记录：链路③断言「完成一幕后掌握度被更新」的观测点 */
interface MasteryRecordState {
  pointId: string
  score: number
  repetitions: number
  lastReviewedAt: string | null
  version: number
}

export interface MockState {
  projects: ReturnType<typeof makeProject>[]
  practiceSessionAnswers: ReturnType<typeof makeAnswer>[]
  practiceSessionStatus: 'ACTIVE' | 'COMPLETED'
  /** 图谱归属册：立册链路会校验 studyProjectId === 当前 projectId */
  graphOwnerId: string
  /** 下一次答题是否判错（链路①错题分支） */
  nextAnswerCorrect: boolean
  /** 已上传资料（链路①） */
  uploadedMaterial: ReturnType<typeof makeMaterial> | null
  ingestionJobStatus: 'QUEUED' | 'RUNNING' | 'SUCCEEDED'
  /** 积分余额（链路②）：available < required 时生成被 402 拒绝 */
  creditBalance: { balance: number; available: number; held: number }
  /** 下一次生成请求是否因积分不足被拒 */
  rejectNextGenerationForCredits: boolean
  /** 生成请求累计次数（链路②断言被拒后余额查询/重试行为） */
  generationRequests: number
  /** 掌握度记录（链路③） */
  mastery: MasteryRecordState[]
  /** 已提交的故事结果次数（链路③断言证据回传） */
  reviewResultSubmissions: number
  /** 最后一次结果提交携带的作答证据（链路③断言内容） */
  lastSubmittedAnswers: Array<{ questionId: string; correct: boolean; knowledgePointId: string }>
  reviewCurrentSceneId: string | null
  reviewProgressVersion: number
}

function newPracticeSession(state: MockState) {
  state.practiceSessionAnswers = []
  state.practiceSessionStatus = 'ACTIVE'
  return {
    sessionId: ids.practiceSessionId,
    projectId: state.projects[state.projects.length - 1]?.projectId ?? ids.existingProjectId,
    mode: 'SMART_REVIEW',
    questions: [makeSessionQuestion()],
    answers: [],
    durationSeconds: null,
    status: 'ACTIVE' as const,
    createdAt: NOW,
    completedAt: null,
  }
}

function practiceSessionPayload(state: MockState) {
  return {
    sessionId: ids.practiceSessionId,
    projectId: state.projects[state.projects.length - 1]?.projectId ?? ids.existingProjectId,
    mode: 'SMART_REVIEW',
    questions: [makeSessionQuestion()],
    answers: state.practiceSessionAnswers,
    durationSeconds: state.practiceSessionStatus === 'COMPLETED' ? 30 : null,
    status: state.practiceSessionStatus,
    createdAt: NOW,
    completedAt: state.practiceSessionStatus === 'COMPLETED' ? NOW : null,
  }
}

/**
 * 在 page 上安装全部 API mock。
 * `withExistingProject=true` 时列表预置一份带图谱的研习册（进入旧册路径）；
 * 创建项目路径对两种预置都兼容。
 */
export interface InstallApiMocksOptions {
  withExistingProject?: boolean
  /** 预置一份可用的积分余额（默认充足） */
  creditBalance?: { balance: number; available: number; held: number }
}

/**
 * 在 page 上安装全部 API mock，并返回可观测的 mock 状态（供用例断言「后端收到了什么」）。
 */
export async function installApiMocks(page: Page, options: InstallApiMocksOptions = {}): Promise<MockState> {
  const withExistingProject = options.withExistingProject ?? true
  const state: MockState = {
    projects: withExistingProject ? [makeProject(ids.existingProjectId, true)] : [],
    practiceSessionAnswers: [],
    practiceSessionStatus: 'ACTIVE',
    // 既有册预置时图谱归属既有册；立册链路会改写为新建册
    graphOwnerId: ids.existingProjectId,
    nextAnswerCorrect: true,
    uploadedMaterial: null,
    ingestionJobStatus: 'QUEUED',
    creditBalance: options.creditBalance ?? { balance: 1, available: 1, held: 0 },
    rejectNextGenerationForCredits: false,
    generationRequests: 0,
    mastery: [{ pointId: ids.pointId, score: 0.4, repetitions: 0, lastReviewedAt: null, version: 1 }],
    reviewResultSubmissions: 0,
    lastSubmittedAnswers: [],
    reviewCurrentSceneId: 'scene-1',
    reviewProgressVersion: 0,
  }

  await page.route('**/api/v1/**', async (route: Route) => {
    const url = new URL(route.request().url())
    const method = route.request().method()
    const path = url.pathname.replace(/^\/api\/v1/, '')

    // ---- auth ----
    if (method === 'POST' && path === '/auth/sessions') {
      return route.fulfill(json({
        session: {
          sessionId: ids.authSessionId,
          userId: ids.userId,
          status: 'ACTIVE',
          createdAt: NOW,
          expiresAt: '2026-10-01T08:00:00.000Z',
        },
        tokens: {
          accessToken: 'e2e-access-token',
          refreshToken: 'e2e-refresh-token',
          tokenType: 'Bearer',
          expiresInSeconds: 3600,
        },
      }))
    }
    if (method === 'GET' && path === `/auth/sessions/${ids.authSessionId}`) {
      return route.fulfill(json({
        sessionId: ids.authSessionId,
        userId: ids.userId,
        status: 'ACTIVE',
        createdAt: NOW,
        expiresAt: '2026-10-01T08:00:00.000Z',
      }))
    }
    if (method === 'POST' && path === '/auth/tokens') {
      return route.fulfill(json({
        accessToken: 'e2e-access-token-2',
        refreshToken: 'e2e-refresh-token-2',
        tokenType: 'Bearer',
        expiresInSeconds: 3600,
      }))
    }
    if (method === 'DELETE' && path.startsWith('/auth/sessions/')) {
      return route.fulfill({ status: 204, body: '' })
    }

    // ---- users ----
    if (method === 'GET' && path === '/users/me') {
      return route.fulfill(json({
        userId: ids.userId,
        displayName: 'E2E 学习者',
        avatarUrl: null,
        locale: 'zh-CN',
        preferredSubjectCodes: ['CS_DS'],
        createdAt: NOW,
        updatedAt: NOW,
      }))
    }

    // ---- materials ----
    if (method === 'GET' && path === '/materials') {
      const items = state.uploadedMaterial ? [state.uploadedMaterial, makeMaterial()] : [makeMaterial()]
      return route.fulfill(json({ items, nextCursor: null }))
    }

    // ---- practice-projects ----
    if (method === 'GET' && path === '/practice-projects') {
      return route.fulfill(json({ items: state.projects, nextCursor: null }))
    }
    if (method === 'POST' && path === '/practice-projects') {
      const created = makeProject(ids.createdProjectId, false)
      created.name = 'E2E 新建研习册'
      state.projects.push(created)
      return route.fulfill(json(created))
    }
    const projectMatch = path.match(/^\/practice-projects\/([^/]+)$/)
    if (projectMatch) {
      const projectId = projectMatch[1]
      const project = state.projects.find((item) => item.projectId === projectId)
        ?? makeProject(projectId, true)
      if (method === 'GET') {
        return route.fulfill(json({
          project,
          questionCounts: { SINGLE_CHOICE: 1 },
          readyQuestionCount: 1,
        }))
      }
      if (method === 'PATCH') {
        const body = route.request().postDataJSON() as { graphId?: string } | null
        if (body?.graphId) project.graphId = body.graphId
        project.version += 1
        return route.fulfill(json(project))
      }
    }

    // ---- questions ----
    const questionsMatch = path.match(/^\/practice-projects\/([^/]+)\/questions$/)
    if (method === 'GET' && questionsMatch) {
      return route.fulfill(json({ items: [makeQuestion(questionsMatch[1])], nextCursor: null }))
    }

    // ---- question generation（立册自动成题）----
    const generationMatch = path.match(/^\/practice-projects\/([^/]+)\/question-generations$/)
    if (method === 'POST' && generationMatch) {
      return route.fulfill(json({
        jobId: 'eeeeeeee-eeee-4eee-8eee-eeeeeeeeeeee',
        projectId: generationMatch[1],
        kind: 'QUESTION_GENERATION',
        status: 'SUCCEEDED',
        progress: 100,
        createdCount: 1,
        diagnostics: [],
      }))
    }

    // ---- knowledge graph builds ----
    if (method === 'POST' && path === '/knowledge-graph-builds') {
      const body = route.request().postDataJSON() as { studyProjectId?: string } | null
      // 识网归属发起构图的研习册，供 create/ensureGraphScope 的归属校验通过
      if (body?.studyProjectId) state.graphOwnerId = body.studyProjectId
      return route.fulfill(json({
        buildId: ids.buildId,
        materialId: ids.materialId,
        studyProjectId: state.graphOwnerId,
        status: 'SUCCEEDED',
        progress: 100,
        graphId: ids.graphId,
        sourceTextChecksum: 'sha256-e2e-text',
        segmentationMode: 'AUTO',
        segmenterVersion: 'e2e',
        extractorVersion: 'knowledge-extractor-v3',
        error: null,
        createdAt: NOW,
        updatedAt: NOW,
      }))
    }
    if (method === 'GET' && path === `/knowledge-graph-builds/${ids.buildId}`) {
      return route.fulfill(json({
        buildId: ids.buildId,
        materialId: ids.materialId,
        studyProjectId: state.graphOwnerId,
        status: 'SUCCEEDED',
        progress: 100,
        graphId: ids.graphId,
        sourceTextChecksum: 'sha256-e2e-text',
        segmentationMode: 'AUTO',
        segmenterVersion: 'e2e',
        extractorVersion: 'knowledge-extractor-v3',
        error: null,
        createdAt: NOW,
        updatedAt: NOW,
      }))
    }

    // ---- knowledge graphs ----
    if (method === 'GET' && path === `/knowledge-graphs/${ids.graphId}`) {
      return route.fulfill(json(makeGraph(state.graphOwnerId)))
    }
    if (method === 'GET' && path === `/knowledge-graphs/${ids.graphId}/chapters`) {
      return route.fulfill(json([makeChapter()]))
    }
    if (method === 'GET' && path === `/knowledge-graphs/${ids.graphId}/points`) {
      return route.fulfill(json({ items: [makePoint()], nextCursor: null }))
    }

    // ---- plans ----
    if (method === 'POST' && path === '/assessment-plans') {
      return route.fulfill(json(makePlan(ids.planId, 1)))
    }
    if (method === 'POST' && path === '/learning-plans') {
      return route.fulfill(json(makePlan(ids.planId, 1)))
    }

    // ---- auth: 注册（链路①起点）----
    if (method === 'POST' && path === '/auth/registrations') {
      return route.fulfill(json({
        session: {
          sessionId: ids.authSessionId,
          userId: ids.userId,
          status: 'ACTIVE',
          createdAt: NOW,
          expiresAt: '2026-10-01T08:00:00.000Z',
        },
        tokens: {
          accessToken: 'e2e-access-token',
          refreshToken: 'e2e-refresh-token',
          tokenType: 'Bearer',
          expiresInSeconds: 3600,
        },
      }), 201)
    }

    // ---- materials: 上传 → ingestion 轮询（链路①）----
    if (method === 'POST' && path === '/materials') {
      const uploaded = { ...makeMaterial(), materialId: ids.uploadedMaterialId, displayName: 'E2E 上传讲义', status: 'PROCESSING', latestIngestionJobId: ids.ingestionJobId }
      state.uploadedMaterial = uploaded
      state.ingestionJobStatus = 'QUEUED'
      return route.fulfill(json(uploaded), 201)
    }
    if (method === 'GET' && path === `/ingestion-jobs/${ids.ingestionJobId}`) {
      // 每次轮询前进一步：QUEUED → RUNNING → SUCCEEDED（模拟「等待成题」）
      const next = state.ingestionJobStatus === 'QUEUED' ? 'RUNNING' : 'SUCCEEDED'
      state.ingestionJobStatus = next
      if (next === 'SUCCEEDED' && state.uploadedMaterial) {
        // 成题完成：资料回到 READY，出现在资料列表中，立册时可选为主资料
        state.uploadedMaterial = { ...state.uploadedMaterial, status: 'READY' }
      }
      return route.fulfill(json({
        jobId: ids.ingestionJobId,
        materialId: ids.uploadedMaterialId,
        status: next,
        progress: next === 'QUEUED' ? 0 : next === 'RUNNING' ? 40 : 100,
        parserVersion: 'parser-e2e',
        error: null,
        createdAt: NOW,
        updatedAt: NOW,
      }))
    }

    // ---- credits: 余额查询（链路②：被拒后余额不变）----
    if (method === 'GET' && path === '/credits/balance') {
      return route.fulfill(json({
        userId: ids.userId,
        balance: state.creditBalance.balance,
        available: state.creditBalance.available,
        held: state.creditBalance.held,
        updatedAt: NOW,
      }))
    }

    // ---- mastery: 掌握度记录（链路③观测点）----
    if (method === 'GET' && path.startsWith('/mastery-records')) {
      return route.fulfill(json({
        items: state.mastery.map((item) => ({
          userId: ids.userId,
          pointId: item.pointId,
          score: item.score,
          reason: item.lastReviewedAt ? 'review' : 'seed',
          repetitions: item.repetitions,
          easinessFactor: 2.5,
          intervalDays: 1,
          nextReviewAt: NOW,
          lastReviewedAt: item.lastReviewedAt,
          lapses: 0,
          version: item.version,
        })),
        nextCursor: null,
      }))
    }

    // ---- practice sessions ----
    if (method === 'POST' && path === '/practice-sessions') {
      return route.fulfill(json(newPracticeSession(state)))
    }
    if (method === 'GET' && path === `/practice-sessions/${ids.practiceSessionId}`) {
      return route.fulfill(json(practiceSessionPayload(state)))
    }
    const answerMatch = path.match(/^\/practice-sessions\/([^/]+)\/answers\/([^/]+)$/)
    if (method === 'PUT' && answerMatch) {
      const answer = makeAnswer()
      // 错答分支：判为错误但已形成判定，系统据此安排后续温习（错题进入复习队列）
      if (!state.nextAnswerCorrect) {
        answer.outcome = 'INCORRECT'
        answer.correct = false
        answer.similarity = 0.2
        answer.quality = 0
        answer.awardedScore = 0
      }
      state.nextAnswerCorrect = true
      state.practiceSessionAnswers = [answer]
      return route.fulfill(json(answer))
    }
    if (method === 'POST' && path === `/practice-sessions/${ids.practiceSessionId}/completion`) {
      if (state.practiceSessionAnswers.length === 0) {
        state.practiceSessionAnswers = [makeAnswer()]
      }
      state.practiceSessionStatus = 'COMPLETED'
      return route.fulfill(json({
        session: practiceSessionPayload(state),
        evidence: { recorded: state.practiceSessionAnswers.length },
      }))
    }

    // ---- review plans: 故事页读取不可变计划快照（链路②③）----
    const reviewPlanMatch = path.match(/^\/review-plans\/([^/]+)$/)
    if (method === 'GET' && reviewPlanMatch) {
      return route.fulfill(json(makePlan(reviewPlanMatch[1], 6)))
    }

    // ---- game generations（链路②③）----
    if (method === 'GET' && path === '/game-generations/estimate') {
      // P3-4.2 预估算：与 POST /game-generations 的实际预授权同源（0.5 credits）
      return route.fulfill(json({
        reviewPlanId: ids.planId,
        snapshotVersion: 'snap-e2e-1',
        maximumTokenUnits: 50_000,
        unitsPerCredit: 100_000,
        narrativeEnabled: true,
        billing: 'MAXIMUM_RESERVATION',
      }))
    }
    if (method === 'POST' && path === '/game-generations') {
      state.generationRequests += 1
      if (state.rejectNextGenerationForCredits) {
        // 402：后端在预授权阶段拒绝，未扣除任何额度
        return route.fulfill({
          ...failure(402, 'CREDITS_INSUFFICIENT', 'credits 不足，需要先兑换 credits。'),
          body: JSON.stringify({
            data: null,
            error: {
              code: 'CREDITS_INSUFFICIENT',
              message: 'credits 不足，需要先兑换 credits。',
              details: { balance: state.creditBalance.available, required: 0.5, purchaseUrl: 'https://shop.example.com/credits' },
            },
            traceId: TRACE_ID,
          }),
        })
      }
      return route.fulfill(json({
        generationId: ids.generationJobId,
        status: 'SUCCEEDED',
        progress: 100,
        packageId: ids.packageId,
        generatorVersion: 'generator-e2e',
        error: null,
        createdAt: NOW,
        updatedAt: NOW,
      }), 202)
    }
    if (method === 'GET' && path === `/game-generations/${ids.generationJobId}`) {
      return route.fulfill(json({
        generationId: ids.generationJobId,
        status: 'SUCCEEDED',
        progress: 100,
        packageId: ids.packageId,
        generatorVersion: 'generator-e2e',
        error: null,
        createdAt: NOW,
        updatedAt: NOW,
      }))
    }

    // ---- game packages（链路③）----
    if (method === 'GET' && path === `/game-packages/${ids.packageId}`) {
      return route.fulfill(json({
        packageId: ids.packageId,
        schemaVersion: '1.0',
        generatorVersion: 'generator-e2e',
        reviewPlanId: ids.planId,
        snapshotVersion: 'snap-e2e-1',
        entrySceneId: 'scene-1',
        sceneCount: 2,
        checksum: 'sha256-e2e-package',
        contentUrl: `/api/v1/game-packages/${ids.packageId}/content`,
        ownerUserId: ids.userId,
        createdAt: NOW,
      }))
    }
    if (method === 'GET' && path === `/game-packages/${ids.packageId}/content`) {
      // 原样 JSON（非信封）：与 requestRawJson 的契约一致
      return route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify(makeGamePackage()),
      })
    }

    // ---- render runtime: 无 WASM 时走 shell 降级，不依赖运行时 ----
    if (method === 'GET' && path === '/render-runtime/manifest') {
      return route.fulfill(json({
        wasmVersion: 'e2e-shell',
        supportedSchemaVersions: ['1.0'],
        // 桩运行时（e2e/runtimeStub.ts）不请求这些地址，但会校验其为合法 URL
        wasmUrl: '/api/v1/render-runtime/runtime.wasm',
        jsAdapterUrl: '/api/v1/render-runtime/adapter.js',
        checksum: 'sha256-e2e',
        runtimeMode: 'FULL',
        // 服务端会话模式：进度/事件/结果都回传 RenderService——掌握度只能经这条路写入
        reviewSessionsAvailable: true,
        wasmAbiComplete: false,
      }))
    }

    // ---- review sessions: 创建 / 进度 / 结果（链路③）----
    if (method === 'POST' && path === '/review-sessions') {
      return route.fulfill(json({
        sessionId: ids.reviewSessionId,
        userId: ids.userId,
        packageId: ids.packageId,
        reviewPlanId: ids.planId,
        snapshotVersion: 'snap-e2e-1',
        status: 'CREATED',
        currentSceneId: 'scene-1',
        progressVersion: 0,
        startedAt: null,
        completedAt: null,
      }), 201)
    }
    if (method === 'GET' && path === `/review-sessions/${ids.reviewSessionId}`) {
      return route.fulfill(json({
        sessionId: ids.reviewSessionId,
        userId: ids.userId,
        packageId: ids.packageId,
        reviewPlanId: ids.planId,
        snapshotVersion: 'snap-e2e-1',
        status: 'RUNNING',
        currentSceneId: state.reviewCurrentSceneId,
        progressVersion: state.reviewProgressVersion,
        startedAt: NOW,
        completedAt: null,
      }))
    }
    if (method === 'PUT' && path === `/review-sessions/${ids.reviewSessionId}/progress`) {
      const body = route.request().postDataJSON() as { expectedVersion: number; currentSceneId: string; visitedSceneIds: string[] }
      // 乐观并发：版本不匹配返回 409，与真实 RenderService 语义一致
      if (body.expectedVersion !== state.reviewProgressVersion) {
        return route.fulfill(failure(409, 'STATE_CONFLICT', '进度版本已变化，请刷新后重试。'))
      }
      state.reviewProgressVersion += 1
      state.reviewCurrentSceneId = body.currentSceneId
      return route.fulfill(json({
        sessionId: ids.reviewSessionId,
        version: state.reviewProgressVersion,
        currentSceneId: body.currentSceneId,
        visitedSceneIds: body.visitedSceneIds,
        runtimeState: body.runtimeState ?? {},
      }))
    }
    if (method === 'POST' && path === `/review-sessions/${ids.reviewSessionId}/events`) {
      const body = route.request().postDataJSON() as { events: unknown[] }
      return route.fulfill(json({ accepted: body.events.length, duplicates: 0 }))
    }
    if (method === 'PUT' && path === `/review-sessions/${ids.reviewSessionId}/result`) {
      // 完成一幕：证据回传 → KnowledgeService 更新掌握度
      const body = route.request().postDataJSON() as { answerResults?: Array<{ questionId: string; correct: boolean; knowledgePointId: string }>; idempotencyKey?: string }
      state.reviewResultSubmissions += 1
      state.lastSubmittedAnswers = (body.answerResults ?? []).map((item) => ({
        questionId: item.questionId,
        correct: item.correct,
        knowledgePointId: item.knowledgePointId,
      }))
      state.mastery = state.mastery.map((item) => ({
        ...item,
        score: Math.min(1, item.score + 0.3),
        repetitions: item.repetitions + 1,
        lastReviewedAt: NOW,
        version: item.version + 1,
      }))
      return route.fulfill(json({
        resultId: 'f3f3f3f3-f3f3-4f3f-8f3f-f3f3f3f3f3f3',
        sessionId: ids.reviewSessionId,
        status: 'ACCEPTED',
        submittedAt: NOW,
      }))
    }

    // ---- 兜底：未覆盖的 /api/v1 请求显式失败，避免静默 404 让冒烟假绿 ----
    return route.fulfill(failure(404, 'NOT_FOUND', `E2E mock 未覆盖: ${method} ${path}`))
  })

  return state
}
