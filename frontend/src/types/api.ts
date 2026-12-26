export type Uuid = string
export type DateTime = string
export type JobStatus = 'QUEUED' | 'RUNNING' | 'SUCCEEDED' | 'FAILED'

export interface ApiSuccess<T> {
  data: T
  meta: Record<string, unknown>
  traceId: string
}

export interface ApiErrorDetail {
  code: string
  message: string
  details: Record<string, unknown>
}

export interface ApiFailure {
  data: null
  error: ApiErrorDetail
  traceId: string
}

export interface AuthSession {
  sessionId: Uuid
  userId: Uuid
  status: 'ACTIVE' | 'REVOKED' | 'EXPIRED'
  createdAt: DateTime
  expiresAt: DateTime
}

export interface TokenPair {
  accessToken: string
  refreshToken: string
  tokenType: 'Bearer'
  expiresInSeconds: number
}

export interface AuthSessionResponse {
  session: AuthSession
  tokens: TokenPair
}

export interface UserProfile {
  userId: Uuid
  displayName: string
  avatarUrl: string | null
  locale: string
  preferredSubjectCodes: string[]
  createdAt: DateTime
  updatedAt: DateTime
}

export type ContentDifficulty = 'BASIC' | 'STANDARD' | 'ADVANCED'

export interface UserPreferencesInput {
  dailyGoalMinutes: number
  contentDifficulty: ContentDifficulty
  reducedMotion: boolean
}

export interface UserPreferences extends UserPreferencesInput {
  updatedAt: DateTime
}

export type MaterialStatus = 'UPLOADED' | 'PROCESSING' | 'READY' | 'FAILED' | 'DELETED'

export interface Material {
  materialId: Uuid
  ownerUserId: Uuid
  displayName: string
  originalFileName: string
  mediaType: string
  sizeBytes: number
  checksum: string
  status: MaterialStatus
  latestIngestionJobId: Uuid | null
  ocrUsed: boolean
  createdAt: DateTime
  updatedAt: DateTime
}

export interface MaterialPage {
  items: Material[]
  nextCursor: string | null
}

export interface TextSourceSpan {
  startOffset: number
  endOffset: number
  pageNumber: number | null
  paragraphIndex: number | null
  sourceLabel: string | null
}

export interface TextDocumentBlock {
  kind: string
  level: number | null
  text: string
  source: TextSourceSpan
}

export interface ExtractedTextDocument {
  materialId: Uuid
  ownerUserId: Uuid
  status: string
  text: string
  encoding: string
  normalization: string
  lineEnding: string
  textChecksum: string
  textLength: number
  parserVersion: string
  sourceMapVersion: string
  sourceMap: TextSourceSpan[]
  blocks: TextDocumentBlock[]
  createdAt: DateTime
  updatedAt: DateTime
}

export interface IngestionJob {
  jobId: Uuid
  materialId: Uuid
  status: JobStatus
  progress: number
  parserVersion: string
  error: ApiErrorDetail | null
  createdAt: DateTime
  updatedAt: DateTime
  enableOcr: boolean
  ocrMode: 'quick' | 'standard'
  ocrUsed: boolean
  ocrProgress?: {
    status: string
    currentPage: number
    totalPages: number
    phase: string
  }
}

export type ChapterSegmentationMode = 'AUTO' | 'HEADING_RULES' | 'MARKDOWN' | 'DELIMITER' | 'FIXED_WINDOW'

export interface GraphBuildJob {
  buildId: Uuid
  materialId: Uuid
  studyProjectId: Uuid | null
  status: JobStatus
  progress: number
  graphId: Uuid | null
  sourceTextChecksum: string | null
  segmentationMode: ChapterSegmentationMode
  segmenterVersion: string
  extractorVersion: string
  error: ApiErrorDetail | null
  createdAt: DateTime
  updatedAt: DateTime
}

export interface KnowledgeGraphSummary {
  graphId: Uuid
  materialId: Uuid
  studyProjectId: Uuid | null
  version: number
  subjectCode: string
  chapterCount: number
  pointCount: number
  relationCount: number
  status: 'DRAFT' | 'READY' | 'SUPERSEDED'
  textChecksum: string
  createdAt: DateTime
}

