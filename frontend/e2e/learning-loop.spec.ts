import { expect, test, type Page } from '@playwright/test'
import { installApiMocks, ids } from './apiMocks'

/**
 * 学习闭环的端到端用例（方案 §11.1 / §11.3 / §7.2）。
 *
 * 覆盖「卡住了 → 提示阶梯 → 看完讲解 → 练三题」的可见结果，
 * 并在 mock 层断言确实调用了提示、讲一讲与落题三个接口。
 */

interface HintRequest {
  level: string
}

function envelope(data: unknown): string {
  return JSON.stringify({ data, meta: {}, traceId: 'e2e-learning-loop' })
}

async function login(page: Page) {
  await page.goto('/login')
  await page.locator('input[name="email"]').fill('e2e@example.com')
  await page.locator('input[name="password"]').fill('e2e-password')
  await page.getByRole('button', { name: /登录并继续/ }).click()
  await expect(page).toHaveURL(/\/home$/)
}

test.describe('学习闭环：提示阶梯与讲一讲', () => {
  test('卡住了会拿到分级提示，用过提示写进作答记录，讲解能落成三道题', async ({ page }) => {
    await installApiMocks(page, { withExistingProject: true })

    const hintRequests: HintRequest[] = []
    const teachingCalls: string[] = []
    const drillCalls: string[] = []
    const answerBodies: Array<{ hintsUsed?: number }> = []

    // 注册顺序在后：Playwright 按注册逆序匹配，后注册的路由优先命中。
    await page.route('**/api/v1/practice-sessions/*/answers/*/hints', async (route) => {
      const body = route.request().postDataJSON() as HintRequest
      hintRequests.push(body)
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          level: body.level,
          text: body.level === 'DIRECTION' ? '先想想这一步在整条链路里起什么作用。' : '抓住题干里的关键词。',
          exhausted: false,
        }),
      })
    })

    await page.route('**/api/v1/practice-projects/*/teaching-sessions', async (route) => {
      teachingCalls.push(route.request().url())
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          sessionId: 'teaching-session-1',
          beats: [
            { id: 'beat-prereq', title: '先修检查', body: '先确认你已经会上一层的概念。' },
            { id: 'beat-definition', title: '定义', body: '用一句话给出严格定义。' },
            { id: 'beat-intuition', title: '直观解释', body: '给一个生活里的类比。' },
            { id: 'beat-example', title: '例子', body: '给一个最小例子。' },
            { id: 'beat-mistake', title: '常见误解', body: '指出最容易记错的地方。' },
          ],
          selfTest: { questionId: 'self-test-1', prompt: '用一句话复述这个概念。' },
        }),
      })
    })

    await page.route('**/api/v1/practice-projects/*/teaching-sessions/*/questions', async (route) => {
      drillCalls.push(route.request().url())
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          createdCount: 3,
          questions: [
            { questionId: 'draft-1', prompt: '题目一', status: 'DRAFT' },
            { questionId: 'draft-2', prompt: '题目二', status: 'DRAFT' },
            { questionId: 'draft-3', prompt: '题目三', status: 'DRAFT' },
          ],
        }),
      })
    })

    await page.route('**/api/v1/practice-sessions/*/answers/*', async (route) => {
      answerBodies.push(route.request().postDataJSON() as { hintsUsed?: number })
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          attemptId: ids.attemptId,
          questionId: ids.questionId,
          gradingStatus: 'DECIDED',
          outcome: 'PARTIAL',
          correct: false,
          similarity: 0.5,
          quality: 0.5,
          awardedScore: 2,
          answerJudgeVersion: 'judge-e2e-v1',
          abstainReason: null,
          facets: [],
          // 字符级比对：只展示，不参与判分（方案 §7.2）。
          diff: {
            expected: '守恒',
            actual: '守恒定律',
            segments: [
              { text: '守恒', kind: 'correct' },
              { text: '定律', kind: 'wrong' },
            ],
          },
        }),
      })
    })

    await login(page)
    await page.goto('/projects/' + ids.existingProjectId)

    // 从研习册进入一次温习，走真实的「开始温习」链路。
    await page.getByRole('button', { name: '开始温习' }).click()
    await expect(page).toHaveURL(/\/practice\//)

    // ① 卡住了 → 拿到第一档提示（方向）。
    await page.getByTestId('hint-stuck').click()
    await expect(page.getByTestId('hint-level-DIRECTION')).toBeVisible()
    await expect(page.getByTestId('hint-text')).toContainText('先想想这一步')
    await expect(page.getByTestId('hint-usage')).toContainText('已使用提示：方向')
    expect(hintRequests).toHaveLength(1)
    expect(hintRequests[0].level).toBe('DIRECTION')

    // ② 再给一点 → 升到第二档（关键词）；每提升一档都显示已用档位。
    await page.getByTestId('hint-next').click()
    await expect(page.getByTestId('hint-level-KEYWORD')).toBeVisible()
    await expect(page.getByTestId('hint-usage')).toContainText('方向 → 关键词')
    expect(hintRequests).toHaveLength(2)
    expect(hintRequests[1].level).toBe('KEYWORD')

    // ③ 「给个方向就行」随时可停：停档后不再提供下一档。
    await page.getByTestId('hint-stop').click()
    await expect(page.getByTestId('hint-next')).toHaveCount(0)

    // ④ 作答：提示使用写进作答记录；结果面板给出「先看讲解再练」的建议与字符级 diff。
    await page.getByRole('button', { name: /正确答案选项/ }).click()
    await expect(page.getByTestId('answer-diff')).toBeVisible()
    await expect(page.getByTestId('answer-diff')).toContainText('守恒')
    await expect(page.getByTestId('hesitation-advice')).toContainText('建议先看讲解再练')
    expect(answerBodies).toHaveLength(1)
    expect(answerBodies[0].hintsUsed).toBe(2)

    // ⑤ 讲一讲：六拍按顺序出现。
    await page.getByTestId('teaching-start').click()
    await expect(page.getByTestId('teaching-beat-beat-prereq')).toBeVisible()
    await expect(page.getByTestId('teaching-beat-beat-definition')).toBeVisible()
    await expect(page.getByTestId('teaching-self-test')).toBeVisible()
    expect(teachingCalls).toHaveLength(1)
    expect(teachingCalls[0]).toContain(ids.existingProjectId)

    // ⑥ 练三题：讲解落成 3 道题进待复核。
    await page.getByTestId('teaching-drill').click()
    await expect(page.getByTestId('teaching-message')).toContainText('已落成 3 道题')
    expect(drillCalls).toHaveLength(1)
    expect(drillCalls[0]).toContain('teaching-session-1')
  })

  test('研习册：错题轮、总览总结、知识演示与计划导出', async ({ page }) => {
    await installApiMocks(page, { withExistingProject: true })

    const roundCalls: string[] = []
    const round = {
      roundId: 'round-1',
      remaining: 1,
      limit: 20,
      items: [
        { questionId: ids.questionId, correctStreak: 1 },
        { questionId: 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb', correctStreak: 2 },
      ],
    }

    await page.route('**/api/v1/practice-projects/*/wrong-question-rounds/current', async (route) => {
      roundCalls.push(route.request().url())
      await route.fulfill({ status: 200, contentType: 'application/json', body: envelope(round) })
    })

    await page.route('**/api/v1/practice-projects/*/wrong-question-rounds', async (route) => {
      roundCalls.push(route.request().url())
      await route.fulfill({ status: 200, contentType: 'application/json', body: envelope(round) })
    })

    await page.route('**/api/v1/practice-projects/*/overview', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          title: '热力学小册',
          summary: '这一册讲能量与守恒。',
          sections: [{ id: 'section-1', title: '第一章 能量', summary: '能量与守恒', pointIds: [ids.pointId] }],
        }),
      })
    })

    await page.route('**/api/v1/practice-projects/*/summary', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          points: [{ pointId: ids.pointId, title: '冒烟知识点', summary: '能量守恒', masteryScore: 0.4 }],
          mistakes: [{ pointId: ids.pointId, title: '冒烟知识点', reason: '容易把守恒写成不守恒' }],
          comparisons: [{ title: '对照', rows: [{ left: '守恒', right: '不守恒' }] }],
          checklist: ['背下能量守恒的表述'],
        }),
      })
    })

    await page.route('**/api/v1/practice-projects/*/knowledge-demos/*', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          pointId: ids.pointId,
          title: '冒烟知识点',
          definition: { title: '定义卡', body: '能量既不会凭空产生，也不会凭空消失。' },
          formula: { title: '公式', rows: [{ label: 'E', value: 'mc²' }] },
          flow: { title: '流程', steps: ['输入', '转换', '输出'] },
          selfTest: { prompt: '能量守恒说的是什么？', options: ['能量不变', '能量消失'], answerIndex: 0 },
        }),
      })
    })

    // PDF 导出后端未就绪：前端要给出明确提示，而不是静默失败。
    await page.route('**/api/v1/practice-projects/*/study-plans/export*', async (route) => {
      await route.fulfill({
        status: 404,
        contentType: 'application/json',
        body: JSON.stringify({ data: null, error: { code: 'NOT_FOUND', message: '导出接口尚未上线。', details: {} }, traceId: 'e2e-learning-loop' }),
      })
    })

    await login(page)
    await page.goto('/projects/' + ids.existingProjectId)

    // 错题轮：剩余数量、每题连对次数与「开始/继续」。
    await expect(page.getByTestId('wrong-round-panel')).toBeVisible()
    await expect(page.getByTestId('wrong-round-remaining')).toHaveText('1')
    await expect(page.getByTestId('wrong-round-item-' + ids.questionId)).toContainText('连对 1 / 2')
    await page.getByTestId('wrong-round-start').click()
    await expect(page.getByTestId('wrong-round-message')).toContainText('错题轮已就绪')
    expect(roundCalls.length).toBeGreaterThanOrEqual(2)

    // 知识演示：全屏静态演示（定义卡 → 公式 → 流程 → 自测）。
    await page.getByTestId('demo-' + ids.pointId).click()
    await expect(page.getByTestId('knowledge-demo')).toBeVisible()
    await expect(page.getByTestId('knowledge-demo-definition')).toContainText('能量既不会凭空产生')
    await expect(page.getByTestId('knowledge-demo-formula')).toBeVisible()
    await expect(page.getByTestId('knowledge-demo-flow')).toBeVisible()
    await expect(page.getByTestId('knowledge-demo-selftest')).toBeVisible()
    await page.getByTestId('knowledge-demo-close').click()

    // 学习计划导出：ICS 由前端生成并下载；PDF 后端未就绪时给出明确提示。
    const download = page.waitForEvent('download')
    await page.getByTestId('export-plan-ics').click()
    const file = await download
    expect(file.suggestedFilename()).toContain('.ics')
    await page.getByTestId('export-plan-pdf').click()
    await expect(page.getByText(/PDF 导出的后端接口尚未就绪/)).toBeVisible()

    // 总览与总结页。
    await page.getByTestId('project-overview-link').click()
    await expect(page).toHaveURL(new RegExp(`/projects/${ids.existingProjectId}/overview$`))
    await expect(page.getByTestId('project-overview')).toContainText('热力学小册')
    await expect(page.getByTestId('project-summary')).toContainText('考前清单')
    await expect(page.getByTestId('project-summary-point-' + ids.pointId)).toContainText('冒烟知识点')
  })

  test('挖空题与笔记复习：下划线作答、答后显示原文、能回看原段落', async ({ page }) => {
    await installApiMocks(page, { withExistingProject: true })

    const clozePrompt = '热力学第一定律：{{c1::能量}}守恒。'
    const clozeQuestion = {
      questionId: ids.questionId,
      kind: 'CLOZE',
      prompt: clozePrompt,
      options: [],
      score: 5,
      difficulty: 2,
      knowledgePointId: ids.pointId,
    }
    const clozeSession = {
      sessionId: ids.practiceSessionId,
      projectId: ids.existingProjectId,
      mode: 'SMART_REVIEW',
      questions: [clozeQuestion],
      answers: [],
      durationSeconds: null,
      status: 'ACTIVE',
      createdAt: '2026-09-30T08:00:00.000Z',
      completedAt: null,
    }

    await page.route('**/api/v1/practice-sessions', async (route) => {
      await route.fulfill({ status: 200, contentType: 'application/json', body: envelope(clozeSession) })
    })
    await page.route('**/api/v1/practice-sessions/*', async (route) => {
      await route.fulfill({ status: 200, contentType: 'application/json', body: envelope(clozeSession) })
    })
    await page.route('**/api/v1/practice-sessions/*/answers/*', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          attemptId: ids.attemptId,
          questionId: ids.questionId,
          gradingStatus: 'DECIDED',
          outcome: 'PERFECT',
          correct: true,
          similarity: 1,
          quality: 1,
          awardedScore: 5,
          answerJudgeVersion: 'judge-e2e-v1',
          abstainReason: null,
          facets: [],
          // 答后回显原文句子所需的正确答案。
          correctAnswers: ['能量'],
        }),
      })
    })
    await page.route('**/api/v1/knowledge-points/*', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          pointId: ids.pointId,
          graphId: ids.graphId,
          chapterId: ids.chapterId,
          conceptKey: 'cloze-point',
          title: '冒烟知识点',
          summary: '能量守恒',
          subjectCode: 'CS_DS',
          tags: [],
          confidence: 0.9,
          sourceReferences: [{ materialId: ids.materialId, startOffset: 0, endOffset: 12, location: '第 1 页', quote: '能量既不会凭空产生' }],
          mastery: {},
          createdAt: '2026-09-30T08:00:00.000Z',
          updatedAt: '2026-09-30T08:00:00.000Z',
        }),
      })
    })
    await page.route('**/api/v1/materials/*/extracted-text-preview', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          materialId: ids.materialId,
          ownerUserId: ids.userId,
          status: 'READY',
          text: '能量既不会凭空产生，也不会凭空消失。',
          encoding: 'utf-8',
          normalization: 'NFC',
          lineEnding: 'LF',
          textChecksum: 'sha256-e2e',
          textLength: 18,
          parserVersion: 'parser-e2e',
          sourceMapVersion: 'v1',
          sourceMap: [],
          blocks: [],
          createdAt: '2026-09-30T08:00:00.000Z',
          updatedAt: '2026-09-30T08:00:00.000Z',
        }),
      })
    })

    await login(page)
    await page.goto('/projects/' + ids.existingProjectId)
    await page.getByRole('button', { name: '开始温习' }).click()
    await expect(page).toHaveURL(/\/practice\//)

    // 挖空处渲染成下划线 + 输入框。
    const blank = page.getByTestId('cloze-input-1')
    await expect(blank).toBeVisible()
    await blank.fill('能量')
    await page.getByRole('button', { name: '提交答案' }).click()

    // 作答后显示原文句子。
    await expect(page.getByTestId('cloze-original')).toContainText('热力学第一定律：能量守恒。')

    // 笔记复习：自评只写本地记录。
    await page.getByTestId('note-rating-remembered').click()
    await expect(page.getByTestId('note-review-recorded')).toContainText('记住了')

    // 回看原段落：跳到资料页并高亮引用片段。
    await page.getByTestId('note-review-source').click()
    await expect(page).toHaveURL(/\/materials\?/) 
    await expect(page.locator('.text-preview mark')).toContainText('能量既不会凭空产生')
  })
})
