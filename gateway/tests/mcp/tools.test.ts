import { describe, expect, it } from 'vitest';
import { MCP_TOOL_DEFINITIONS, callMcpTool, type McpToolContext } from '../../src/mcp/tools.js';

function contextWith(routes: Record<string, unknown>): McpToolContext {
  return {
    userId: 'user-1',
    fetchJson: async (service: string, path: string) => {
      const key = service + ' ' + path.split('?')[0];
      if (!(key in routes)) throw new Error('未预期的上游调用：' + key);
      return routes[key];
    },
  };
}

describe('只读 MCP 工具', () => {
  it('只暴露四个只读工具，且不提供 record_review', () => {
    const names = MCP_TOOL_DEFINITIONS.map((tool) => tool.name);
    expect(names).toEqual(['list_projects', 'list_points', 'due_review', 'get_question']);
    expect(names).not.toContain('record_review');
  });

  it('list_projects 解包统一信封并挑出项目字段', async () => {
    const result = await callMcpTool('list_projects', {}, contextWith({
      'practiceService /api/v1/practice-projects': {
        data: [{ projectId: 'p1', name: '作物栽培学', questionCount: 30 }],
        meta: {},
        traceId: 't1',
      },
    }));
    const payload = JSON.parse(result.content[0].text);
    expect(payload.projects).toEqual([
      { projectId: 'p1', name: '作物栽培学', materialCount: null, questionCount: 30, createdAt: null },
    ]);
  });

  it('get_question 剥离正确答案字段', async () => {
    const result = await callMcpTool('get_question', { questionId: 'q1' }, contextWith({
      'practiceService /api/v1/practice-questions/q1': {
        data: {
          questionId: 'q1',
          kind: 'FillBlank',
          prompt: '光合作用的场所是____',
          options: [],
          correctAnswers: ['叶绿体'],
          answers: ['叶绿体'],
          status: 'Ready',
        },
      },
    }));
    const payload = JSON.parse(result.content[0].text);
    expect(payload.question.prompt).toBe('光合作用的场所是____');
    expect(payload.question.correctAnswers).toBeUndefined();
    expect(JSON.stringify(payload)).not.toContain('叶绿体');
  });

  it('due_review 只返回已到期知识点并按到期时间升序', async () => {
    const now = Date.now();
    const past = new Date(now - 60_000).toISOString();
    const older = new Date(now - 600_000).toISOString();
    const future = new Date(now + 600_000).toISOString();
    const result = await callMcpTool('due_review', { studyProjectId: 'p1' }, contextWith({
      'knowledgeService /api/v1/knowledge-graphs': { data: { items: [{ graphId: 'g1' }] } },
      'knowledgeService /api/v1/mastery-records': {
        data: {
          items: [
            { pointId: 'later', nextReviewAt: past },
            { pointId: 'soon', nextReviewAt: future },
            { pointId: 'earlier', nextReviewAt: older },
          ],
        },
      },
    }));
    const payload = JSON.parse(result.content[0].text);
    expect(payload.totalDue).toBe(2);
    expect(payload.due.map((item: { pointId: string }) => item.pointId)).toEqual(['earlier', 'later']);
  });

  it('缺少必填参数时返回工具级错误而不是抛出', async () => {
    const result = await callMcpTool('list_points', {}, contextWith({}));
    expect(result.isError).toBe(true);
    expect(result.content[0].text).toContain('studyProjectId');
  });

  it('未知工具返回错误结果', async () => {
    const result = await callMcpTool('record_review', {}, contextWith({}));
    expect(result.isError).toBe(true);
  });
});
