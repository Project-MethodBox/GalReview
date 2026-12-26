/**
 * 只读 MCP 工具（方案 §13.4）。
 *
 * 设计约束：
 * - **只读**：不提供任何写工具。record_review 刻意未实现——外部写只允许
 *   「制卡草稿进待复核」（见 docs/pending-questions.md P-11）。
 * - **不泄露答案**：get_question 会剥离正确答案字段，避免外部 Agent
 *   直接把答案喂给学习者，等于绕过判分链。
 * - **按调用者身份取数**：所有上游调用都带 X-User-Id，数据范围等于该用户自己的
 *   研习册与掌握度。
 */

export interface McpToolDefinition {
  name: string;
  description: string;
  inputSchema: {
    type: 'object';
    properties: Record<string, { type: string; description: string }>;
    required?: string[];
  };
}

export interface McpToolContext {
  /** 调用者的用户 id（由网关鉴权后注入） */
  userId: string;
  /** 调用上游服务并返回已解包的业务数据 */
  fetchJson(service: string, path: string): Promise<unknown>;
}

export interface McpToolResult {
  content: Array<{ type: 'text'; text: string }>;
  isError?: boolean;
}

export const MCP_PROTOCOL_VERSION = '2024-11-05';

export const MCP_TOOL_DEFINITIONS: McpToolDefinition[] = [
  {
    name: 'list_projects',
    description: '列出当前用户的研习册（学习项目），含项目 id、名称与题目统计。',
    inputSchema: { type: 'object', properties: {} },
  },
  {
    name: 'list_points',
    description: '列出某个研习册下的知识点（标题、章节、标签、掌握度），用于定位要复习的知识点。',
    inputSchema: {
      type: 'object',
      properties: {
        studyProjectId: { type: 'string', description: '研习册 id（PracticeService 的 projectId）' },
        limit: { type: 'number', description: '最多返回的知识点数量，默认 50' },
      },
      required: ['studyProjectId'],
    },
  },
  {
    name: 'due_review',
    description: '列出某个研习册里已经到期、可以立即复习的知识点（按到期时间升序）。',
    inputSchema: {
      type: 'object',
      properties: {
        studyProjectId: { type: 'string', description: '研习册 id（PracticeService 的 projectId）' },
        limit: { type: 'number', description: '最多返回的到期知识点数量，默认 20' },
      },
      required: ['studyProjectId'],
    },
  },
  {
    name: 'get_question',
    description: '读取一道题的题面与选项（不含正确答案），用于让学习者作答。',
    inputSchema: {
      type: 'object',
      properties: {
        questionId: { type: 'string', description: '题目 id' },
      },
      required: ['questionId'],
    },
  },
];

/** 答案类字段：读取题目时必须剥离，否则等于把答案透传给外部 Agent。 */
const ANSWER_FIELDS = new Set([
  'correctanswers',
  'correctanswer',
  'answers',
  'correctoptionids',
  'correctoptionid',
  'correctoptions',
  'acceptedanswers',
]);

function stripAnswerFields(value: unknown): unknown {
  if (Array.isArray(value)) return value.map(stripAnswerFields);
  if (value && typeof value === 'object') {
    const result: Record<string, unknown> = {};
    for (const [key, item] of Object.entries(value as Record<string, unknown>)) {
      if (ANSWER_FIELDS.has(key.toLowerCase())) continue;
      result[key] = stripAnswerFields(item);
    }
    return result;
  }
  return value;
}

/** 上游统一信封可能是 { data, meta, traceId }，也可能是裸对象。 */
function unwrap(payload: unknown): unknown {
  if (payload && typeof payload === 'object' && 'data' in (payload as Record<string, unknown>)) {
    return (payload as Record<string, unknown>).data;
  }
  return payload;
}

function asArray(payload: unknown): unknown[] {
  const unwrapped = unwrap(payload);
  if (Array.isArray(unwrapped)) return unwrapped;
  if (unwrapped && typeof unwrapped === 'object') {
    const record = unwrapped as Record<string, unknown>;
    for (const key of ['items', 'results', 'data']) {
      if (Array.isArray(record[key])) return record[key] as unknown[];
    }
  }
  return [];
}

function textResult(payload: unknown): McpToolResult {
  return { content: [{ type: 'text', text: JSON.stringify(payload) }] };
}

function errorResult(message: string): McpToolResult {
  return { content: [{ type: 'text', text: message }], isError: true };
}

function readString(args: Record<string, unknown>, key: string): string | undefined {
  const value = args[key];
  if (typeof value !== 'string') return undefined;
  const trimmed = value.trim();
  return trimmed.length === 0 ? undefined : trimmed;
}