export interface KnowledgeGraphPage {
  items: KnowledgeGraphSummary[]
  nextCursor: string | null
}

export interface Chapter {
  chapterId: Uuid
  graphId: Uuid
  parentChapterId: Uuid | null
  title: string
  ordinal: number
  depth: number
  startOffset: number
  endOffset: number
  segmentationMode: ChapterSegmentationMode
}

export interface MasteryRecord {
  userId: Uuid
  pointId: Uuid
  score: number
  reason: string
  repetitions: number
  easinessFactor: number
  intervalDays: number
  nextReviewAt: DateTime
  lastReviewedAt: DateTime | null
  lapses: number
  version: number
}

export interface KnowledgePoint {
  pointId: Uuid
  graphId: Uuid
  chapterId: Uuid
  conceptKey: string
  title: string
  summary: string
  subjectCode: string
  tags: string[]
  confidence: number
  sourceReferences: Array<{
    materialId: Uuid
    startOffset: number
    endOffset: number
    location: string
    quote: string | null
  }>
  mastery: MasteryRecord
  createdAt: DateTime
  updatedAt: DateTime
}

export interface KnowledgePointPage {
  items: KnowledgePoint[]
  nextCursor: string | null
}

export type RelationType = 'PREREQUISITE' | 'RELATED' | 'CONTRASTS'

export interface KnowledgeRelation {
  relationId: Uuid
  graphId: Uuid
  fromPointId: Uuid
  toPointId: Uuid
  type: RelationType
  confidence: number
  rationale: string
}

export interface KnowledgeRelationPage {
  items: KnowledgeRelation[]
  nextCursor: string | null
}

export interface MasteryRecordPage {
  items: MasteryRecord[]
  nextCursor: string | null
}

export type ReviewPlanType = 'ASSESSMENT' | 'LEARNING'

export interface PlanNode {
  pointId: Uuid
  chapterId: Uuid
  title: string
  summary: string
  tags: string[]
  masteryScore: number
  role: 'TARGET' | 'PREREQUISITE' | 'CONTEXT'
  weight: number
  selectionReason: string
  dependencyDepth: number
  questionTarget: boolean
  outsideRequestedChapters: boolean
  coversPointIds: Uuid[]
  supportsPointIds: Uuid[]
  /** 四档评分预览间隔（天）；仅问题目标节点有值（方案 §6 / §14）。 */
  previewIntervals?: ReviewPreviewIntervals | null
}

export interface PlanEdge {
  fromPointId: Uuid
  toPointId: Uuid
  type: RelationType
  confidence: number
  influenceWeight: number
}

export interface PlanGraph {
  schemaVersion: '1.0'
  reviewPlanId: Uuid
  type: ReviewPlanType
  status: 'OPEN' | 'COMPLETED' | 'EXPIRED'
  graphId: Uuid
  graphVersion: number
  ownerUserId: Uuid
  selectedChapterIds: Uuid[]
  snapshotVersion: string
  algorithmVersion: string
  nodes: PlanNode[]
  edges: PlanEdge[]
  rootPointIds: Uuid[]
  estimatedQuestionCount: number
  estimatedCoverage: number
  totalWeight: number
  createdAt: DateTime
  expiresAt: DateTime
  /** 本计划使用的调度器与目标保留率（方案 §6.1）。 */
  scheduler?: SchedulerKind
  desiredRetention?: number
}

export type GameStyle = 'CAMPUS' | 'FANTASY' | 'SCIENCE'
export type Difficulty = 'BASIC' | 'STANDARD' | 'ADVANCED'

export interface GameGenerationJob {
  generationId: Uuid
  status: JobStatus
  progress: number
  packageId: Uuid | null
  generatorVersion: string
  error: ApiErrorDetail | null
  createdAt: DateTime
  updatedAt: DateTime
}

export interface AdminUser {
  id: Uuid
  email: string
  displayName: string
  isActive: boolean
  credits: number
}

export interface CreditBalance {
  userId: Uuid
  balance: number
  available: number
  held: number
  updatedAt: DateTime
}

