#!/usr/bin/env node
/**
 * GalReview 薄 CLI（方案 §13.4）：status / due / next。
 *
 * 只读：不写任何数据。所有命令都走网关的只读 MCP 端点。
 *
 * 用法：
 *   node scripts/galreview-cli/cli.mjs status
 *   node scripts/galreview-cli/cli.mjs due [projectId]
 *   node scripts/galreview-cli/cli.mjs next [projectId]
 *
 * 环境变量：
 *   GALREVIEW_BASE_URL  网关地址，默认 http://localhost:5000
 *   GALREVIEW_TOKEN     用户 Bearer 令牌（必填）
 */

const baseUrl = (process.env.GALREVIEW_BASE_URL || 'http://localhost:5000').replace(/\/+$/, '');
const token = process.env.GALREVIEW_TOKEN || '';

if (!token) {
  console.error('缺少 GALREVIEW_TOKEN 环境变量（用户 Bearer 令牌）。');
  process.exit(2);
}

async function callTool(name, args) {
  const response = await fetch(baseUrl + '/mcp', {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json',
      Accept: 'application/json',
      Authorization: 'Bearer ' + token,
    },
    body: JSON.stringify({
      jsonrpc: '2.0',
      id: 1,
      method: 'tools/call',
      params: { name, arguments: args },
    }),
  });
  if (!response.ok) {
    console.error('网关返回 ' + response.status + ' ' + (await response.text()));
    process.exit(1);
  }
  const payload = await response.json();
  if (payload.error) {
    console.error('MCP 错误：' + payload.error.message);
    process.exit(1);
  }
  const result = payload.result;
  if (result && result.isError) {
    console.error((result.content && result.content[0] && result.content[0].text) || '工具调用失败');
    process.exit(1);
  }
  const text = (result && result.content && result.content[0] && result.content[0].text) || '{}';
  return JSON.parse(text);
}

async function firstProject() {
  const payload = await callTool('list_projects', {});
  const list = Array.isArray(payload.projects) ? payload.projects : [];
  if (list.length === 0) {
    console.error('当前账号没有研习册。先在应用里建立研习册。');
    process.exit(1);
  }
  return list[0].projectId;
}

async function main() {
  const command = process.argv[2];
  const argument = process.argv[3];
  if (command === 'status') {
    const payload = await callTool('list_projects', {});
    console.log('研习册：');
    for (const project of payload.projects || []) {
      console.log(
        '  - ' + (project.name || '(未命名)') +
        '  [' + project.projectId + ']' +
        '  题目 ' + (project.questionCount === null || project.questionCount === undefined ? '?' : project.questionCount),
      );
    }
    return;
  }
  if (command === 'due' || command === 'next') {
    const projectId = argument || (await firstProject());
    const payload = await callTool('due_review', { studyProjectId: projectId, limit: command === 'next' ? 1 : 20 });
    const due = payload.due || [];
    if (command === 'due') {
      console.log('到期 ' + (payload.totalDue === undefined ? due.length : payload.totalDue) + ' 个知识点：');
      for (const item of due) {
        console.log('  - ' + item.pointId + '  到期 ' + item.nextReviewAt + '  掌握度 ' + (item.score === null || item.score === undefined ? '?' : item.score));
      }
      return;
    }
    const next = due[0];
    if (!next) {
      console.log('当前没有到期的知识点。');
      return;
    }
    const points = await callTool('list_points', { studyProjectId: projectId, limit: 200 });
    const point = (points.points || []).find((item) => item.pointId === next.pointId);
    console.log('下一个该复习的知识点：');
    console.log('  - ' + (point ? point.title : next.pointId));
    console.log('    id: ' + next.pointId);
    console.log('    到期: ' + next.nextReviewAt + '  掌握度: ' + (next.score === null || next.score === undefined ? '?' : next.score));
    return;
  }
  console.error('用法：cli.mjs status | due [projectId] | next [projectId]');
  process.exit(2);
}

main().catch((error) => {
  console.error(error instanceof Error ? error.message : String(error));
  process.exit(1);
});
