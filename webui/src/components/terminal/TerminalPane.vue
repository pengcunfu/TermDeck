<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { Terminal } from '@xterm/xterm'
import { FitAddon } from '@xterm/addon-fit'
import { WebglAddon } from '@xterm/addon-webgl'
import '@xterm/xterm/css/xterm.css'
import { rpc } from '@/bridge/rpc'
import { registerTerminalWriter, useTerminalsStore, type PaneLeaf } from '@/stores/terminals'
import { useWorkspacesStore } from '@/stores/workspaces'
import { utf8ToBase64 } from '@/utils/base64'
import { useLayoutStore } from '@/stores/layout'
import { xtermTheme } from '@/utils/theme'
import { isClaudeCommand, prepareClaudeCommand } from '@/utils/claude'
import { createTerminalLinkProvider } from '@/utils/terminalLinks'
import ContextMenu from '@/components/common/ContextMenu.vue'

const props = defineProps<{ workspaceId: string; leaf: PaneLeaf; focused: boolean }>()
const emit = defineEmits<{
  (e: 'focus', paneId: string): void
  (e: 'split', payload: { paneId: string; dir: 'row' | 'col' }): void
}>()

const terminals = useTerminalsStore()
const workspaces = useWorkspacesStore()
const layout = useLayoutStore()
const host = ref<HTMLDivElement>()
const menu = ref<{ x: number; y: number } | null>(null)
const menuHasSelection = ref(false)
const dragOver = ref(false)

let term: Terminal | null = null
let fitAddon: FitAddon | null = null
let resizeObserver: ResizeObserver | null = null
let unregister: (() => void) | null = null
let inputBuffer = ''
let inputTimer = 0
let resizeTimer = 0
let lastCols = 0
let lastRows = 0
let disposed = false
let webglAddon: WebglAddon | null = null

const title = computed(() => {
  if (props.leaf.title) return props.leaf.title
  if (props.leaf.command) return props.leaf.command
  const shell = workspaces.shells.find((s) => s.id === props.leaf.shellId)
  return shell?.name ?? '终端'
})

const showPending = computed(() => props.leaf.status === 'pending' && !props.leaf.sessionId)
const showExited = computed(() => props.leaf.status === 'exited' || props.leaf.status === 'error')

function initTerminal() {
  if (!host.value || term) return
  term = new Terminal({
    fontFamily: "'Cascadia Mono', 'JetBrains Mono', Consolas, 'Courier New', monospace",
    fontSize: 13,
    lineHeight: 1.25,
    cursorBlink: true,
    scrollback: 8000,
    allowProposedApi: true,
    theme: xtermTheme(layout.theme === 'dark'),
  })
  fitAddon = new FitAddon()
  term.loadAddon(fitAddon)
  term.registerLinkProvider(createTerminalLinkProvider(term, openTarget))
  term.open(host.value)
  setupCompositionFix(term)

  try {
    webglAddon = new WebglAddon()
    webglAddon.onContextLoss(() => {
      webglAddon?.dispose()
      webglAddon = null
    })
    term.loadAddon(webglAddon)
  } catch {
    webglAddon = null
    // WebGL 不可用时 xterm 自动退回 DOM 渲染
  }

  term.onData((data) => {
    inputBuffer += data
    if (!inputTimer) inputTimer = window.setTimeout(flushInput, 8)
  })

  term.attachCustomKeyEventHandler((event) => {
    if (event.type !== 'keydown') return true
    if (event.ctrlKey && event.shiftKey && event.code === 'KeyC') {
      const selection = term?.getSelection()
      if (selection) void navigator.clipboard.writeText(selection).catch(() => {})
      return false
    }
    if (event.ctrlKey && event.shiftKey && event.code === 'KeyV') {
      void pasteFromClipboard()
      return false
    }
    return true
  })

  resizeObserver = new ResizeObserver(() => scheduleFit())
  resizeObserver.observe(host.value)
}

// xterm 的 IME 组合串（composition-view）默认 nowrap 且定位在光标处，
// 长句会向右溢出屏幕且不换行：这里允许换行，并在接近右缘时按剩余空间收窄
function setupCompositionFix(t: Terminal) {
  const textarea = t.textarea
  if (!textarea) return
  const getView = () => host.value?.querySelector<HTMLElement>('.composition-view') ?? null
  const clamp = () => {
    const view = getView()
    const hostEl = host.value
    if (!view || !hostEl) return
    view.style.maxWidth = ''
    const hostRect = hostEl.getBoundingClientRect()
    const viewRect = view.getBoundingClientRect()
    const rightLimit = hostRect.right - 4
    if (viewRect.right > rightLimit) {
      const avail = rightLimit - viewRect.left
      if (avail > 60) view.style.maxWidth = `${avail}px`
    }
  }
  const scheduleClamp = () => requestAnimationFrame(clamp)
  textarea.addEventListener('compositionstart', scheduleClamp)
  textarea.addEventListener('compositionupdate', scheduleClamp)
  textarea.addEventListener('compositionend', () => {
    const view = getView()
    if (view) view.style.maxWidth = ''
  })
}