export interface AdminCreditCode {
  codeId: Uuid
  code: string
  credits: number
  status: 'ACTIVE' | 'REDEEMED' | 'REVOKED' | 'EXPIRED'
  redeemedBy: Uuid | null
  redeemedAt: DateTime | null
  expiresAt: DateTime | null
  createdAt: DateTime
}

export interface CreateCreditCodeBatchInput {
  count: number
  creditsPerCode: number
  expiresAt?: DateTime
}

export interface GamePackageManifest {
  packageId: Uuid
  schemaVersion: string
  generatorVersion: string
  reviewPlanId: Uuid
  snapshotVersion: string
  entrySceneId: string
  sceneCount: number
  checksum: string
  contentUrl: string
  createdAt: DateTime
}

export type AnswerKind = 'CHOICE' | 'FILL_BLANK' | 'TRUE_FALSE' | 'SHORT_ANSWER' | 'OTHER'

export interface GameChoice {
  choiceId: string
  questionId: Uuid
  text: string
  nextSceneId: string | null
  scoreDelta: number
  knowledgePointId: Uuid
  answerKind?: AnswerKind | null
  correct?: boolean | null
}

export interface GameScene {
  sceneId: string
  title?: string
  dialogue: Array<{ speakerId: string; text: string; emotion?: string }>
  choices: GameChoice[]
  knowledgeBindings: Array<{
    knowledgePointId: Uuid
    questionId: Uuid | null
    purpose: 'EXPLAIN' | 'QUESTION' | 'FEEDBACK'
  }>
}

export interface GamePackage {
  schemaVersion: '1.0'
  packageId: Uuid
  generatorVersion: string
  reviewPlanId: Uuid
  snapshotVersion: string
  entrySceneId: string
  scenes: GameScene[]
  assets: Array<{ assetId: string; type: 'BACKGROUND' | 'CHARACTER' | 'AUDIO' | 'OTHER'; uri: string }>
}

/** 生成前预估算（GET /game-generations/estimate）：与实际预授权同源的最大额度。 */
export interface GenerationEstimate {
  reviewPlanId: Uuid
  snapshotVersion: string
  maximumTokenUnits: number
  unitsPerCredit: number
  narrativeEnabled: boolean
  billing: 'MAXIMUM_RESERVATION'
}

export interface RuntimeManifest {
  wasmVersion: string
  supportedSchemaVersions: string[]
  wasmUrl: string
  jsAdapterUrl: string
  checksum: string
  runtimeMode?: 'SHELL' | 'FULL'
  reviewSessionsAvailable?: boolean
  wasmAbiComplete?: boolean
}

export interface ReviewSession {
  sessionId: Uuid
  userId: Uuid
  packageId: Uuid
  reviewPlanId: Uuid
  snapshotVersion: string
  status: 'CREATED' | 'RUNNING' | 'COMPLETED' | 'ABANDONED'
  currentSceneId: string | null
  progressVersion: number
  startedAt: DateTime | null
  completedAt: DateTime | null
}

export interface ProgressSnapshot {
  sessionId: Uuid
  version: number
  currentSceneId: string
  visitedSceneIds: string[]
  runtimeState: Record<string, unknown>
  savedAt: DateTime
}

export interface AnswerResult {
  attemptId: Uuid
  questionId: Uuid
  knowledgePointId: Uuid
  answerKind: AnswerKind
  choiceId: string | null
  correct: boolean
  quality: number
  scoreDelta: number
  responseTimeMs: number
  hintsUsed: number
  attemptNumber: number
  occurredAt: DateTime
}

export interface ReviewResult {
  resultId: Uuid
  sessionId: Uuid
  status: 'ACCEPTED' | 'DUPLICATE'
  submittedAt: DateTime
}

export interface WasmAdapter {
  readonly engine?: 'wasm' | 'js'
  readonly runtimeVersion?: string
  readonly abiVersion?: number
  initialize(config: Record<string, unknown>): Promise<void>
  loadPackage(gamePackage: GamePackage): { valid: boolean; errors: Array<{ path: string; code: string; message: string }> }
  startSession(bootstrap: Record<string, unknown>): void
  dispatchInput(input: Record<string, unknown>): Array<Record<string, unknown>>
  renderFrame(deltaMs: number): void
  serializeState(): Record<string, unknown>
  lastError?(): { code: string; message: string; details: Record<string, unknown> }
  dispose(): void
}

