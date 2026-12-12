import { expect, test, type Page } from '@playwright/test'
import { installApiMocks, ids, fixtures, type MockState } from './apiMocks'

/**
 * P2-3 三条产品主链路回归（API 全 mock，见 apiMocks.ts）。
 *
 * ① 注册 → 上传讲义 → 等待成题 → 开始练习 → 答错 → 复习记录出现
 * ② 积分不足时故事生成被拒，余额不变（P2-1 的用户可见面）
 * ③ 故事回响完成一幕 → 作答证据回传 → 掌握度记录更新
 *
 * 断言两层：UI 可见结果 + mock 层观测到的后端调用（防止"UI 假绿、接口没调"）。
 * 选择器约定同 smoke.spec.ts：移动视口 PageHeader h1 被隐藏，页面级断言用 URL/正文元素。
 */

async function register(page: Page) {
  await page.goto('/register')
  // FormField 的清除按钮 aria-label 含字段名（如「清除你的名字」），必须 exact 匹配输入框本体
  await page.getByLabel('你的名字', { exact: true }).fill('链路学习者')
  await page.getByLabel('邮箱', { exact: true }).fill('flow@example.com')
  await page.getByLabel('密码', { exact: true }).fill('e2e-password-1')
  await page.getByRole('button', { name: /创建账户并进入/ }).click()
  await expect(page).toHaveURL(/\/home$/)
}

test.describe('链路①：注册 → 上传 → 成题 → 练习 → 复习记录', () => {
  test('完整主线闭环', async ({ page }) => {
    const state = await installApiMocks(page, { withExistingProject: false })
    await register(page)

    // 上传讲义：/materials 页选文件并上传
    await page.goto('/materials')
    await expect(page.getByRole('heading', { name: '上传资料' })).toBeVisible()
    await page.locator('input[type="file"]').setInputFiles({
      name: 'e2e-lecture.md',
      mimeType: 'text/markdown',
      buffer: Buffer.from('# 第一章\n冒烟测试用题：正确的选项是哪一个？\n选项 A 与资料原文一致。\n', 'utf8'),
    })
    await page.getByRole('button', { name: '上传并解析' }).click()

    // 等待成题：ingestion 轮询 QUEUED → RUNNING → SUCCEEDED，资料状态回到 READY
    await expect.poll(() => state.ingestionJobStatus, { timeout: 15_000 }).toBe('SUCCEEDED')
    await expect.poll(() => state.uploadedMaterial?.status).toBe('READY')

    // 立册：创建研习册（mock 自动完成识网/成题链路）
    await page.goto('/projects')
    await page.getByLabel('研习册名称').fill('链路一研习册')
    await page.getByLabel('主资料').selectOption(ids.uploadedMaterialId)
    await page.getByRole('button', { name: '建立研习册' }).click()
    await expect(page).toHaveURL(new RegExp(`/projects/${ids.createdProjectId}$`))
    await expect(page.getByText(/道可练习题/)).toBeVisible()

    // 开始练习并答错：错答也应形成复习记录
    state.nextAnswerCorrect = false
    await page.getByRole('button', { name: '开始温习' }).click()
    await expect(page).toHaveURL(new RegExp(`/practice/${ids.practiceSessionId}$`))
    // 正确答案是 A，故意选 B
    await page.getByRole('button', { name: new RegExp(`B ${fixtures.optionBText}`) }).click()
    const result = page.locator('.practice-result')
    await expect(result).toBeVisible()
    await expect(result).toHaveClass(/is-wrong/)
    await expect(result).toContainText('本题已形成复习记录')

    await page.getByRole('button', { name: '完成练习' }).click()
    await expect(page.getByText('本轮练习已经记录')).toBeVisible()
    await expect(page.getByText(/共作答 1 道/)).toBeVisible()
    await expect(page.getByText(/0 道完整掌握/)).toBeVisible()
    // 后端证据：错答已被记录为已判定
    expect(state.practiceSessionAnswers).toHaveLength(1)
    expect(state.practiceSessionAnswers[0].correct).toBe(false)
    expect(state.practiceSessionAnswers[0].gradingStatus).toBe('DECIDED')
    expect(state.practiceSessionStatus).toBe('COMPLETED')
  })
})