function openTarget(target: string) {
  void rpc.invoke('system.openExternal', { target }).catch((error) => {
    const message = error instanceof Error ? error.message : String(error)
    ElMessage.warning(`无法打开 ${target}：${message}`)
  })
}

function flushInput() {
  inputTimer = 0
  const data = inputBuffer
  inputBuffer = ''
  if (!data) return
  const sessionId = props.leaf.sessionId
  if (!sessionId) {
    // 会话还没创建好：稍后重试，避免丢掉早期输入
    inputBuffer = data + inputBuffer
    inputTimer = window.setTimeout(flushInput, 40)
    return
  }
  void rpc.invoke('terminal.write', { sessionId, data: utf8ToBase64(data) }).catch(() => {})
}

function scheduleFit(immediate = false) {
  if (resizeTimer) {
    if (!immediate) return
    window.clearTimeout(resizeTimer)
  }
  resizeTimer = window.setTimeout(
    () => {
      resizeTimer = 0
      doFit()
    },
    immediate ? 0 : 50,
  )
}

function doFit() {
  if (disposed || !term || !fitAddon || !host.value) return
  const rect = host.value.getBoundingClientRect()
  if (rect.width < 24 || rect.height < 24) return
  try {
    fitAddon.fit()
  } catch {
    return
  }
  const cols = term.cols
  const rows = term.rows
  if (cols === lastCols && rows === lastRows) return
  lastCols = cols
  lastRows = rows
  const sessionId = props.leaf.sessionId
  if (sessionId) {
    void rpc.invoke('terminal.resize', { sessionId, cols, rows }).catch(() => {})
  }
}

async function spawn() {
  if (!term || disposed) return
  await nextTick()
  doFit()
  const cols = term.cols || 80
  const rows = term.rows || 24
  lastCols = cols
  lastRows = rows
  const claude = props.leaf.command
    ? prepareClaudeCommand(props.leaf.command, props.leaf.claudeSessionId, !!props.leaf.restored)
    : null
  try {
    const info = await rpc.invoke('terminal.create', {
      workspaceId: props.workspaceId,
      shellId: props.leaf.shellId,
      cols,
      rows,
      command: claude?.command || props.leaf.command || undefined,
      title: props.leaf.title || undefined,
    })
    if (disposed) {
      void rpc.invoke('terminal.close', { sessionId: info.sessionId }).catch(() => {})
      return
    }
    if (claude?.mode === 'new' && claude.sessionId) {
      terminals.setClaudeSession(props.leaf.id, claude.sessionId)
    }
    terminals.setSession(props.leaf.id, info)
    unregister?.()
    unregister = registerTerminalWriter(info.sessionId, (bytes) => {
      term?.write(bytes)
    })
    scheduleFit(true)
  } catch (error) {
    terminals.setPaneError(props.leaf.id, error instanceof Error ? error.message : String(error))
  }
}

function restart() {
  terminals.restartPane(props.workspaceId, props.leaf.id)
}

async function renameTerminal() {
  try {
    const result = await ElMessageBox.prompt('终端名称', '重命名终端', {
      inputValue: title.value,
      confirmButtonText: '保存',
      cancelButtonText: '取消',
    })
    terminals.renamePane(props.workspaceId, props.leaf.id, result.value)
  } catch {
    // 取消
  }
}

function openMenu(event: MouseEvent) {
  menuHasSelection.value = !!term?.hasSelection()
  menu.value = { x: event.clientX, y: event.clientY }
}

function closeMenu() {
  menu.value = null
}

function copySelection() {
  const selection = term?.getSelection()
  if (selection) void navigator.clipboard.writeText(selection).catch(() => {})
  term?.focus()
}

/** 当前终端是否运行 Claude Code（启动命令是 claude，或已绑定 Claude 会话）。 */
function isClaudePane(): boolean {
  return !!props.leaf.claudeSessionId || isClaudeCommand(props.leaf.command)
}