export type PracticeQuestionKind = 'SINGLE_CHOICE' | 'FILL_BLANK' | 'TRUE_FALSE' | 'TERM_DEFINITION' | 'ESSAY' | 'CLOZE'
export interface StudyProject {
  projectId: Uuid
  ownerUserId: Uuid
  name: string
  subjectCode: string | null
  materialIds: Uuid[]
  graphId: Uuid | null
  questionBankId: Uuid
  status: 'ACTIVE' | 'ARCHIVED'
  version: number
  createdAt: DateTime
  updatedAt: DateTime
}
export interface PracticeProjectDetails {
  project: StudyProject
  questionCounts: Partial<Record<PracticeQuestionKind, number>>
  readyQuestionCount: number
}
export interface PracticeQuestionOption { id: string; text: string }
export interface PracticeQuestion {
  questionId: Uuid
  projectId: Uuid
  questionBankId: Uuid
  kind: PracticeQuestionKind
  prompt: string
  options: PracticeQuestionOption[]
  correctAnswers: string[]
  explanation: string | null
  score: number
  difficulty: number
  knowledgePointId: Uuid | null
  sourceReferences: Array<{ materialId: Uuid; startOffset: number; endOffset: number; sourceMapVersion: string; excerptChecksum: string }>
  status: 'DRAFT' | 'READY' | 'DELETED'
  version: number
  createdAt: DateTime
  updatedAt: DateTime
}
export interface PracticeSessionQuestion {
  questionId: Uuid
  kind: PracticeQuestionKind
  prompt: string
  options: PracticeQuestionOption[]
  score: number
  difficulty: number
  knowledgePointId: Uuid | null
}
export interface PracticeAnswer {
  attemptId: Uuid
  questionId: Uuid
  gradingStatus: 'DECIDED' | 'ABSTAINED'
  outcome: 'PERFECT' | 'CORRECT' | 'PARTIAL' | 'WRONG_RELATED' | 'NO_RECALL' | 'ABSTAINED'
  correct: boolean | null
  similarity: number | null
  quality: number | null
  awardedScore: number | null
  answerJudgeVersion: string
  abstainReason: string | null
  facets: Array<{
    claim: string
    verdict: 'ENTAILED' | 'OMITTED' | 'CONTRADICTED' | 'INDETERMINATE'
    entailmentProbability: number
    neutralProbability: number
    contradictionProbability: number
  }>
  /** 字符级比对结果（方案 §7.2）；后端未就绪时为空，前端不显示 diff。 */
  diff?: AnswerDiff | null
  /** 挖空题与填空题的正确答案（仅作答后返回，用于回显原文）。 */
  correctAnswers?: string[] | null
}
export interface PracticeSession {
  sessionId: Uuid
  projectId: Uuid
  mode: 'RANDOM' | 'SMART_REVIEW' | 'EXAM'
  questions: PracticeSessionQuestion[]
  answers: PracticeAnswer[]
  durationSeconds: number | null
  status: 'CREATED' | 'ACTIVE' | 'COMPLETED' | 'ABANDONED'
  createdAt: DateTime
  completedAt: DateTime | null
}
export interface ExamPaper {
  examPaperId: Uuid
  projectId: Uuid
  title: string
  questionIds: Uuid[]
  durationSeconds: number
  seed: number
  totalScore: number
  createdAt: DateTime
}
export interface PracticeJobDiagnostic { materialId: Uuid | null; code: string; message: string; retryable: boolean }
export interface PracticeJob {
  jobId: Uuid
  projectId: Uuid
  kind: 'QUESTION_GENERATION' | 'EXAM_IMPORT'
  status: 'QUEUED' | 'RUNNING' | 'SUCCEEDED' | 'PARTIALLY_SUCCEEDED' | 'FAILED'
  progress: number
  createdCount: number
  diagnostics: PracticeJobDiagnostic[]
}
export interface QuestionHelp {
  questionId: Uuid
  matches: Array<{ knowledgePointId: Uuid | null; title: string; excerpt: string; similarity: number }>
  generatedExplanation: string | null
  grounded: boolean
  generatorVersion: string | null
}
export interface SharedPracticePackage {
  packageId: Uuid
  ownerUserId: Uuid
  sourceProjectId: Uuid
  version: string
  title: string
  subjectCode: string | null
  visibility: 'PRIVATE' | 'UNLISTED' | 'PUBLIC'
  sizeBytes: number
  downloadCount: number
  createdAt: DateTime
}

