import { expect, test, type Page } from '@playwright/test'
import { installApiMocks, ids } from './apiMocks'

/**
 * 剧情回响的播放控制（方案 §12.1 / §12.2 / §12.3）。
 *
 * 覆盖：回到上一句（只回退播放位置）、回到上一个选择点（恢复作答状态、重新作答记为额外作答）、
 * 对话日志、存档槽、快进（只跳过已读）与键盘操作。
 */

const STORY_PACKAGE = {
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
      dialogue: [
        { speakerId: 'chr-1', text: '第一句：准备好了吗？' },
        { speakerId: 'chr-1', text: '第二句：我们从能量守恒讲起。' },
        { speakerId: 'chr-1', text: '第三句：先修知识你已经会了。' },
      ],
      choices: [
        { choiceId: 'c-start', questionId: ids.questionId, text: '开始挑战', nextSceneId: 'challenge-1', scoreDelta: 0, knowledgePointId: ids.pointId, answerKind: null, correct: null },
      ],
      knowledgeBindings: [{ knowledgePointId: ids.pointId, questionId: null, purpose: 'EXPLAIN' }],
    },
    {
      sceneId: 'challenge-1',
      title: '挑战',
      dialogue: [{ speakerId: 'chr-1', text: '哪一条是能量守恒？' }],
      choices: [
        { choiceId: 'c-a', questionId: ids.questionId, text: '能量守恒', nextSceneId: 'scene-end', scoreDelta: 5, knowledgePointId: ids.pointId, answerKind: 'CHOICE', correct: true },
        { choiceId: 'c-b', questionId: ids.questionId, text: '能量不守恒', nextSceneId: 'scene-end', scoreDelta: 0, knowledgePointId: ids.questionId, answerKind: 'CHOICE', correct: false },
      ],
      knowledgeBindings: [{ knowledgePointId: ids.pointId, questionId: ids.questionId, purpose: 'QUESTION' }],
    },
    {
      sceneId: 'scene-end',
      title: '尾声',
      dialogue: [{ speakerId: 'chr-1', text: '这一幕到这里。' }],
      choices: [],
      knowledgeBindings: [],
    },
  ],
  assets: [],
}

function envelope(data: unknown): string {
  return JSON.stringify({ data, meta: {}, traceId: 'e2e-story-playback' })
}

async function login(page: Page) {
  await page.goto('/login')
  await page.locator('input[name="email"]').fill('e2e@example.com')
  await page.locator('input[name="password"]').fill('e2e-password')
  await page.getByRole('button', { name: /登录并继续/ }).click()
  await expect(page).toHaveURL(/\/home$/)
}

