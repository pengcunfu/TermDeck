import { rpc } from '@/bridge/rpc'

type ResizeEdge = 'n' | 's' | 'e' | 'w' | 'nw' | 'ne' | 'sw' | 'se'

/** 窗口边缘缩放感应带宽度（CSS 像素）。 */
const EDGE_PX = 6

const CURSORS: Record<ResizeEdge, string> = {
  n: 'ns-resize',
  s: 'ns-resize',
  e: 'ew-resize',
  w: 'ew-resize',
  nw: 'nwse-resize',
  se: 'nwse-resize',
  ne: 'nesw-resize',
  sw: 'nesw-resize',
}

function detectEdge(x: number, y: number): ResizeEdge | null {
  const width = window.innerWidth
  const height = window.innerHeight
  const left = x < EDGE_PX
  const right = x >= width - EDGE_PX
  const top = y < EDGE_PX
  const bottom = y >= height - EDGE_PX
  if (top && left) return 'nw'
  if (top && right) return 'ne'
  if (bottom && left) return 'sw'
  if (bottom && right) return 'se'
  if (top) return 'n'
  if (bottom) return 's'
  if (left) return 'w'
  if (right) return 'e'
  return null
}

/**
 * 无边框窗口的边缘缩放：WebView2 子窗口覆盖整个客户区，顶层窗口收不到
 * WM_NCHITTEST，这里在页面里检测边缘并通知宿主进入系统缩放循环。
 * 返回卸载函数。
 */
export function installWindowResize(canResize: () => boolean): () => void {
  if (!window.chrome?.webview) return () => {}

  let currentEdge: ResizeEdge | null = null

  function applyCursor(edge: ResizeEdge | null) {
    if (edge === currentEdge) return
    currentEdge = edge
    const root = document.documentElement
    if (edge) {
      root.dataset.resizeEdge = edge
      root.style.setProperty('--td-resize-cursor', CURSORS[edge])
    } else {
      delete root.dataset.resizeEdge
    }
  }

  function onPointerMove(event: MouseEvent) {
    if (!canResize()) {
      applyCursor(null)
      return
    }
    applyCursor(detectEdge(event.clientX, event.clientY))
  }

  function onMouseDown(event: MouseEvent) {
    if (event.button !== 0 || !canResize()) return
    const edge = detectEdge(event.clientX, event.clientY)
    if (!edge) return
    event.preventDefault()
    event.stopPropagation()
    applyCursor(null)
    void rpc.invoke('window.resize', { edge }).catch(() => {})
  }

  function onMouseLeave() {
    applyCursor(null)
  }

  function onBlur() {
    applyCursor(null)
  }

  window.addEventListener('mousemove', onPointerMove, true)
  window.addEventListener('mousedown', onMouseDown, true)
  document.addEventListener('mouseleave', onMouseLeave)
  window.addEventListener('blur', onBlur)

  return () => {
    window.removeEventListener('mousemove', onPointerMove, true)
    window.removeEventListener('mousedown', onMouseDown, true)
    document.removeEventListener('mouseleave', onMouseLeave)
    window.removeEventListener('blur', onBlur)
    applyCursor(null)
  }
}
