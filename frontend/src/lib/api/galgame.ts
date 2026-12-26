import { request, requestRawJson, requestBlob, json, query } from './client'
import type {
  AnswerResult,
  GameGenerationJob,
  GenerationEstimate,
  GamePackage,
  GamePackageManifest,
  GameStyle,
  Difficulty,
  PlanGraph,
  ProgressSnapshot,
  ReviewResult,
  ReviewSession,
  RuntimeManifest,
  GameGallery,
  GalPackImportResponse,
  StoryChapter,
  StoryHookActivation,
  StoryLocaleCoverage,
  StoryPackagePreview,
  StoryPlaybackProfile,
  StoryPlaybackSettings,
  StoryProgressReport,
  StoryProgressSnapshot,
  StorySaveSlot,
} from '../../types/api'

export function getReviewPlan(reviewPlanId: string): Promise<PlanGraph> {
  return request(`/review-plans/${encodeURIComponent(reviewPlanId)}`)
}

/** 生成前预估算：不创建任务、不冻结额度；用于在用户确认生成前展示预计消耗。 */
export function estimateGameGeneration(plan: PlanGraph): Promise<GenerationEstimate> {
  return request(`/game-generations/estimate${query({ reviewPlanId: plan.reviewPlanId, snapshotVersion: plan.snapshotVersion })}`)
}

export function createGameGeneration(plan: PlanGraph, style: GameStyle, difficulty: Difficulty): Promise<GameGenerationJob> {
  return request('/game-generations', {
    method: 'POST',
    // 比 Gateway 超时略长，优先展示后端的结构化失败信息。
    timeoutMs: 65_000,
    body: json({
      reviewPlanId: plan.reviewPlanId,
      snapshotVersion: plan.snapshotVersion,
      style,
      difficulty,
      locale: 'zh-CN',
    }),
  })
}

export function getGameGeneration(generationId: string): Promise<GameGenerationJob> {
  return request(`/game-generations/${encodeURIComponent(generationId)}`)
}

export function getGamePackage(packageId: string): Promise<GamePackageManifest> {
  return request(`/game-packages/${encodeURIComponent(packageId)}`)
}

export function getGamePackageContent(contentUrl: string): Promise<GamePackage> {
  return requestRawJson<GamePackage>(contentUrl)
}

export function getGameAudio(audioUrl: string): Promise<Blob> {
  return requestBlob(audioUrl, true, 'audio/wav, audio/*', '语音')
}

export function getRuntimeManifest(): Promise<RuntimeManifest> {
  return request('/render-runtime/manifest', { authenticated: false })
}

export function createReviewSession(packageId: string, clientRuntimeVersion: string): Promise<ReviewSession> {
  return request('/review-sessions', {
    method: 'POST',
    body: json({ packageId, clientRuntimeVersion }),
  })
}

export function getReviewSession(sessionId: string): Promise<ReviewSession> {
  return request(`/review-sessions/${encodeURIComponent(sessionId)}`)
}

export function saveProgress(
  sessionId: string,
  input: { expectedVersion: number; currentSceneId: string; visitedSceneIds: string[]; runtimeState: Record<string, unknown> },
): Promise<ProgressSnapshot> {
  return request(`/review-sessions/${encodeURIComponent(sessionId)}/progress`, {
    method: 'PUT',
    body: json(input),
  })
}

export function appendEvents(sessionId: string, events: Array<{ clientEventId: string; type: string; occurredAt: string; payload: Record<string, unknown> }>): Promise<{ accepted: number; duplicates: number }> {
  return request(`/review-sessions/${encodeURIComponent(sessionId)}/events`, {
    method: 'POST',
    body: json({ events }),
  })
}

export function submitReviewResult(
  sessionId: string,
  input: {
    expectedProgressVersion: number
    idempotencyKey: string
    reviewPlanId: string
    snapshotVersion: string
    answerResults: AnswerResult[]
    durationSeconds: number
  },
): Promise<ReviewResult> {
  return request(`/review-sessions/${encodeURIComponent(sessionId)}/result`, {
    method: 'PUT',
    body: json(input),
  })
}

/* ===== 画廊、进度与剧情包携带（方案 §12.2 / §12.4–§12.10） ===== */

/** CG 与结局画廊：未解锁的条目由前端显示为剪影。 */
export function getGameGallery(packageId: string): Promise<GameGallery> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/gallery')
}

/** 上报播放进度与 CG/结局解锁（幂等，重复上报不会重复解锁）。 */
export function postGameProgress(
  packageId: string,
  progress: { sceneId: string; dialogueIndex: number; cgId?: string; endingId?: string; marker?: string; choiceId?: string },
): Promise<StoryProgressReport> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/progress', {
    method: 'POST',
    body: json(progress),
  })
}

/** 读取进度快照（播放器启动时恢复现场；服务端是解锁状态的唯一事实源）。 */
export function getGameProgress(packageId: string): Promise<StoryProgressSnapshot> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/progress')
}

/** 读取存档槽与播放设置（服务端权威）。 */
export function getGamePlayback(packageId: string): Promise<StoryPlaybackProfile> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/playback')
}

/** 保存存档槽 / 播放设置。 */
export function updateGamePlayback(
  packageId: string,
  input: { slots?: StorySaveSlot[]; settings?: Partial<StoryPlaybackSettings> },
): Promise<StoryPlaybackProfile> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/playback', {
    method: 'PUT',
    body: json(input),
  })
}

/** 章节选择（§12.5）：已读场景可直接回看。 */
export function getGameChapters(packageId: string): Promise<{ chapters: StoryChapter[] }> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/chapters')
}

/** 各语言翻译完成度（§12.9）。 */
export function getGameI18n(packageId: string): Promise<{ locales: StoryLocaleCoverage[] }> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/i18n')
}

/** 剧情包预览与校验结果（§12.7）。 */
export function getGamePreview(packageId: string): Promise<StoryPackagePreview> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/preview')
}

/** 轻编辑：提交文本修改并重新校验。 */
export function updateGamePreview(
  packageId: string,
  edits: Array<{ sceneId: string; dialogueIndex?: number | null; choiceId?: string | null; text: string }>,
): Promise<StoryPackagePreview> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/preview', {
    method: 'POST',
    body: json({ edits }),
  })
}

/** 钩子启用确认（§12.8）：默认关闭。 */
export function setGameHooks(packageId: string, enabled: boolean): Promise<StoryHookActivation> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/hooks', {
    method: 'POST',
    body: json({ enabled }),
  })
}

/** 重试合成某一句语音（§12.10）。 */
export function retryGameVoice(
  packageId: string,
  input: { sceneId: string; dialogueIndex: number; includeNarration?: boolean; locale?: string },
): Promise<{ assetId: string; uri: string }> {
  return request('/game-packages/' + encodeURIComponent(packageId) + '/voice/retry', {
    method: 'POST',
    body: json(input),
  })
}

/** 导出 .galpack（§12.6）：返回二进制归档。 */
export function exportGamePackage(packageId: string, includeProgress = false): Promise<Blob> {
  return requestBlob(
    '/game-packages/exports',
    true,
    'application/zip',
    '剧情包',
    { method: 'POST', body: json({ packageId, includeProgress }) },
  )
}

/** 导入 .galpack（§12.6）：multipart 上传；带进度导入需要显式确认覆盖。 */
export function importGamePackage(file: File, overwriteProgress = false): Promise<GalPackImportResponse> {
  const body = new FormData()
  body.append('file', file)
  body.append('overwriteProgress', overwriteProgress ? 'true' : 'false')
  return request('/game-packages/imports', { method: 'POST', body })
}