/* ===== 复习调度、连续性与证据链（方案 §6 / §8 / §9） ===== */

export type SchedulerKind = 'sm2' | 'fsrs'

export interface ReviewSchedulerSettings {
  scheduler: SchedulerKind
  desiredRetention: number
  dailyNew: number
  dailyReview: number
  updatedAt: DateTime
}

export interface ReviewPreviewIntervals {
  again: number
  hard: number
  good: number
  easy: number
}

export interface ReviewCalendarDay {
  date: string
  answeredCount: number
  overdueCount: number
}

export interface ReviewAdjustment {
  pointId: Uuid
  postponeDays: number
  reason: string
}

export interface DailyTask {
  id: string
  title: string
  done: boolean
  target?: number
  progress?: number
}

export interface StreakState {
  currentDays: number
  longestDays: number
  lastActiveDate: DateTime | null
  timezone: string
  /** 本月是否还有冻结券可用（服务端返回布尔值）。 */
  freezeAvailable: boolean
  freezeUsedThisMonth: number
  /** 计入统计的有效事件数（已按幂等键去重）。 */
  countedEventCount: number
  dailyTasks: DailyTask[]
}

export interface StageReportPeriod {
  from: DateTime
  to: DateTime
  correctRate: number
  dueCompletionRate: number
  weakHubCount: number
  weakPointIds: Uuid[]
}

export interface StageReport {
  currentPeriod: StageReportPeriod
  previousPeriod: StageReportPeriod
}

export interface ReviewInboxItem {
  questionId: Uuid
  prompt: string
  kind: PracticeQuestionKind
  status: string
  evidenceWarning?: string | null
  sourceHashStale?: boolean
}

export interface CoverageAuditEntry {
  page: number | null
  covered: boolean
  reason: string | null
}

export interface CoverageAudit {
  totalPages: number
  coveredPages: number
  entries: CoverageAuditEntry[]
}

export interface WrongQuestionRound {
  roundId: string | null
  remaining: number
  limit: number
  items: Array<{ questionId: Uuid; correctStreak: number }>
}

export interface GameGallery {
  cg: Array<{ cgId: string; title: string | null; assetId: string; unlocked: boolean }>
  endings: Array<{ endingId: string; title: string; unlocked: boolean }>
}

/* ===== 学习闭环与剧情回响（方案 §11 / §12） ===== */

/** 提示阶梯的四个档位（方案 §11.1）。 */
export type HintLevel = 'DIRECTION' | 'KEYWORD' | 'EXAMPLE' | 'ANSWER'

export interface PracticeHint {
  level: HintLevel
  text: string
  /** 提示是否已用尽（后端提前用完或已到最后一档）。 */
  exhausted: boolean
}

/** 字符级比对的分段（方案 §7.2；只展示，不参与判分）。 */
export type AnswerDiffKind = 'correct' | 'wrong' | 'missing'

export interface AnswerDiffSegment {
  text: string
  kind: AnswerDiffKind
}

export interface AnswerDiff {
  expected: string
  actual: string
  segments: AnswerDiffSegment[]
}

export interface TeachingBeat {
  id: string
  title: string
  body: string
}

export interface TeachingSession {
  sessionId: string
  beats: TeachingBeat[]
  selfTest: { questionId: string; prompt: string }
}

export interface TeachingQuestionDraft {
  questionId: string
  prompt: string
  status: string
}

export interface ProjectOverviewSection {
  id: string
  title: string
  summary: string
  pointIds: string[]
}

