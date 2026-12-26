import { expect, test, type Page } from '@playwright/test'
import { installApiMocks, ids } from './apiMocks'

/**
 * 册级调度切换的端到端用例（方案 §16 S1 验收项「e2e 切换册级调度」）。
 *
 * API 全 mock：installApiMocks 覆盖既有主链路，本文件再补调度设置、连续天数、
 * 复习日历与每日任务四个新端点。断言两层：
 *  - UI 可见结果（面板、按钮、连续天数）；
 *  - mock 层观测到的写入（PUT 的请求体确实带上了新的调度器与保留率）。
 */

interface SchedulerSettings {
  scheduler: 'sm2' | 'fsrs'
  desiredRetention: number
  dailyNew: number
  dailyReview: number
  updatedAt: string
}

function envelope(data: unknown): string {
  return JSON.stringify({ data, meta: {}, traceId: 'e2e-mcp' })
}

async function login(page: Page) {
  await page.goto('/login')
  await page.locator('input[name="email"]').fill('e2e@example.com')
  await page.locator('input[name="password"]').fill('e2e-password')
  await page.getByRole('button', { name: /登录并继续/ }).click()
  await expect(page).toHaveURL(/\/home$/)
}

test.describe('册级调度：切换调度器并保存', () => {
  test('切换到 FSRS 后设置落库，首页显示连续天数', async ({ page }) => {
    await installApiMocks(page, { withExistingProject: true })

    let settings: SchedulerSettings = {
      scheduler: 'sm2',
      desiredRetention: 0.9,
      dailyNew: 10,
      dailyReview: 50,
      updatedAt: '2026-12-26T08:00:00Z',
    }
    const putBodies: SchedulerSettings[] = []

    // 注册顺序在后：Playwright 按注册逆序匹配，后注册的路由优先命中。
    await page.route('**/api/v1/study-projects/*/review-scheduler', async (route) => {
      const request = route.request()
      if (request.method() === 'PUT') {
        const body = JSON.parse(request.postData() || '{}') as SchedulerSettings
        putBodies.push(body)
        settings = { ...settings, ...body, updatedAt: '2026-12-26T09:00:00Z' }
      }
      await route.fulfill({ status: 200, contentType: 'application/json', body: envelope(settings) })
    })

    await page.route('**/api/v1/study-projects/*/review-calendar*', async (route) => {
      const days = Array.from({ length: 20 }, (_unused, index) => {
        const date = new Date(Date.UTC(2026, 11, 6 + index))
        return {
          date: date.toISOString().slice(0, 10),
          answeredCount: index % 4,
          overdueCount: 0,
        }
      })
      await route.fulfill({ status: 200, contentType: 'application/json', body: envelope(days) })
    })

    await page.route('**/api/v1/study-projects/*/daily-tasks', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          tasks: [
            { id: 'due', title: '完成到期复习', done: true },
            { id: 'new', title: '学一个新知识点', done: false },
            { id: 'exam', title: '做一套模拟卷（任一）', done: false },
          ],
        }),
      })
    })

    await page.route('**/api/v1/streaks', async (route) => {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: envelope({
          currentDays: 5,
          longestDays: 12,
          lastActiveDate: '2026-12-26',
          timezone: 'Asia/Shanghai',
          freezeAvailable: true,
          freezeUsedThisMonth: 0,
          dailyTasks: [
            { id: 'due', title: '完成到期复习', done: true },
            { id: 'new', title: '学一个新知识点', done: false },
            { id: 'exam', title: '做一套模拟卷（任一）', done: false },
          ],
        }),
      })
    })

    await login(page)

    await page.goto('/projects/' + ids.existingProjectId)
    const panel = page.getByTestId('review-scheduler-panel')
    await expect(panel).toBeVisible()
    await expect(page.getByTestId('scheduler-kind')).toHaveValue('sm2')

    await page.getByTestId('scheduler-kind').selectOption('fsrs')
    await page.getByTestId('desired-retention').fill('0.92')
    await page.getByTestId('daily-new').fill('8')
    await page.getByTestId('save-scheduler').click()

    await expect(panel.getByText('已保存本册的复习调度设置。')).toBeVisible()
    expect(putBodies).toHaveLength(1)
    expect(putBodies[0].scheduler).toBe('fsrs')
    expect(putBodies[0].desiredRetention).toBeCloseTo(0.92, 5)
    expect(putBodies[0].dailyNew).toBe(8)

    // 复习日历与热力出现在研习册页
    await expect(page.getByTestId('review-calendar')).toBeVisible()
    await expect(page.getByTestId('review-heatmap')).toBeVisible()

    // 首页「今日」显示连续天数与三条任务
    await page.goto('/home')
    await expect(page.getByTestId('today-panel')).toBeVisible()
    await expect(page.getByTestId('streak-days')).toContainText('连续 5 天')
    await expect(page.getByTestId('freeze-remaining')).toHaveText('可用')
    await expect(page.getByTestId('daily-task-due')).toBeVisible()
    await expect(page.getByTestId('daily-task-new')).toBeVisible()
    await expect(page.getByTestId('daily-task-exam')).toBeVisible()
  })
})