test.describe('剧情回响：任意句回跳与播放控制', () => {
  test('回到上一句不撤销计分，回到选择点后重新作答记为额外作答', async ({ page }) => {
    const state = await installApiMocks(page, { withExistingProject: true })

    // 注册顺序在后：Playwright 按注册逆序匹配，后注册的路由优先命中。
    await page.route('**/api/v1/game-packages/*/content', async (route) => {
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(STORY_PACKAGE) })
    })

    // 播放档案（存档槽 + 设置）以服务端为准：这里记录写入的请求。
    const playbackPuts: Array<{ slots?: Array<{ slot: number; sceneId: string }>; settings?: { textSpeedCps?: number } }> = []
    await page.route('**/api/v1/game-packages/*/playback', async (route) => {
      if (route.request().method() === 'PUT') {
        playbackPuts.push(route.request().postDataJSON() as { slots?: Array<{ slot: number; sceneId: string }>; settings?: { textSpeedCps?: number } })
      }
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          slots: [],
          settings: {
            textSpeedCps: 30,
            typewriterEnabled: true,
            autoPlayEnabled: false,
            voiceVolume: 1,
            forbidSkippingUnread: true,
            synthesizeNarration: false,
            autoPlayPauseMilliseconds: 1000,
          },
          slotCount: 3,
        }),
      })
    })

    // 进度上报：服务端据此解锁 CG / 结局（§12.4）。
    const progressPosts: Array<{ sceneId: string; dialogueIndex: number; choiceId?: string }> = []
    await page.route('**/api/v1/game-packages/*/progress', async (route) => {
      if (route.request().method() === 'POST') {
        progressPosts.push(route.request().postDataJSON() as { sceneId: string; dialogueIndex: number; choiceId?: string })
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: envelope({
            packageId: ids.packageId,
            sceneId: 'scene-1',
            dialogueIndex: 0,
            readLines: [],
            markers: [],
            unlockedCgIds: [],
            unlockedEndingIds: [],
          }),
        })
        return
      }
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          packageId: ids.packageId,
          sceneId: 'scene-1',
          dialogueIndex: 0,
          readLines: [],
          visitedScenes: ['scene-1'],
          chosenChoices: [],
          markers: [],
          unlockedCgIds: [],
          unlockedEndingIds: [],
          hooksEnabled: false,
        }),
      })
    })

    await page.route('**/api/v1/game-packages/*/chapters', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          chapters: [
            { sceneId: 'scene-1', title: '第一幕', dialogueCount: 3, read: true, replayable: true },
            { sceneId: 'scene-end', title: '尾声', dialogueCount: 1, read: false, replayable: false },
          ],
        }),
      })
    })

    await page.route('**/api/v1/game-packages/*/i18n', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({ locales: [{ locale: 'en', translatedKeys: 3, totalKeys: 4, completionPercent: 75 }] }),
      })
    })

    const hookCalls: boolean[] = []
    await page.route('**/api/v1/game-packages/*/hooks', async (route) => {
      const body = route.request().postDataJSON() as { enabled: boolean }
      hookCalls.push(body.enabled)
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({ packageId: ids.packageId, hooksEnabled: body.enabled, declaredHooks: ['onSceneEnter'] }),
      })
    })

    const voiceCalls: Array<{ sceneId: string; dialogueIndex: number }> = []
    await page.route('**/api/v1/game-packages/*/voice/retry', async (route) => {
      voiceCalls.push(route.request().postDataJSON() as { sceneId: string; dialogueIndex: number })
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({ assetId: 'voice-000-000', uri: '/api/v1/game-packages/voice/voice-000-000.wav' }),
      })
    })

    await page.route('**/api/v1/game-packages/*/preview', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          preview: {
            packageId: ids.packageId,
            scenes: [
              {
                sceneId: 'scene-1',
                title: '第一幕',
                dialogue: [{ index: 0, speakerId: 'chr-1', text: '第一句：准备好了吗？', emotion: null }],
                choices: [{ choiceId: 'c-start', text: '开始挑战', nextSceneId: 'challenge-1' }],
              },
            ],
            sceneCount: 3,
            unreviewed: false,
            author: 'E2E 作者',
            sourceUrl: null,
            hooksDeclaration: 'onSceneEnter',
          },
          validation: { valid: true, errors: [] },
        }),
      })
    })

    await page.route('**/api/v1/game-packages/exports', async (route) => {
      await route.fulfill({ status: 200, contentType: 'application/zip', body: 'e2e-galpack' })
    })

    await page.route('**/api/v1/game-packages/*/gallery', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          cg: [
            { cgId: 'cg-1', title: '第一幕CG', assetId: '/api/v1/assets/cg-1.png', unlocked: true },
            { cgId: 'cg-2', title: null, assetId: '/api/v1/assets/cg-2.png', unlocked: false },
          ],
          endings: [
            { endingId: 'end-1', title: '守恒结局', unlocked: true },
            { endingId: 'end-2', title: '隐藏结局', unlocked: false },
          ],
        }),
      })
    })

    await login(page)
    await page.goto(`/projects/${ids.existingProjectId}`)
    await page.getByRole('button', { name: '进入故事回响' }).click()
    await expect(page).toHaveURL(new RegExp(`/projects/${ids.existingProjectId}/story$`))
    await page.getByRole('button', { name: /生成并开始/ }).click()

    const typed = page.locator('.dialogue-line__typed')
    await expect(typed).toContainText('第一句：准备好了吗？', { timeout: 30_000 })

    // ① 第一句没有上一句：回退按钮不可用。
    await expect(page.getByTestId('story-rewind-line')).toBeDisabled()

    // ② 推进到第二句后可以回退；回退只改播放位置。
    await page.locator('.dialogue-panel').click()
    await expect(typed).toContainText('第二句：我们从能量守恒讲起。')
    await expect(page.getByTestId('story-rewind-line')).toBeEnabled()
    await page.getByTestId('story-rewind-line').click()
    await expect(typed).toContainText('第一句：准备好了吗？')

    // ③ 快进只跳过已读的行：第一、二句读过，第三句没读过 → 停在第三句。
    await page.getByTestId('story-fast-forward').click()
    await expect(typed).toContainText('第三句：先修知识你已经会了。')

    // ④ 对话日志保留最近读过的对白；键盘 H 也能打开。
    await page.keyboard.press('h')
    await expect(page.getByTestId('story-history-panel')).toBeVisible()
    await expect(page.getByTestId('story-history-panel')).toContainText('第一句：准备好了吗？')
    await page.keyboard.press('h')
    await expect(page.getByTestId('story-history-panel')).toHaveCount(0)

    // ⑤ 存档槽记录场景标题与首行对白，并写穿到服务端（服务端是权威）。
    await page.keyboard.press('Escape')
    await expect(page.getByTestId('story-settings-panel')).toBeVisible()
    await page.getByTestId('story-save-1').click()
    await expect(page.getByTestId('story-slot-1')).toContainText('第一幕')
    await expect(page.getByTestId('story-slot-1')).toContainText('第一句：准备好了吗？')
    await expect.poll(() => playbackPuts.length, { timeout: 10_000 }).toBeGreaterThanOrEqual(1)
    expect(playbackPuts[0].slots?.[0]).toMatchObject({ slot: 1, sceneId: 'scene-1' })

    // 设置里还能看章节（已读可回看）、翻译完成度，并开关钩子 / 重试合成语音。
    await expect(page.getByTestId('story-chapter-scene-1')).toContainText('第一幕')
    await expect(page.getByTestId('story-locale-en')).toContainText('75%')
    await page.getByTestId('story-hooks-toggle').click()
    await expect.poll(() => hookCalls.length, { timeout: 10_000 }).toBeGreaterThanOrEqual(1)
    expect(hookCalls[0]).toBe(true)
    await page.getByTestId('story-voice-retry').click()
    await expect.poll(() => voiceCalls.length, { timeout: 10_000 }).toBeGreaterThanOrEqual(1)
    expect(voiceCalls[0].sceneId).toBe('scene-1')

    // ⑥ 进入带题目的场景并作答。
    await page.getByRole('button', { name: '开始挑战' }).click()
    await expect(page.getByRole('button', { name: '能量守恒', exact: true })).toBeVisible({ timeout: 15_000 })
    await page.getByRole('button', { name: '能量守恒', exact: true }).click()

    // ⑦ 回到上一个选择点：题目回到未答状态；重新作答记为额外作答。
    await expect(page.getByTestId('story-rewind-choice')).toBeEnabled()
    await page.getByTestId('story-rewind-choice').click()
    await expect(page.getByRole('button', { name: '能量守恒', exact: true })).toBeVisible({ timeout: 15_000 })
    await page.getByRole('button', { name: '能量守恒', exact: true }).click()

    // ⑧ 结束复习：两次作答都进入证据（第二次是额外作答），第一次没有被撤销。
    await page.getByRole('button', { name: '结束复习' }).click()
    await expect.poll(() => state.reviewResultSubmissions, { timeout: 30_000 }).toBeGreaterThanOrEqual(1)
    expect(state.lastSubmittedAnswers).toHaveLength(2)
    expect(state.lastSubmittedAnswers[0].questionId).toBe(ids.questionId)
    expect(state.lastSubmittedAnswers[1].questionId).toBe(ids.questionId)

    // ⑧ 进度上报：播放器推进与选择都要上报，服务端据此解锁 CG / 结局。
    await expect.poll(() => progressPosts.length, { timeout: 10_000 }).toBeGreaterThanOrEqual(1)
    expect(progressPosts.some((item) => item.sceneId === 'scene-1')).toBe(true)
    expect(progressPosts.some((item) => item.choiceId === 'c-a')).toBe(true)
  })

  test('画廊页与剧情包预览：CG 网格、结局列表、预览与导出', async ({ page }) => {
    await installApiMocks(page, { withExistingProject: true })

    await page.route('**/api/v1/game-packages/*/content', async (route) => {
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(STORY_PACKAGE) })
    })

    await page.route('**/api/v1/game-packages/*/gallery', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          cg: [
            { cgId: 'cg-1', title: '第一幕CG', assetId: '/api/v1/assets/cg-1.png', unlocked: true },
            { cgId: 'cg-2', title: null, assetId: '/api/v1/assets/cg-2.png', unlocked: false },
          ],
          endings: [
            { endingId: 'end-1', title: '守恒结局', unlocked: true },
            { endingId: 'end-2', title: '隐藏结局', unlocked: false },
          ],
        }),
      })
    })

    await page.route('**/api/v1/game-packages/*/preview', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          preview: {
            packageId: ids.packageId,
            scenes: [
              {
                sceneId: 'scene-1',
                title: '第一幕',
                dialogue: [{ index: 0, speakerId: 'chr-1', text: '第一句：准备好了吗？', emotion: null }],
                choices: [{ choiceId: 'c-start', text: '开始挑战', nextSceneId: 'challenge-1' }],
              },
            ],
            sceneCount: 3,
            unreviewed: false,
            author: 'E2E 作者',
            sourceUrl: null,
            hooksDeclaration: 'onSceneEnter',
          },
          validation: { valid: true, errors: [] },
        }),
      })
    })

    await page.route('**/api/v1/game-packages/exports', async (route) => {
      await route.fulfill({ status: 200, contentType: 'application/zip', body: 'e2e-galpack' })
    })

    await login(page)
    await page.goto(`/projects/${ids.existingProjectId}`)
    await page.getByRole('button', { name: '进入故事回响' }).click()
    await page.getByRole('button', { name: /生成并开始/ }).click()
    await expect(page.locator('.dialogue-line__typed')).toContainText('第一句：准备好了吗？', { timeout: 30_000 })

    // 画廊页：CG 网格 + 结局列表，未解锁显示剪影（方案 §12.4）。
    await page.goto(`/projects/${ids.existingProjectId}/gallery`)
    await expect(page.getByTestId('game-gallery')).toBeVisible()
    await expect(page.getByTestId('gallery-cg-cg-1')).toHaveClass(/is-unlocked/)
    await expect(page.getByTestId('gallery-cg-cg-2')).toHaveClass(/is-locked/)
    await expect(page.getByTestId('gallery-ending-end-1')).toContainText('守恒结局')
    await expect(page.getByTestId('gallery-ending-end-2')).toContainText('未解锁')

    // 剧情包预览与导出（方案 §12.6 / §12.7）。
    await expect(page.getByTestId('story-preview')).toContainText('第一幕')
    const packDownload = page.waitForEvent('download')
    await page.getByTestId('story-export').click()
    const pack = await packDownload
    expect(pack.suggestedFilename()).toContain('.galpack')
  })
})