export interface ProjectOverview {
  title: string
  summary: string
  sections: ProjectOverviewSection[]
}

export interface ProjectSummaryPoint {
  pointId: string
  title: string
  summary: string
  masteryScore: number | null
}

export interface ProjectSummary {
  points: ProjectSummaryPoint[]
  mistakes: Array<{ pointId: string; title: string; reason: string }>
  comparisons: Array<{ title: string; rows: Array<{ left: string; right: string }> }>
  checklist: string[]
}

/* ===== 故事回响引擎（方案 §12.2 / §12.5–§12.10） ===== */

/** 播放设置：与后端 PlaybackSettings 同形（字段名 PascalCase 由网关转换后保持一致）。 */
export interface StoryPlaybackSettings {
  textSpeedCps: number
  typewriterEnabled: boolean
  autoPlayEnabled: boolean
  voiceVolume: number
  forbidSkippingUnread: boolean
  synthesizeNarration: boolean
  autoPlayPauseMilliseconds: number
}

/** 存档槽：槽位编号 1..3，服务端为准。 */
export interface StorySaveSlot {
  slot: number
  sceneId: string
  sceneTitle: string
  firstDialogueText: string
  branchSummary?: string | null
  score?: number
  savedAt?: string | null
}

export interface StoryPlaybackProfile {
  slots: StorySaveSlot[]
  settings: StoryPlaybackSettings
  slotCount: number
}

/** 章节选择（§12.5）：已读场景可回看，不计分。 */
export interface StoryChapter {
  sceneId: string
  title: string | null
  dialogueCount: number
  read: boolean
  replayable: boolean
}

/** 多语言完成度（§12.9）。 */
export interface StoryLocaleCoverage {
  locale: string
  translatedKeys: number
  totalKeys: number
  completionPercent: number
}

export interface StoryPreviewLine {
  index: number
  speakerId: string
  text: string
  emotion?: string | null
}

export interface StoryPreviewChoice {
  choiceId: string
  text: string
  nextSceneId: string | null
}

export interface StoryPreviewScene {
  sceneId: string
  title?: string | null
  dialogue: StoryPreviewLine[]
  choices: StoryPreviewChoice[]
}

/** 剧情包预览（§12.7）。 */
export interface StoryPreview {
  packageId: string
  scenes: StoryPreviewScene[]
  sceneCount: number
  unreviewed: boolean
  author?: string | null
  sourceUrl?: string | null
  hooksDeclaration?: string | null
}

export interface StoryPackageValidation {
  valid: boolean
  errors: Array<{ path: string; code: string; message: string }>
}

export interface StoryPackagePreview {
  preview: StoryPreview
  validation: StoryPackageValidation
}

/** 进度快照（§12.4）：服务端是解锁状态的唯一事实源。 */
export interface StoryProgressSnapshot {
  packageId: string
  sceneId: string
  dialogueIndex: number
  readLines: string[]
  visitedScenes: string[]
  chosenChoices: string[]
  markers: string[]
  unlockedCgIds: string[]
  unlockedEndingIds: string[]
  hooksEnabled: boolean
}

export interface StoryProgressReport {
  packageId: string
  sceneId: string
  dialogueIndex: number
  readLines: string[]
  markers: string[]
  unlockedCgIds: string[]
  unlockedEndingIds: string[]
}

/** 钩子启用确认（§12.8）：默认关闭，需要用户显式确认。 */
export interface StoryHookActivation {
  packageId: string
  hooksEnabled: boolean
  declaredHooks: string[]
}

/** 导入 .galpack 的结果（§12.6）。 */
export interface GalPackImportResponse {
  packageId: string
  imported: boolean
  unreviewed: boolean
  hooksEnabled: boolean
  progressImported: boolean
  author?: string | null
  sourceUrl?: string | null
}

export interface KnowledgeDemo {
  pointId: string
  title: string
  definition: { title: string; body: string }
  formula?: { title: string; rows: Array<{ label: string; value: string }> } | null
  table?: { title: string; headers: string[]; rows: string[][] } | null
  flow?: { title: string; steps: string[] } | null
  selfTest?: { prompt: string; options: string[]; answerIndex: number } | null
}
