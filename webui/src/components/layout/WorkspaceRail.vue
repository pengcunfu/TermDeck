<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { useWorkspacesStore } from '@/stores/workspaces'
import { useTerminalsStore } from '@/stores/terminals'
import { useFilesStore } from '@/stores/files'
import { useGitStore } from '@/stores/git'
import type { Workspace } from '@/bridge/contracts'

const workspaces = useWorkspacesStore()
const terminals = useTerminalsStore()
const files = useFilesStore()
const git = useGitStore()

const railListRef = ref<HTMLElement | null>(null)
const rowsPerColumn = ref(1)
let listResizeObserver: ResizeObserver | null = null

const ITEM_SIZE = 40
const ITEM_GAP = 8
const RAIL_PADDING_X = 6

const columnCount = computed(() =>
  Math.max(1, Math.ceil(workspaces.workspaces.length / Math.max(1, rowsPerColumn.value))),
)
const railWidth = computed(() => {
  const columns = columnCount.value
  return Math.max(
    ITEM_SIZE + RAIL_PADDING_X * 2 + 1,
    columns * ITEM_SIZE + (columns - 1) * ITEM_GAP + RAIL_PADDING_X * 2 + 1,
  )
})

function measureRows() {
  const el = railListRef.value
  if (!el) return
  const height = el.clientHeight
  const rows = Math.max(1, Math.floor((height + ITEM_GAP) / (ITEM_SIZE + ITEM_GAP)))
  rowsPerColumn.value = rows
}

const menu = reactive({ visible: false, x: 0, y: 0, workspaceId: '' })
const iconEditor = reactive({
  visible: false,
  workspaceId: '',
  icon: '',
  color: '#4c8dff',
  saving: false,
})
const drag = reactive({
  id: '',
  targetId: '',
  pos: '' as '' | 'before' | 'after' | 'end',
})
let suppressClick = false

const iconPresets = [
  '🚀', '💻', '🧩', '📦', '🛠️', '🎨', '📝', '📚',
  '🐛', '🔧', '⚙️', '🌐', '🗄️', '🧪', '📊', '🔍',
  '💡', '🧠', '🏠', '⭐', '🔥', '🌱', '🎮', '📱',
  '🖥️', '🔒', '☁️', '🧰', '📁', '🎯', '🧭', '⚡',
]
const colorPresets = [
  '#4c8dff', '#3fb950', '#d29922', '#a371f7',
  '#f778ba', '#39c5cf', '#f85149', '#e3853a',
]

function initial(name: string): string {
  return (name || '?').trim().slice(0, 1).toUpperCase()
}

function normalizeIcon(raw: string): string {
  const trimmed = (raw || '').trim()
  if (!trimmed) return ''
  try {
    const Segmenter = (Intl as unknown as {
      Segmenter?: new (locale: string, options: { granularity: 'grapheme' }) => {
        segment(input: string): Iterable<{ segment: string }>
      }
    }).Segmenter
    if (Segmenter) {
      const segments = Array.from(new Segmenter('zh', { granularity: 'grapheme' }).segment(trimmed), (s) => s.segment)
      return segments.slice(0, 4).join('')
    }
  } catch {
    // 退化为按码点截断
  }
  return Array.from(trimmed).slice(0, 4).join('')
}

function claudeLabel(wsId: string): string {
  switch (terminals.workspaceClaudeState(wsId)) {
    case 'running':
      return 'Claude Code 运行中'
    case 'attention':
      return 'Claude Code 需要确认'
    case 'done':
      return 'Claude Code 运行完成'
    default:
      return ''
  }
}

function wsTitle(ws: Workspace): string {
  const status = claudeLabel(ws.id)
  return `${ws.name}\n${ws.path}${status ? `\n${status}` : ''}`
}

function onDragStart(event: DragEvent, ws: Workspace) {
  drag.id = ws.id
  drag.targetId = ''
  drag.pos = ''
  suppressClick = true
  closeMenu()
  if (event.dataTransfer) {
    event.dataTransfer.effectAllowed = 'move'
    // WebView2 必须写入数据才会开始拖拽
    event.dataTransfer.setData('text/plain', ws.id)
  }
}

