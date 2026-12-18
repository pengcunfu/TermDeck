import type { Method, Params, Result } from './contracts'

export interface Transport {
  send(message: unknown, additionalObjects?: unknown[]): void
  onMessage(handler: (data: unknown) => void): () => void
}

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage(message: unknown): void
        postMessageWithAdditionalObjects?(message: unknown, additionalObjects: ArrayLike<unknown>): void
        addEventListener(type: 'message', listener: (event: MessageEvent) => void): void
        removeEventListener(type: 'message', listener: (event: MessageEvent) => void): void
      }
    }
  }
}

/** WebView2：JS → C# 用 postMessage，C# → JS 用 PostWebMessageAsJson。 */
class WebViewTransport implements Transport {
  private readonly webview = window.chrome!.webview!

  send(message: unknown, additionalObjects?: unknown[]): void {
    if (additionalObjects?.length && this.webview.postMessageWithAdditionalObjects) {
      this.webview.postMessageWithAdditionalObjects(message, additionalObjects)
      return
    }
    this.webview.postMessage(message)
  }

  onMessage(handler: (data: unknown) => void): () => void {
    const listener = (event: MessageEvent) => handler(event.data)
    this.webview.addEventListener('message', listener)
    return () => this.webview.removeEventListener('message', listener)
  }
}

/** 普通浏览器里预览 UI 用的最小假数据后端。 */
class MockTransport implements Transport {
  send(message: unknown, _additionalObjects?: unknown[]): void {
    const request = message as { id: number; method: string; params?: Record<string, unknown> }
    window.setTimeout(() => {
      try {
        const result = this.handle(request.method, request.params ?? {})
        window.dispatchEvent(new MessageEvent('message', { data: { id: request.id, result } }))
      } catch (error) {
        window.dispatchEvent(
          new MessageEvent('message', {
            data: {
              id: request.id,
              error: { code: 'E_MOCK', message: error instanceof Error ? error.message : String(error) },
            },
          }),
        )
      }
    }, 10)
  }

  onMessage(handler: (data: unknown) => void): () => void {
    const listener = (event: MessageEvent) => handler(event.data)
    window.addEventListener('message', listener)
    return () => window.removeEventListener('message', listener)
  }

  private handle(method: string, params: Record<string, unknown>): unknown {
    switch (method) {
      case 'app.ready':
      case 'app.info':
        return {
          name: '燧岚工作台（浏览器预览）',
          version: '0.1.0',
          dataDir: '(mock)',
          devMode: true,
          shells: [
            { id: 'pwsh', name: 'PowerShell 7', executable: 'pwsh.exe', arguments: '-NoLogo', available: true, unixLike: false },
            { id: 'cmd', name: '命令提示符 (cmd)', executable: 'cmd.exe', arguments: '', available: true, unixLike: false },
          ],
        }
      case 'workspace.list':
        return { workspaces: [], shells: [] }
      case 'workspace.pickFolder':
        return { path: undefined }
      case 'session.load':
        return { data: undefined }
      case 'session.save':
        return { ok: true }
      case 'terminal.create':
        throw new Error('浏览器预览模式下无法创建终端，请使用桌面应用')
      default:
        return {}
    }
  }
}

export function createTransport(): Transport {
  return window.chrome?.webview ? new WebViewTransport() : new MockTransport()
}

export type { Method, Params, Result }
