/**
 * 只读 MCP 端点（方案 §13.4）。
 *
 * 传输：Streamable HTTP 的 JSON 形态——POST /mcp 携带 JSON-RPC 2.0 请求体，
 * 返回 JSON-RPC 响应体。实现的方法子集：initialize / notifications/initialized /
 * tools/list / tools/call / ping。
 *
 * 鉴权：走网关既有的用户令牌鉴权中间件（Bearer 或 HttpOnly Cookie 会话），
 * 数据范围严格等于调用者自己的研习册。
 */

import { Router, type Request, type Response } from 'express';
import type { GatewayConfig } from '../config.js';
import {
  MCP_PROTOCOL_VERSION,
  MCP_TOOL_DEFINITIONS,
  callMcpTool,
  type McpToolContext,
} from './tools.js';

interface JsonRpcRequest {
  jsonrpc?: string;
  id?: string | number | null;
  method?: string;
  params?: Record<string, unknown>;
}

function rpcError(id: string | number | null | undefined, code: number, message: string) {
  return { jsonrpc: '2.0', id: id ?? null, error: { code, message } };
}

function rpcResult(id: string | number | null | undefined, result: unknown) {
  return { jsonrpc: '2.0', id: id ?? null, result };
}

/**
 * 创建 MCP 路由器。
 * @param config 网关配置（用于定位上游服务与密钥）
 */
export function createMcpRouter(config: GatewayConfig): Router {
  const router = Router();

  const fetchJson = async (service: string, path: string, userId: string): Promise<unknown> => {
    const target = config.services[service];
    if (!target) {
      throw new Error('未知上游服务：' + service);
    }
    const base = target.url.endsWith('/') ? target.url.slice(0, -1) : target.url;
    const response = await fetch(base + path, {
      method: 'GET',
      headers: {
        'X-Gateway-Key': target.serviceKey ?? config.gatewayKey,
        'X-User-Id': userId,
        'X-Correlation-Id': 'mcp-' + Date.now().toString(36),
      },
    });
    const text = await response.text();
    let parsed: unknown = undefined;
    try {
      parsed = text ? JSON.parse(text) : undefined;
    } catch {
      throw new Error('上游响应不是合法 JSON');
    }
    if (!response.ok) {
      const error = (parsed ?? {}) as Record<string, unknown>;
      const detail = error.error as Record<string, unknown> | undefined;
      throw new Error(String(detail?.message ?? detail?.code ?? ('上游返回 ' + response.status)));
    }
    return parsed;
  };

  router.get('/', (_req: Request, res: Response) => {
    res.status(405).json({
      jsonrpc: '2.0',
      id: null,
      error: { code: -32600, message: 'MCP 端点只接受 POST（JSON-RPC 2.0）。' },
    });
  });

  router.post('/', async (req: Request, res: Response) => {
    const body = (req.body ?? {}) as JsonRpcRequest | JsonRpcRequest[];
    const request: JsonRpcRequest = Array.isArray(body) ? body[0] ?? {} : body;
    const id = request.id;

    if (request.jsonrpc !== '2.0' || typeof request.method !== 'string') {
      res.status(400).json(rpcError(id, -32600, '请求必须是 JSON-RPC 2.0 对象。'));
      return;
    }

    const method = request.method;
    if (method === 'notifications/initialized') {
      res.status(202).end();
      return;
    }

    if (method === 'initialize') {
      res.json(
        rpcResult(id, {
          protocolVersion: MCP_PROTOCOL_VERSION,
          capabilities: { tools: { listChanged: false } },
          serverInfo: { name: 'galreview-mcp', version: '1.0.0' },
        }),
      );
      return;
    }

    if (method === 'ping') {
      res.json(rpcResult(id, {}));
      return;
    }

    if (method === 'tools/list') {
      res.json(rpcResult(id, { tools: MCP_TOOL_DEFINITIONS }));
      return;
    }

    if (method === 'tools/call') {
      const params = (request.params ?? {}) as Record<string, unknown>;
      const name = typeof params.name === 'string' ? params.name : '';
      const args = (params.arguments ?? {}) as Record<string, unknown>;
      const userId = req.gatewayUserId;
      if (!userId) {
        res.status(401).json(rpcError(id, -32001, '需要有效的用户令牌。'));
        return;
      }
      const context: McpToolContext = {
        userId,
        fetchJson: (service: string, path: string) => fetchJson(service, path, userId),
      };
      try {
        const result = await callMcpTool(name, args, context);
        res.json(rpcResult(id, result));
      } catch (error) {
        res.json(
          rpcResult(id, {
            content: [{ type: 'text', text: error instanceof Error ? error.message : '工具调用失败' }],
            isError: true,
          }),
        );
      }
      return;
    }

    res.json(rpcError(id, -32601, '未知方法：' + method));
  });

  return router;
}