/** 剪贴板里有图片时，Claude Code 用 Alt+V 粘贴图片；否则按文本粘贴。 */
async function pasteFromClipboard() {
  term?.focus()
  let text = ''
  try {
    text = await navigator.clipboard.readText()
  } catch {
    text = ''
  }
  if (text) {
    term?.paste(text)
    return
  }
  if (isClaudePane()) {
    const hasImage = await rpc
      .invoke('system.clipboardHasImage')
      .then((result) => result.hasImage)
      .catch(() => false)
    if (hasImage) {
      // Alt+V 在 xterm 中对应 ESC 前缀 + v，Claude Code 借此读取剪贴板图片
      term?.input('\x1bv', true)
    }
  }
}

function pasteClipboard() {
  void pasteFromClipboard()
}

function selectAll() {
  term?.selectAll()
  term?.focus()
}

function clearScreen() {
  term?.clear()
  term?.focus()
}

function hasPathDrag(event: DragEvent): boolean {
  const types = event.dataTransfer?.types
  return !!types && Array.from(types).includes('application/x-termdeck-path')
}

function onDragOver(event: DragEvent) {
  if (!hasPathDrag(event)) return
  event.preventDefault()
  if (event.dataTransfer) event.dataTransfer.dropEffect = 'copy'
  dragOver.value = true
}

function onDragLeave(event: DragEvent) {
  if (!dragOver.value) return
  const related = event.relatedTarget as Node | null
  if (related && (event.currentTarget as HTMLElement).contains(related)) return
  dragOver.value = false
}

function onDrop(event: DragEvent) {
  if (!hasPathDrag(event)) return
  event.preventDefault()
  dragOver.value = false
  const raw = event.dataTransfer?.getData('application/x-termdeck-path')
  if (!raw) return
  try {
    const data = JSON.parse(raw) as { path?: string; isDir?: boolean }
    if (data.path) insertPath(data.path)
  } catch {
    // 忽略无法解析的拖拽数据
  }
}

