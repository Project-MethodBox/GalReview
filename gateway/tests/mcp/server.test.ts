import express from 'express';
import { describe, expect, it } from 'vitest';
import request from 'supertest';
import { createMcpRouter } from '../../src/mcp/server.js';
import type { GatewayConfig } from '../../src/config.js';

const config = {
  gatewayKey: 'test-gateway-key',
  services: {
    practiceService: { name: 'PracticeService', url: 'http://practice', serviceKey: 'practice-key' },
    knowledgeService: { name: 'KnowledgeService', url: 'http://knowledge', serviceKey: 'knowledge-key' },
  },
} as unknown as GatewayConfig;

function appWith(userId?: string) {
  const app = express();
  app.use(express.json());
  app.use((req, _res, next) => {
    if (userId) (req as express.Request & { gatewayUserId?: string }).gatewayUserId = userId;
    next();
  });
  app.use('/mcp', createMcpRouter(config));
  return app;
}

describe('MCP JSON-RPC 端点', () => {
  it('initialize 返回协议版本', async () => {
    const response = await request(appWith('u1'))
      .post('/mcp')
      .send({ jsonrpc: '2.0', id: 1, method: 'initialize', params: {} });
    expect(response.status).toBe(200);
    expect(response.body.result.protocolVersion).toBeTruthy();
    expect(response.body.result.serverInfo.name).toBe('galreview-mcp');
  });

  it('tools/list 暴露四个只读工具', async () => {
    const response = await request(appWith('u1'))
      .post('/mcp')
      .send({ jsonrpc: '2.0', id: 2, method: 'tools/list' });
    expect(response.body.result.tools.map((tool: { name: string }) => tool.name)).toEqual([
      'list_projects',
      'list_points',
      'due_review',
      'get_question',
    ]);
  });

  it('tools/call 在没有用户身份时拒绝', async () => {
    const response = await request(appWith())
      .post('/mcp')
      .send({ jsonrpc: '2.0', id: 3, method: 'tools/call', params: { name: 'list_projects', arguments: {} } });
    expect(response.status).toBe(401);
  });

  it('未知方法返回 -32601', async () => {
    const response = await request(appWith('u1'))
      .post('/mcp')
      .send({ jsonrpc: '2.0', id: 4, method: 'nope' });
    expect(response.body.error.code).toBe(-32601);
  });

  it('非 JSON-RPC 请求体返回 -32600', async () => {
    const response = await request(appWith('u1')).post('/mcp').send({ hello: 'world' });
    expect(response.status).toBe(400);
    expect(response.body.error.code).toBe(-32600);
  });
});
