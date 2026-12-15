<script setup lang="ts">
import { onBeforeUnmount, onMounted, reactive } from 'vue'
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

const menu = reactive({ visible: false, x: 0, y: 0, workspaceId: '' })
const drag = reactive({
  id: '',
  targetId: '',
  pos: '' as '' | 'before' | 'after' | 'end',
})
let suppressClick = false

function initial(name: string): string {
  return (name || '?').trim().slice(0, 1).toUpperCase()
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

onMounted(() => window.addEventListener('mousedown', closeMenu))
onBeforeUnmount(() => window.removeEventListener('mousedown', closeMenu))
</script>

<template>
  <aside class="rail">
    <div
      class="rail-list"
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
        :title="`${ws.name}\n${ws.path}`"
        draggable="true"
        @click="onItemClick(ws.id)"
        @contextmenu.prevent="openMenu($event, ws)"
        @dragstart="onDragStart($event, ws)"
        @dragover.stop="onDragOver($event, ws)"
        @drop.prevent.stop="onDrop"
        @dragend="onDragEnd"
      >
        <span class="avatar" :style="{ background: ws.color || '#4c8dff' }">{{ initial(ws.name) }}</span>
        <span v-if="ws.id === workspaces.activeId" class="active-bar"></span>
      </div>
    </div>
    <button class="add-btn" title="添加项目文件夹" @click="addWorkspace">
      <svg width="16" height="16" viewBox="0 0 16 16">
        <path d="M8 2v12M2 8h12" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" />
      </svg>
    </button>

    <div v-if="menu.visible" class="ctx-menu" :style="{ left: menu.x + 'px', top: menu.y + 'px' }" @mousedown.stop>
      <button @click="startRename">重命名</button>
      <button class="danger" @click="removeWorkspace">移除工作空间</button>
    </div>
  </aside>
</template>

<style scoped>
.rail {
  width: 52px;
  background: var(--bg-activity);
  border-right: 1px solid var(--border-subtle);
  display: flex;
  flex-direction: column;
  align-items: center;
  padding: 8px 0;
  gap: 8px;
  flex-shrink: 0;
  position: relative;
}
.rail-list {
  display: flex;
  flex-direction: column;
  gap: 8px;
  overflow-y: auto;
  overflow-x: hidden;
  flex: 1;
  width: 100%;
  align-items: center;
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
.ws-item.active .avatar {
  opacity: 1;
  box-shadow: 0 0 0 2px var(--bg-activity), 0 0 0 3.5px var(--accent);
}
.active-bar {
  position: absolute;
  left: 0;
  top: 8px;
  bottom: 8px;
  width: 3px;
  border-radius: 2px;
  background: var(--accent);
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
</style>