function onDragOver(event: DragEvent, ws: Workspace) {
  if (!drag.id) return
  event.preventDefault()
  if (event.dataTransfer) event.dataTransfer.dropEffect = 'move'
  if (ws.id === drag.id) {
    drag.targetId = ''
    drag.pos = ''
    return
  }
  const rect = (event.currentTarget as HTMLElement).getBoundingClientRect()
  const before = event.clientY < rect.top + rect.height / 2
  drag.targetId = ws.id
  drag.pos = before ? 'before' : 'after'
}

function onListDragOver(event: DragEvent) {
  if (!drag.id) return
  event.preventDefault()
  if (event.dataTransfer) event.dataTransfer.dropEffect = 'move'
  drag.targetId = ''
  drag.pos = 'end'
}

function resetDrag() {
  drag.id = ''
  drag.targetId = ''
  drag.pos = ''
}

function computeOrder(): string[] | null {
  const current = workspaces.workspaces.map((w) => w.id)
  if (!drag.id || !current.includes(drag.id)) return null
  const rest = current.filter((id) => id !== drag.id)
  if (!drag.targetId) return [...rest, drag.id]
  const targetIdx = rest.indexOf(drag.targetId)
  if (targetIdx < 0) return null
  const insertAt = drag.pos === 'before' ? targetIdx : targetIdx + 1
  rest.splice(insertAt, 0, drag.id)
  return rest
}