function insertPath(path: string) {
  let text = path.replace(/\/+$/, '')
  if (/[\s"'&|<>^()$`;]/.test(text)) text = `"${text}"`
  text += ' '
  if (term) {
    term.paste(text)
    term.focus()
    return
  }
  const sessionId = props.leaf.sessionId
  if (!sessionId) return
  void rpc.invoke('terminal.write', { sessionId, data: utf8ToBase64(text) }).catch(() => {})
}

watch(
  () => props.leaf.sessionId,
  (sessionId, oldSessionId) => {
    if (!sessionId && oldSessionId && props.leaf.status === 'pending') {
      term?.reset()
      unregister?.()
      unregister = null
      void spawn()
    }
  },
)

watch(
  () => layout.theme,
  (theme) => {
    if (term) term.options.theme = xtermTheme(theme === 'dark')
  },
)

watch(
  () => props.focused,
  (focused) => {
    if (focused) nextTick(() => scheduleFit(true))
  },
)

onMounted(() => {
  initTerminal()
  if (!props.leaf.sessionId && props.leaf.status === 'pending') {
    void spawn()
  } else if (props.leaf.sessionId) {
    unregister = registerTerminalWriter(props.leaf.sessionId, (bytes) => term?.write(bytes))
  }
})

onBeforeUnmount(() => {
  disposed = true
  if (inputTimer) window.clearTimeout(inputTimer)
  if (resizeTimer) window.clearTimeout(resizeTimer)
  unregister?.()
  unregister = null
  resizeObserver?.disconnect()
  resizeObserver = null
  webglAddon?.dispose()
  webglAddon = null
  term?.dispose()
  term = null
})
</script>

<template>
  <div
    class="term-pane"
    :class="{ focused, 'drag-over': dragOver }"
    @mousedown="emit('focus', leaf.id)"
    @contextmenu.capture.prevent="openMenu"
    @dragover="onDragOver"
    @dragleave="onDragLeave"
    @drop="onDrop"
  >
    <div class="pane-bar">
      <span class="pane-title ellipsis">{{ title }}</span>
      <span class="pane-actions">
        <button class="pane-btn" title="左右分屏 (Ctrl+Shift+5)" @click.stop="emit('split', { paneId: leaf.id, dir: 'row' })">
          <svg width="12" height="12" viewBox="0 0 12 12">
            <rect x="1" y="1.5" width="10" height="9" rx="1" fill="none" stroke="currentColor" />
            <path d="M6 1.5v9" stroke="currentColor" />
          </svg>
        </button>
        <button class="pane-btn" title="上下分屏 (Ctrl+Shift+')" @click.stop="emit('split', { paneId: leaf.id, dir: 'col' })">
          <svg width="12" height="12" viewBox="0 0 12 12">
            <rect x="1" y="1.5" width="10" height="9" rx="1" fill="none" stroke="currentColor" />
            <path d="M1 6h10" stroke="currentColor" />
          </svg>
        </button>
        <button class="pane-btn" title="关闭窗格" @click.stop="terminals.closePane(workspaceId, leaf.id)">
          <svg width="12" height="12" viewBox="0 0 12 12">
            <path d="M2.5 2.5l7 7M9.5 2.5l-7 7" stroke="currentColor" stroke-width="1.2" />
          </svg>
        </button>
      </span>
    </div>
    <div class="pane-body">
      <div ref="host" class="term-host"></div>
      <div v-if="dragOver" class="drop-hint">释放以插入文件路径</div>
      <div v-if="showPending" class="term-pending">正在启动终端…</div>
      <div v-if="showExited" class="term-overlay">
        <template v-if="leaf.status === 'error'">
          <span class="overlay-text error">启动失败：{{ leaf.error }}</span>
        </template>
        <template v-else>
          <span class="overlay-text">进程已退出（代码 {{ leaf.exitCode ?? 0 }}）</span>
        </template>
        <button class="overlay-btn primary" @click.stop="restart">重新启动</button>
        <button class="overlay-btn" @click.stop="terminals.closePane(workspaceId, leaf.id)">关闭窗格</button>
      </div>
    </div>
    <ContextMenu
      v-if="menu"
      :x="menu.x"
      :y="menu.y"
      :items="[
        { label: '复制', disabled: !menuHasSelection, action: copySelection },
        { label: '粘贴', action: pasteClipboard },
        { label: '全选', action: selectAll },
        { label: '清空屏幕', action: clearScreen },
        { separator: true },
        { label: '重新启动', disabled: leaf.status === 'pending', action: restart },
        { label: '重命名终端', action: () => void renameTerminal() },
        { label: '关闭窗格', danger: true, action: () => terminals.closePane(workspaceId, leaf.id) },
      ]"
      @close="closeMenu"
    />
  </div>
</template>

<style scoped>
.term-pane {
  display: flex;
  flex-direction: column;
  width: 100%;
  height: 100%;
  min-width: 0;
  min-height: 0;
  background: var(--terminal-bg);
  border: none;
}
.term-pane.drag-over {
  border-color: var(--accent);
}
.drop-hint {
  position: absolute;
  inset: 0;
  z-index: 5;
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--accent-soft);
  border: 1px dashed var(--accent);
  color: var(--text);
  font-size: 12.5px;
  pointer-events: none;
}
.pane-bar {
  height: 24px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 0 4px 0 10px;
  background: var(--bg-panel-2);
  border-bottom: 1px solid var(--border-subtle);
  font-size: 11.5px;
  color: var(--text-muted);
}
.pane-title {
  min-width: 0;
  flex: 1;
}
.pane-actions {
  display: flex;
  gap: 1px;
  opacity: 0.55;
}
.term-pane:hover .pane-actions,
.term-pane.focused .pane-actions {
  opacity: 1;
}
.pane-btn {
  width: 22px;
  height: 20px;
  border: none;
  border-radius: 4px;
  background: transparent;
  color: var(--text-dim);
  display: inline-flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
  padding: 0;
}
.pane-btn:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.pane-body {
  position: relative;
  flex: 1;
  min-height: 0;
  min-width: 0;
  overflow: hidden;
}
.term-host {
  position: absolute;
  inset: 0;
  padding: 4px 0 0 6px;
}
.term-host :deep(.xterm) {
  height: 100%;
}
/* IME 组合串允许换行（覆盖 xterm 默认的 nowrap） */
.term-host :deep(.composition-view) {
  white-space: pre-wrap;
  word-break: break-all;
  line-height: 1.25;
}
.term-pending {
  position: absolute;
  inset: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  color: var(--text-muted);
  font-size: 12px;
  pointer-events: none;
}
.term-overlay {
  position: absolute;
  left: 50%;
  bottom: 18px;
  transform: translateX(-50%);
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 8px 12px;
  background: var(--bg-overlay);
  border: 1px solid var(--border-strong);
  border-radius: 10px;
  box-shadow: 0 8px 24px var(--shadow);
  font-size: 12.5px;
  max-width: 90%;
}
.overlay-text {
  color: var(--text-dim);
  white-space: nowrap;
}
.overlay-text.error {
  color: var(--red-text);
  white-space: normal;
}
.overlay-btn {
  border: 1px solid var(--border-strong);
  background: transparent;
  color: var(--text);
  border-radius: 6px;
  padding: 4px 10px;
  font-size: 12px;
  cursor: pointer;
  white-space: nowrap;
}
.overlay-btn:hover {
  background: var(--bg-hover);
}
.overlay-btn.primary {
  background: var(--btn-primary);
  border-color: var(--btn-primary);
  color: var(--on-accent);
}
.overlay-btn.primary:hover {
  background: var(--btn-primary-hover);
}
</style>
