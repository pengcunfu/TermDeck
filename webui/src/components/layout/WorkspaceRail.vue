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

function initial(name: string): string {
  return (name || '?').trim().slice(0, 1).toUpperCase()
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
    <div class="rail-list">
      <div
        v-for="ws in workspaces.workspaces"
        :key="ws.id"
        class="ws-item"
        :class="{ active: ws.id === workspaces.activeId }"
        :title="`${ws.name}\n${ws.path}`"
        @click="workspaces.setActive(ws.id)"
        @contextmenu.prevent="openMenu($event, ws)"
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