async function onDrop(event: DragEvent) {
  if (!drag.id) return
  const ids = computeOrder()
  const prev = workspaces.workspaces.slice()
  resetDrag()
  if (!ids) return
  if (ids.every((id, index) => id === prev[index]?.id)) return
  // 先本地重排保证跟手，失败再回滚
  const byId = new Map(prev.map((w) => [w.id, w]))
  workspaces.workspaces = ids.map((id) => byId.get(id)!).filter(Boolean)
  try {
    await workspaces.reorder(ids)
  } catch (error) {
    workspaces.workspaces = prev
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

function onDragEnd() {
  resetDrag()
  // 拖拽结束后浏览器可能补发一次 click，短暂忽略
  window.setTimeout(() => {
    suppressClick = false
  }, 0)
}

function onItemClick(id: string) {
  if (suppressClick) return
  workspaces.setActive(id)
}

async function addWorkspace() {
  try {
    const ws = await workspaces.addFromFolder()
    if (!ws) return
    terminals.ensure(ws.id)
    workspaces.setActive(ws.id)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

function openMenu(event: MouseEvent, ws: Workspace) {
  menu.visible = true
  menu.x = event.clientX
  menu.y = event.clientY
  menu.workspaceId = ws.id
}

function closeMenu() {
  menu.visible = false
}

function openIconEditor() {
  const ws = workspaces.workspaces.find((w) => w.id === menu.workspaceId)
  closeMenu()
  if (!ws) return
  iconEditor.workspaceId = ws.id
  iconEditor.icon = ws.icon || ''
  iconEditor.color = ws.color || '#4c8dff'
  iconEditor.visible = true
}

async function saveIcon() {
  const ws = workspaces.workspaces.find((w) => w.id === iconEditor.workspaceId)
  if (!ws) {
    iconEditor.visible = false
    return
  }
  const icon = normalizeIcon(iconEditor.icon)
  if ((ws.icon || '') === icon && (ws.color || '#4c8dff') === iconEditor.color) {
    iconEditor.visible = false
    return
  }
  iconEditor.saving = true
  try {
    await workspaces.update(ws.id, { icon, color: iconEditor.color })
    iconEditor.visible = false
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  } finally {
    iconEditor.saving = false
  }
}

async function startRename() {
  const ws = workspaces.workspaces.find((w) => w.id === menu.workspaceId)
  closeMenu()
  if (!ws) return
  try {
    const result = await ElMessageBox.prompt('工作空间名称', '重命名', {
      inputValue: ws.name,
      confirmButtonText: '保存',
      cancelButtonText: '取消',
      inputValidator: (value) => (value && value.trim() ? true : '名称不能为空'),
    })
    await workspaces.update(ws.id, { name: result.value.trim() })
  } catch {
    // 取消
  }
}

async function removeWorkspace() {
  const ws = workspaces.workspaces.find((w) => w.id === menu.workspaceId)
  closeMenu()
  if (!ws) return
  try {
    await ElMessageBox.confirm(
      `移除工作空间「${ws.name}」？不会删除磁盘上的文件，但会关闭该工作空间的所有终端。`,
      '移除工作空间',
      { confirmButtonText: '移除', cancelButtonText: '取消', type: 'warning' },
    )
  } catch {
    return
  }
  try {
    terminals.dropWorkspace(ws.id)
    delete files.byWorkspace[ws.id]
    delete git.byWorkspace[ws.id]
    await workspaces.remove(ws.id)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

onMounted(() => {
  window.addEventListener('mousedown', closeMenu)
  measureRows()
  if (railListRef.value) {
    listResizeObserver = new ResizeObserver(measureRows)
    listResizeObserver.observe(railListRef.value)
  }
})
onBeforeUnmount(() => {
  window.removeEventListener('mousedown', closeMenu)
  listResizeObserver?.disconnect()
  listResizeObserver = null
})
</script>

<template>
  <aside class="rail" :style="{ width: railWidth + 'px' }">
    <div
      ref="railListRef"
      class="rail-list"
      :style="{ gridTemplateRows: `repeat(${rowsPerColumn}, ${ITEM_SIZE}px)` }"
      @dragover="onListDragOver"
      @drop.prevent="onDrop"
    >
      <div
        v-for="(ws, index) in workspaces.workspaces"
        :key="ws.id"
        class="ws-item"
        :class="{
          active: ws.id === workspaces.activeId,
          dragging: drag.id === ws.id,
          'drop-before': drag.id && drag.targetId === ws.id && drag.pos === 'before',
          'drop-after':
            drag.id &&
            ((drag.targetId === ws.id && drag.pos === 'after') ||
              (!drag.targetId && drag.pos === 'end' && index === workspaces.workspaces.length - 1)),
        }"
        :title="wsTitle(ws)"
        draggable="true"
        @click="onItemClick(ws.id)"
        @contextmenu.prevent="openMenu($event, ws)"
        @dragstart="onDragStart($event, ws)"
        @dragover.stop="onDragOver($event, ws)"
        @drop.prevent.stop="onDrop"
        @dragend="onDragEnd"
      >
        <span class="avatar" :class="{ emoji: !!ws.icon }" :style="{ background: ws.color || '#4c8dff' }">{{
          ws.icon || initial(ws.name)
        }}</span>
        <span
          v-if="terminals.workspaceClaudeState(ws.id)"
          class="ws-claude-badge"
          :class="terminals.workspaceClaudeState(ws.id)"
        >
          <template v-if="terminals.workspaceClaudeState(ws.id) === 'attention'">!</template>
          <template v-else-if="terminals.workspaceClaudeState(ws.id) === 'done'">✓</template>
        </span>
      </div>
    </div>
    <button class="add-btn" title="添加项目文件夹" @click="addWorkspace">
      <svg width="16" height="16" viewBox="0 0 16 16">
        <path d="M8 2v12M2 8h12" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" />
      </svg>
    </button>

    <div v-if="menu.visible" class="ctx-menu" :style="{ left: menu.x + 'px', top: menu.y + 'px' }" @mousedown.stop>
      <button @click="openIconEditor">设置图标</button>
      <button @click="startRename">重命名</button>
      <button class="danger" @click="removeWorkspace">移除工作空间</button>
    </div>

    <el-dialog
      v-model="iconEditor.visible"
      title="工作空间图标"
      width="400px"
      append-to-body
      :close-on-click-modal="true"
    >
      <div class="icon-editor">
        <div class="icon-preview-row">
          <span
            class="avatar preview"
            :class="{ emoji: !!normalizeIcon(iconEditor.icon) }"
            :style="{ background: iconEditor.color || '#4c8dff' }"
            >{{
              normalizeIcon(iconEditor.icon) ||
              initial(workspaces.workspaces.find((w) => w.id === iconEditor.workspaceId)?.name || '?')
            }}</span
          >
          <div class="icon-preview-info">
            <div class="icon-preview-name">
              {{ workspaces.workspaces.find((w) => w.id === iconEditor.workspaceId)?.name || '' }}
            </div>
            <div class="icon-preview-hint">未设置图标时显示名称首字母</div>
          </div>
        </div>

        <div class="editor-label">选择图标</div>
        <div class="icon-grid">
          <button
            v-for="item in iconPresets"
            :key="item"
            type="button"
            class="icon-cell"
            :class="{ selected: normalizeIcon(iconEditor.icon) === item }"
            @click="iconEditor.icon = item"
          >
            {{ item }}
          </button>
        </div>
        <div class="icon-custom-row">
          <input
            v-model="iconEditor.icon"
            class="icon-input"
            type="text"
            maxlength="16"
            placeholder="自定义 emoji 或短文字"
            @keyup.enter="saveIcon"
          />
          <button type="button" class="ghost-btn" @click="iconEditor.icon = ''">使用首字母</button>
        </div>

        <div class="editor-label">背景颜色</div>
        <div class="color-row">
          <button
            v-for="item in colorPresets"
            :key="item"
            type="button"
            class="color-cell"
            :class="{ selected: iconEditor.color.toLowerCase() === item }"
            :style="{ background: item }"
            :title="item"
            @click="iconEditor.color = item"
          />
          <label class="color-custom" title="自定义颜色">
            <input v-model="iconEditor.color" type="color" />
            <span :style="{ background: iconEditor.color }" />
          </label>
        </div>
      </div>
      <template #footer>
        <button type="button" class="dialog-btn" @click="iconEditor.visible = false">取消</button>
        <button type="button" class="dialog-btn primary" :disabled="iconEditor.saving" @click="saveIcon">
          {{ iconEditor.saving ? '保存中…' : '保存' }}
        </button>
      </template>
    </el-dialog>
  </aside>
</template>

<style scoped>
.rail {
  min-width: 53px;
  box-sizing: border-box;
  background: var(--bg-activity);
  border-right: 1px solid var(--border-subtle);
  display: flex;
  flex-direction: column;
  align-items: center;
  padding: 8px 6px;
  gap: 8px;
  flex-shrink: 0;
  position: relative;
}
.rail-list {
  display: grid;
  grid-auto-flow: column;
  grid-auto-columns: 40px;
  gap: 8px;
  justify-content: center;
  align-content: start;
  flex: 1;
  min-height: 0;
  width: 100%;
  overflow: hidden;
}
.ws-item {
  position: relative;
  width: 40px;
  height: 40px;
  border-radius: 10px;
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
  flex-shrink: 0;
}
.ws-item:hover {
  background: rgba(128, 128, 128, 0.2);
}
.ws-item.dragging {
  opacity: 0.35;
  cursor: grabbing;
}
.ws-item.drop-before::before,
.ws-item.drop-after::after {
  content: '';
  position: absolute;
  left: 5px;
  right: 5px;
  height: 2px;
  border-radius: 1px;
  background: var(--accent);
  pointer-events: none;
}
.ws-item.drop-before::before {
  top: 1px;
}
.ws-item.drop-after::after {
  bottom: 1px;
}
.avatar {
  width: 30px;
  height: 30px;
  border-radius: 8px;
  color: #fff;
  font-weight: 700;
  font-size: 13px;
  display: flex;
  align-items: center;
  justify-content: center;
  opacity: 0.85;
}
.avatar.emoji {
  font-weight: 400;
  font-size: 17px;
  line-height: 1;
  font-family: 'Segoe UI Emoji', 'Apple Color Emoji', 'Noto Color Emoji', sans-serif;
}
.ws-item.active .avatar {
  opacity: 1;
  box-shadow: 0 0 0 2px var(--bg-activity), 0 0 0 3.5px var(--accent);
}
.ws-claude-badge {
  position: absolute;
  top: 0;
  right: 0;
  min-width: 14px;
  height: 14px;
  padding: 0 3px;
  border-radius: 999px;
  border: 1.5px solid var(--bg-activity);
  box-sizing: content-box;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  font-size: 9px;
  font-weight: 700;
  line-height: 1;
  color: #fff;
  pointer-events: none;
}
.ws-claude-badge.running {
  background: var(--icon-blue);
  animation: ws-badge-pulse 1.1s ease-in-out infinite;
}
.ws-claude-badge.attention {
  background: var(--yellow);
  color: #1f1f1f;
  animation: ws-badge-pulse 0.9s ease-in-out infinite;
}
.ws-claude-badge.done {
  background: var(--green);
}
@keyframes ws-badge-pulse {
  0%,
  100% {
    opacity: 1;
  }
  50% {
    opacity: 0.45;
  }
}
.add-btn {
  width: 34px;
  height: 34px;
  border-radius: 9px;
  border: 1px dashed var(--border-strong);
  background: transparent;
  color: var(--text-dim);
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
  flex-shrink: 0;
}
.add-btn:hover {
  color: var(--accent-hover);
  border-color: var(--accent);
  background: var(--accent-soft);
}
.ctx-menu {
  position: fixed;
  z-index: 3000;
  min-width: 150px;
  background: var(--bg-panel-2);
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  padding: 4px;
  box-shadow: 0 10px 28px var(--shadow);
}
.ctx-menu button {
  display: block;
  width: 100%;
  text-align: left;
  border: none;
  background: transparent;
  color: var(--text);
  padding: 7px 10px;
  border-radius: 5px;
  font-size: 12.5px;
  cursor: pointer;
}
.ctx-menu button:hover {
  background: var(--bg-hover);
}
.ctx-menu button.danger:hover {
  background: var(--danger-soft);
  color: var(--red-text);
}
.icon-editor {
  display: flex;
  flex-direction: column;
  gap: 10px;
}
.icon-preview-row {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 10px 12px;
  border-radius: 10px;
  background: var(--bg-panel-2);
  border: 1px solid var(--border-subtle);
}
.avatar.preview {
  width: 40px;
  height: 40px;
  border-radius: 10px;
  font-size: 16px;
  opacity: 1;
  flex-shrink: 0;
}
.avatar.preview.emoji {
  font-size: 22px;
}
.icon-preview-info {
  min-width: 0;
}
.icon-preview-name {
  font-size: 13px;
  font-weight: 600;
  color: var(--text);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.icon-preview-hint {
  margin-top: 2px;
  font-size: 11.5px;
  color: var(--text-dim);
}
.editor-label {
  font-size: 12px;
  color: var(--text-dim);
  margin-top: 2px;
}
.icon-grid {
  display: grid;
  grid-template-columns: repeat(8, 1fr);
  gap: 4px;
}
.icon-cell {
  width: 100%;
  aspect-ratio: 1;
  border: 1px solid transparent;
  border-radius: 7px;
  background: transparent;
  font-size: 17px;
  line-height: 1;
  cursor: pointer;
  display: flex;
  align-items: center;
  justify-content: center;
  font-family: 'Segoe UI Emoji', 'Apple Color Emoji', 'Noto Color Emoji', sans-serif;
}
.icon-cell:hover {
  background: var(--bg-hover);
}
.icon-cell.selected {
  background: var(--accent-soft);
  border-color: var(--accent);
}
.icon-custom-row {
  display: flex;
  gap: 8px;
}
.icon-input {
  flex: 1;
  min-width: 0;
  height: 30px;
  padding: 0 9px;
  border-radius: 6px;
  border: 1px solid var(--border-strong);
  background: var(--bg-input, var(--bg-panel-2));
  color: var(--text);
  font-size: 12.5px;
  outline: none;
}
.icon-input:focus {
  border-color: var(--accent);
}
.ghost-btn {
  height: 30px;
  padding: 0 10px;
  border-radius: 6px;
  border: 1px solid var(--border-strong);
  background: transparent;
  color: var(--text);
  font-size: 12px;
  cursor: pointer;
  white-space: nowrap;
}
.ghost-btn:hover {
  background: var(--bg-hover);
}
.color-row {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-wrap: wrap;
}
.color-cell {
  width: 24px;
  height: 24px;
  border-radius: 7px;
  border: 2px solid transparent;
  cursor: pointer;
  padding: 0;
  outline: none;
}
.color-cell.selected {
  border-color: var(--text);
  box-shadow: 0 0 0 1px var(--bg-panel-2) inset;
}
.color-custom {
  position: relative;
  width: 24px;
  height: 24px;
  border-radius: 7px;
  overflow: hidden;
  border: 1px dashed var(--border-strong);
  cursor: pointer;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
}
.color-custom input {
  position: absolute;
  inset: 0;
  width: 100%;
  height: 100%;
  opacity: 0;
  cursor: pointer;
  padding: 0;
  border: none;
}
.color-custom span {
  width: 16px;
  height: 16px;
  border-radius: 4px;
  pointer-events: none;
}
.dialog-btn {
  height: 30px;
  padding: 0 14px;
  margin-left: 8px;
  border-radius: 6px;
  border: 1px solid var(--border-strong);
  background: transparent;
  color: var(--text);
  font-size: 12.5px;
  cursor: pointer;
}
.dialog-btn:hover {
  background: var(--bg-hover);
}
.dialog-btn.primary {
  border-color: var(--accent);
  background: var(--accent);
  color: #fff;
}
.dialog-btn.primary:hover {
  background: var(--accent-hover);
}
.dialog-btn:disabled {
  opacity: 0.6;
  cursor: default;
}
</style>