function readLimit(args: Record<string, unknown>, fallback: number, max: number): number {
  const value = args.limit;
  if (typeof value !== 'number' || !Number.isFinite(value)) return fallback;
  return Math.min(Math.max(1, Math.trunc(value)), max);
}

/** 取研习册对应的知识图谱（一个研习册可能有多份资料 → 多张图谱）。 */
async function graphIdsFor(context: McpToolContext, studyProjectId: string): Promise<string[]> {
  const payload = await context.fetchJson(
    'knowledgeService',
    '/api/v1/knowledge-graphs?studyProjectId=' + encodeURIComponent(studyProjectId) + '&limit=100',
  );
  return asArray(payload)
    .map((item) => (item as Record<string, unknown>)?.graphId)
    .filter((value): value is string => typeof value === 'string');
}

export async function callMcpTool(
  name: string,
  args: Record<string, unknown>,
  context: McpToolContext,
): Promise<McpToolResult> {
  switch (name) {
    case 'list_projects': {
      const payload = await context.fetchJson('practiceService', '/api/v1/practice-projects');
      const projects = asArray(payload).map((item) => {
        const record = (item ?? {}) as Record<string, unknown>;
        return {
          projectId: record.projectId ?? record.id ?? null,
          name: record.name ?? record.title ?? null,
          materialCount: record.materialCount ?? null,
          questionCount: record.questionCount ?? null,
          createdAt: record.createdAt ?? null,
        };
      });
      return textResult({ projects });
    }

    case 'list_points': {
      const studyProjectId = readString(args, 'studyProjectId');
      if (!studyProjectId) return errorResult('studyProjectId 为必填参数。');
      const limit = readLimit(args, 50, 200);
      const graphIds = await graphIdsFor(context, studyProjectId);
      const points: unknown[] = [];
      for (const graphId of graphIds) {
        const payload = await context.fetchJson(
          'knowledgeService',
          '/api/v1/knowledge-graphs/' + encodeURIComponent(graphId) + '/points?limit=' + limit,
        );
        for (const point of asArray(payload)) {
          const record = (point ?? {}) as Record<string, unknown>;
          points.push({
            pointId: record.pointId ?? null,
            graphId,
            title: record.title ?? null,
            summary: record.summary ?? null,
            chapterId: record.chapterId ?? null,
            tags: record.tags ?? [],
            masteryScore: record.masteryScore ?? null,
          });
          if (points.length >= limit) break;
        }
        if (points.length >= limit) break;
      }
      return textResult({ studyProjectId, points });
    }

    case 'due_review': {
      const studyProjectId = readString(args, 'studyProjectId');
      if (!studyProjectId) return errorResult('studyProjectId 为必填参数。');
      const limit = readLimit(args, 20, 100);
      const now = Date.now();
      const graphIds = await graphIdsFor(context, studyProjectId);
      const due: Array<Record<string, unknown>> = [];
      for (const graphId of graphIds) {
        const payload = await context.fetchJson(
          'knowledgeService',
          '/api/v1/mastery-records?graphId=' + encodeURIComponent(graphId) + '&limit=100',
        );
        for (const record of asArray(payload)) {
          const item = (record ?? {}) as Record<string, unknown>;
          const nextReviewAt = typeof item.nextReviewAt === 'string' ? item.nextReviewAt : null;
          if (!nextReviewAt) continue;
          const dueAt = Date.parse(nextReviewAt);
          if (!Number.isFinite(dueAt) || dueAt > now) continue;
          due.push({
            pointId: item.pointId ?? null,
            graphId,
            score: item.score ?? null,
            intervalDays: item.intervalDays ?? null,
            repetitions: item.repetitions ?? null,
            lapses: item.lapses ?? null,
            nextReviewAt,
          });
        }
      }
      due.sort((left, right) => String(left.nextReviewAt).localeCompare(String(right.nextReviewAt)));
      return textResult({ studyProjectId, due: due.slice(0, limit), totalDue: due.length });
    }

    case 'get_question': {
      const questionId = readString(args, 'questionId');
      if (!questionId) return errorResult('questionId 为必填参数。');
      const payload = await context.fetchJson(
        'practiceService',
        '/api/v1/practice-questions/' + encodeURIComponent(questionId),
      );
      const question = unwrap(payload);
      const record = (question && typeof question === 'object' ? question : {}) as Record<string, unknown>;
      return textResult({
        question: {
          questionId: record.questionId ?? questionId,
          kind: record.kind ?? null,
          prompt: record.prompt ?? null,
          options: stripAnswerFields(record.options ?? []),
          status: record.status ?? null,
          knowledgePointId: record.knowledgePointId ?? null,
        },
      });
    }

    default:
      return errorResult('未知工具：' + name);
  }
}