test.describe('链路②：积分不足 → 生成被拒 → 余额不变', () => {
  test('402 被拒后不扣额度并给出引导', async ({ page }) => {
    const state = await installApiMocks(page, {
      withExistingProject: true,
      creditBalance: { balance: 0.2, available: 0.2, held: 0 },
    })
    state.rejectNextGenerationForCredits = true

    await page.goto('/login')
    await page.locator('input[name="email"]').fill('e2e@example.com')
    await page.locator('input[name="password"]').fill('e2e-password')
    await page.getByRole('button', { name: /登录并继续/ }).click()
    await expect(page).toHaveURL(/\/home$/)

    // 故事页要求先有复习计划，必须从册页「进入故事回响」发起
    await page.goto(`/projects/${ids.existingProjectId}`)
    await page.getByRole('button', { name: '进入故事回响' }).click()
    await expect(page).toHaveURL(new RegExp(`/projects/${ids.existingProjectId}/story$`))

    // 积分不足会弹确认框引导去购买；点「取消」留在本页
    const dialogPromise = page.waitForEvent('dialog', { timeout: 15_000 })
    await page.getByRole('button', { name: /生成并开始/ }).click()
    const dialog = await dialogPromise
    expect(dialog.message()).toContain('credits')
    await dialog.dismiss()

    // 后端证据：生成请求被发出且只发出一次；余额查询前后一致、held 为 0
    await expect.poll(() => state.generationRequests, { timeout: 15_000 }).toBeGreaterThanOrEqual(1)
    const before = state.creditBalance
    const balance = await page.evaluate(async () => {
      const response = await fetch('/api/v1/credits/balance', { headers: { Authorization: 'Bearer e2e' } })
      return (await response.json()).data as { balance: number; available: number; held: number }
    })
    expect(balance.balance).toBe(before.balance)
    expect(balance.available).toBe(before.available)
    expect(balance.held).toBe(0)
    // 被拒后按钮恢复可用，且未产生任何预授权（held 恒为 0）
    await expect(page.getByRole('button', { name: /生成并开始/ })).toBeEnabled()
    expect(state.generationRequests).toBe(1)
  })
})

test.describe('链路③：故事回响完成一幕 → 掌握度更新', () => {
  test('证据回传后掌握度记录变化', async ({ page }) => {
    const state = await installApiMocks(page, { withExistingProject: true })
    const masteryBefore = state.mastery.map((m) => ({ ...m }))

    await page.goto('/login')
    await page.locator('input[name="email"]').fill('e2e@example.com')
    await page.locator('input[name="password"]').fill('e2e-password')
    await page.getByRole('button', { name: /登录并继续/ }).click()
    await expect(page).toHaveURL(/\/home$/)

    // 从册页发起故事回响（创建计划 → 跳转故事页）
    await page.goto(`/projects/${ids.existingProjectId}`)
    await page.getByRole('button', { name: '进入故事回响' }).click()
    await expect(page).toHaveURL(new RegExp(`/projects/${ids.existingProjectId}/story$`))

    const generate = page.getByRole('button', { name: /生成并开始/ })
    await expect(generate).toBeVisible({ timeout: 15_000 })

    // P3-4.2 生成前预估：展示最多冻结 0.50000 credits 与当前可用 1.00000 credits（mock 余额）
    const costHint = page.getByTestId('generation-cost-hint')
    await expect(costHint).toBeVisible({ timeout: 15_000 })
    await expect(costHint).toContainText('0.50000')
    await expect(costHint).toContainText('1.00000')
    await expect(costHint).toContainText('失败会全额释放')

    await generate.click()

    // 第一幕是引导场景（无题目），点「开始挑战」进入带题目的场景并作答
    const firstChoice = page.getByRole('button', { name: /开始挑战/ })
    await expect(firstChoice).toBeVisible({ timeout: 30_000 })
    await firstChoice.click()
    // 挑战场景：故事舞台的选项按钮直接以 choice.text 作标签（无练习页的「A 」前缀）
    const answer = page.getByRole('button', { name: fixtures.optionAText, exact: true })
    await expect(answer).toBeVisible({ timeout: 15_000 })
    await answer.click()

    // 结束复习：作答证据经 PUT /review-sessions/:id/result 幂等回传
    await page.getByRole('button', { name: '结束复习' }).click()
    await expect.poll(() => state.reviewResultSubmissions, { timeout: 30_000 }).toBeGreaterThanOrEqual(1)
    await expect(page.getByText(/本次复习结果已提交/)).toBeVisible({ timeout: 15_000 })

    // 后端证据：恰好一次结果提交，携带这一题的作答证据，指向计划中的知识点
    expect(state.reviewResultSubmissions).toBe(1)
    expect(state.lastSubmittedAnswers).toHaveLength(1)
    expect(state.lastSubmittedAnswers[0]).toMatchObject({ questionId: ids.questionId, knowledgePointId: ids.pointId, correct: true })
    expect(state.reviewProgressVersion).toBeGreaterThan(0)

    // 掌握度：证据经 RenderService → KnowledgeService 回写后记录发生变化
    expect(state.mastery[0].repetitions).toBe(masteryBefore[0].repetitions + 1)
    expect(state.mastery[0].score).toBeGreaterThan(masteryBefore[0].score)
    expect(state.mastery[0].lastReviewedAt).not.toBeNull()
    expect(state.mastery[0].version).toBe(masteryBefore[0].version + 1)
  })
})
