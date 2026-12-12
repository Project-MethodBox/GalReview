import type { GamePackage, ReviewSession, RuntimeManifest, WasmAdapter } from '../types/api'

/**
 * E2E 专用渲染运行时桩（仅在 Playwright 的 Vite dev 服务中通过 resolve.alias 注入，
 * 替代 src/lib/runtime.ts；生产构建不包含本文件）。
 *
 * 只替换「WASM 渲染」这一层：不加载 wasm，用纯 JS 驱动与真实运行时相同的事件协议
 * （dispatchInput 返回 SCENE_ENTERED / ANSWER_RECORDED / SESSION_COMPLETED）。
 * 业务链路（复习计划 → 生成 → 游戏包 → 会话 → 作答 → 结果回传 → 掌握度）全部走真实前端代码。
 */

interface RuntimeEvent {
  type: string
  sceneId?: string
  [key: string]: unknown
}

class E2eJsAdapter implements WasmAdapter {
  readonly engine = 'js' as const
  readonly runtimeVersion = 'e2e-js-stub'
  readonly abiVersion = 1
  private pack: GamePackage | null = null
  private session: ReviewSession | null = null
  private currentSceneId: string | null = null
  private state: Record<string, unknown> = {}

  async initialize(): Promise<void> {
    // 无需初始化
  }

  loadPackage(gamePackage: GamePackage) {
    this.pack = gamePackage
    if (!gamePackage.scenes?.length) return { valid: false, errors: [{ path: 'scenes', code: 'EMPTY', message: '游戏包没有场景' }] }
    if (!gamePackage.scenes.some((scene) => scene.sceneId === gamePackage.entrySceneId)) {
      return { valid: false, errors: [{ path: 'entrySceneId', code: 'MISSING', message: '入口场景不存在' }] }
    }
    return { valid: true, errors: [] }
  }

  startSession(bootstrap: Record<string, unknown>) {
    this.session = bootstrap as unknown as ReviewSession
    this.currentSceneId = this.session.currentSceneId || this.pack?.entrySceneId || null
    this.state = { sceneId: this.currentSceneId, answers: 0 }
  }

  dispatchInput(input: Record<string, unknown>): Array<Record<string, unknown>> {
    const events: RuntimeEvent[] = []
    const type = input.type

    if (type === 'ADVANCE') {
      events.push({ type: 'SESSION_COMPLETED', sceneId: this.currentSceneId })
      return events
    }

    if (type === 'CHOICE_SELECTED') {
      const scene = this.pack?.scenes.find((item) => item.sceneId === this.currentSceneId)
      const choice = scene?.choices?.find((item) => item.choiceId === input.choiceId)
      // 仅当该场景的绑定 PURPOSE 为 QUESTION 时才记为一次作答（引导场景的选择不形成证据）
      const isQuestionScene = scene?.knowledgeBindings?.some((binding) => binding.purpose === 'QUESTION')

      // 带题目的场景：记录作答（正确性由 UI 依据 choice.correct 判定，这里只回执）
      if (isQuestionScene && choice) {
        events.push({
          type: 'ANSWER_RECORDED',
          questionId: choice.questionId,
          knowledgePointId: choice.knowledgePointId,
          attemptId: input.attemptId,
          occurredAt: input.occurredAt,
        })
      }
      const nextSceneId = choice?.nextSceneId
      if (nextSceneId) {
        this.currentSceneId = nextSceneId
        this.state = { sceneId: nextSceneId, answers: (this.state.answers as number) + (isQuestionScene && choice ? 1 : 0) }
        events.push({ type: 'SCENE_ENTERED', sceneId: nextSceneId })
      }
      return events
    }

    return events
  }

  renderFrame(): void {
    // 纯逻辑桩，无需渲染
  }

  serializeState(): Record<string, unknown> {
    return { ...this.state }
  }

  lastError() {
    return undefined
  }

  dispose() {
    this.pack = null
    this.session = null
  }
}

function absoluteUrl(value: string): string {
  return new URL(value, window.location.href).toString()
}

/** 与真实 loadRuntime 同签名：保持 schema 校验与会话状态校验语义。 */
export async function loadRuntime(
  manifest: RuntimeManifest,
  gamePackage: GamePackage,
  session: ReviewSession,
): Promise<WasmAdapter> {
  if (session.status !== 'CREATED' && session.status !== 'RUNNING') {
    throw new Error('上一次复习会话已经结束，不能继续恢复，请重新生成故事。')
  }
  if (!manifest.supportedSchemaVersions.includes(gamePackage.schemaVersion)) {
    throw new Error(`渲染器不支持游戏包 schema ${gamePackage.schemaVersion}。`)
  }
  // manifest 的 wasmUrl/jsAdapterUrl 仍必须是合法 URL（真实实现会请求它们）
  absoluteUrl(manifest.wasmUrl)
  absoluteUrl(manifest.jsAdapterUrl)
  const adapter = new E2eJsAdapter()
  await adapter.initialize({})
  const validation = adapter.loadPackage(gamePackage)
  if (!validation.valid) {
    adapter.dispose()
    throw new Error(`渲染器拒绝了游戏包：${validation.errors.map((issue) => `${issue.path}: ${issue.message}`).join('；')}`)
  }
  adapter.startSession({ ...session })
  return adapter
}
