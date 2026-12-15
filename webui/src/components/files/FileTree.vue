<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { FileEntry } from '@/bridge/contracts'
import { useFilesStore } from '@/stores/files'
import { useWorkspacesStore } from '@/stores/workspaces'
import { dirname } from '@/utils/format'
import ContextMenu, { type ContextMenuItem } from '@/components/common/ContextMenu.vue'

const props = defineProps<{ workspaceId: string }>()
const files = useFilesStore()
const workspaces = useWorkspacesStore()

interface Listing {
  entries: FileEntry[]
  loading: boolean
  loaded: boolean
  truncated: boolean
  error: string
}

const listings = reactive<Record<string, Listing>>({})
const expanded = reactive<Record<string, boolean>>({})
const rootLoading = ref(true)
const draggingPath = ref('')
const menu = ref<{ x: number; y: number; entry?: FileEntry } | null>(null)

function ensureListing(path: string): Listing {
  if (!listings[path]) {
    listings[path] = { entries: [], loading: false, loaded: false, truncated: false, error: '' }
  }
  return listings[path]
}

async function loadDir(path: string, force = false) {
  const listing = ensureListing(path)
  if (listing.loading) return
  if (listing.loaded && !force) return
  listing.loading = true
  listing.error = ''
  try {
    const res = await rpc.invoke('files.list', { workspaceId: props.workspaceId, path })
    listing.entries = res.entries
    listing.truncated = res.truncated
    listing.loaded = true
  } catch (error) {
    listing.error = error instanceof Error ? error.message : String(error)
    if (force) {
      listing.entries = []
      listing.loaded = true
    }
  } finally {
    listing.loading = false
    if (path === '') rootLoading.value = false
  }
}

function toggleDir(entry: FileEntry) {
  if (expanded[entry.path]) {
    expanded[entry.path] = false
    return
  }
  expanded[entry.path] = true
  void loadDir(entry.path)
}

function openEntry(entry: FileEntry) {
  if (entry.isDir) {
    toggleDir(entry)
  } else {
    void files.openFile(props.workspaceId, entry.path)
  }
}

const rows = ref<{ entry: FileEntry; depth: number }[]>([])

function rebuildRows() {
  const out: { entry: FileEntry; depth: number }[] = []
  const walk = (dir: string, depth: number) => {
    const listing = listings[dir]
    if (!listing) return
    for (const entry of listing.entries) {
      out.push({ entry, depth })
      if (entry.isDir && expanded[entry.path]) walk(entry.path, depth + 1)
    }
  }
  walk('', 0)
  rows.value = out
}

// listings / expanded 变化后重建可见行
watch([listings, expanded], rebuildRows, { deep: true })
watch(
  () => Object.keys(listings).map((k) => listings[k].loaded).join(','),
  rebuildRows,
)

let refreshTimer = 0
watch(
  () => files.byWorkspace[props.workspaceId]?.treeVersion ?? 0,
  () => {
    if (refreshTimer) return
    refreshTimer = window.setTimeout(() => {
      refreshTimer = 0
      void refreshDirty()
    }, 120)
  },
)

async function refreshDirty() {
  const state = files.byWorkspace[props.workspaceId]
  if (!state) return
  const full = state.treeFullRefresh
  const dirs = [...state.dirtyDirs]
  files.ackTreeDirty(props.workspaceId)
  if (full) {
    await loadDir('', true)
    const expandedDirs = Object.keys(expanded).filter((p) => expanded[p])
    await Promise.all(expandedDirs.map((p) => loadDir(p, true)))
    return
  }
  for (const dir of dirs) {
    if (dir === '' || expanded[dir] || listings[dir]?.loaded) {
      await loadDir(dir, true)
    }
  }
}

function refresh() {
  void loadDir('', true)
  for (const p of Object.keys(expanded)) {
    if (expanded[p]) void loadDir(p, true)
  }
}

function revealRoot() {
  const ws = workspaces.active
  if (ws) void rpc.invoke('files.openExternal', { workspaceId: ws.id, path: '', mode: 'reveal' }).catch(() => {})
}

// ---------------- 右键菜单与文件操作 ----------------

function errMsg(error: unknown): string {
  return error instanceof Error ? error.message : String(error)
}

function joinRel(dir: string, name: string): string {
  return dir ? `${dir}/${name}` : name
}

function targetDir(entry?: FileEntry): string {
  if (!entry) return ''
  return entry.isDir ? entry.path : dirname(entry.path)
}

function fullPath(rel: string): string {
  const ws = workspaces.workspaces.find((w) => w.id === props.workspaceId) ?? workspaces.active
  const root = (ws?.path ?? '').replace(/[\\/]+$/, '')
  if (!rel) return root
  return root ? `${root}\\${rel.replace(/\//g, '\\')}` : rel
}

function canPaste(dir: string): boolean {
  const clip = files.clipboard
  if (!clip || clip.workspaceId !== props.workspaceId) return false
  if (clip.isDir && (dir === clip.path || dir.startsWith(clip.path + '/'))) return false
  return true
}

async function refreshDir(dir: string) {
  if (dir) expanded[dir] = true
  await loadDir(dir, true)
}

function forgetSubtree(path: string) {
  for (const key of Object.keys(expanded)) {
    if (key === path || key.startsWith(path + '/')) delete expanded[key]
  }
  for (const key of Object.keys(listings)) {
    if (key === path || key.startsWith(path + '/')) delete listings[key]
  }
}

async function promptName(title: string, label: string, initial = ''): Promise<string | null> {
  try {
    const result = await ElMessageBox.prompt(label, title, {
      inputValue: initial,
      confirmButtonText: '确定',
      cancelButtonText: '取消',
      inputValidator: (value: string) => {
        const name = (value ?? '').trim()
        if (!name) return '名称不能为空'
        if (name === '.' || name === '..') return '名称不合法'
        if (/[\\/:*?"<>|]/.test(name)) return '名称不能包含 \\ / : * ? " < > |'
        if (/[. ]$/.test(name)) return '名称不能以空格或点结尾'
        return true
      },
    })
    return result.value.trim()
  } catch {
    return null
  }
}

async function createFile(dir: string) {
  const name = await promptName('新建文件', '文件名', 'untitled.txt')
  if (!name) return
  try {
    const res = await rpc.invoke('files.createFile', {
      workspaceId: props.workspaceId,
      path: joinRel(dir, name),
    })
    await refreshDir(dir)
    void files.openFile(props.workspaceId, res.path)
  } catch (error) {
    ElMessage.error(errMsg(error))
  }
}

async function createDir(dir: string) {
  const name = await promptName('新建文件夹', '文件夹名', '新建文件夹')
  if (!name) return
  try {
    const res = await rpc.invoke('files.createDir', {
      workspaceId: props.workspaceId,
      path: joinRel(dir, name),
    })
    await refreshDir(dir)
    expanded[res.path] = true
    await loadDir(res.path)
  } catch (error) {
    ElMessage.error(errMsg(error))
  }
}

async function renameEntry(entry: FileEntry) {
  const newName = await promptName('重命名', '新名称', entry.name)
  if (!newName || newName === entry.name) return
  try {
    const res = await rpc.invoke('files.rename', {
      workspaceId: props.workspaceId,
      path: entry.path,
      newName,
    })
    if (res.path !== entry.path) {
      files.handlePathRenamed(props.workspaceId, entry.path, res.path)
      if (entry.isDir) forgetSubtree(entry.path)
    }
    await loadDir(dirname(entry.path), true)
  } catch (error) {
    ElMessage.error(errMsg(error))
  }
}

async function deleteEntry(entry: FileEntry) {
  const label = entry.isDir ? `文件夹「${entry.name}」及其中的所有内容` : `文件「${entry.name}」`
  try {
    await ElMessageBox.confirm(`确定删除${label}？此操作不可恢复。`, '删除', {
      confirmButtonText: '删除',
      cancelButtonText: '取消',
      type: 'warning',
    })
  } catch {
    return
  }
  try {
    await rpc.invoke('files.delete', { workspaceId: props.workspaceId, path: entry.path })
    files.handlePathDeleted(props.workspaceId, entry.path)
    if (entry.isDir) forgetSubtree(entry.path)
    await loadDir(dirname(entry.path), true)
  } catch (error) {
    ElMessage.error(errMsg(error))
  }
}

function copyEntry(entry: FileEntry) {
  files.clipboard = {
    workspaceId: props.workspaceId,
    path: entry.path,
    name: entry.name,
    isDir: entry.isDir,
  }
  ElMessage.success('已复制，可在目标文件夹中右键粘贴')
}

function copyCandidate(name: string, isDir: boolean, index: number): string {
  const suffix = index <= 1 ? ' - 副本' : ` - 副本 ${index}`
  if (isDir) return `${name}${suffix}`
  const dot = name.lastIndexOf('.')
  if (dot <= 0) return `${name}${suffix}`
  return `${name.slice(0, dot)}${suffix}${name.slice(dot)}`
}

async function pasteInto(dir: string) {
  const clip = files.clipboard
  if (!clip || clip.workspaceId !== props.workspaceId || !canPaste(dir)) return
  try {
    const listing = await rpc.invoke('files.list', { workspaceId: props.workspaceId, path: dir })
    const taken = new Set(listing.entries.map((e) => e.name.toLowerCase()))
    let index = 1
    let candidate = copyCandidate(clip.name, clip.isDir, index)
    while (taken.has(candidate.toLowerCase())) {
      index++
      candidate = copyCandidate(clip.name, clip.isDir, index)
    }
    await rpc.invoke('files.copy', {
      workspaceId: props.workspaceId,
      sourcePath: clip.path,
      destPath: joinRel(dir, candidate),
    })
    await refreshDir(dir)
  } catch (error) {
    ElMessage.error(errMsg(error))
  }
}

async function copyText(text: string, label: string) {
  try {
    await navigator.clipboard.writeText(text)
    ElMessage.success(label)
  } catch {
    ElMessage.error('复制失败')
  }
}

function openExternal(path: string, mode: 'default' | 'vscode' | 'reveal') {
  void rpc.invoke('files.openExternal', { workspaceId: props.workspaceId, path, mode }).catch((error) => {
    ElMessage.error(errMsg(error))
  })
}

function openEntryMenu(event: MouseEvent, entry: FileEntry) {
  menu.value = { x: event.clientX, y: event.clientY, entry }
}

function openBlankMenu(event: MouseEvent) {
  menu.value = { x: event.clientX, y: event.clientY }
}

const menuItems = computed<ContextMenuItem[]>(() => {
  const current = menu.value
  if (!current) return []
  const entry = current.entry
  if (!entry) {
    return [
      { label: '新建文件', action: () => void createFile('') },
      { label: '新建文件夹', action: () => void createDir('') },
      { label: '粘贴', disabled: !canPaste(''), action: () => void pasteInto('') },
      { separator: true },
      { label: '刷新', action: refresh },
      { label: '在资源管理器中打开', action: () => openExternal('', 'reveal') },
    ]
  }
  const dir = targetDir(entry)
  return [
    { label: '新建文件', action: () => void createFile(dir) },
    { label: '新建文件夹', action: () => void createDir(dir) },
    { separator: true },
    { label: '复制', action: () => copyEntry(entry) },
    { label: '粘贴', disabled: !canPaste(dir), action: () => void pasteInto(dir) },
    { separator: true },
    { label: '重命名', action: () => void renameEntry(entry) },
    { label: '删除', danger: true, action: () => void deleteEntry(entry) },
    { separator: true },
    { label: '复制相对路径', action: () => void copyText(entry.path, '已复制相对路径') },
    { label: '复制完整路径', action: () => void copyText(fullPath(entry.path), '已复制完整路径') },
    { separator: true },
    { label: '在资源管理器中显示', action: () => openExternal(entry.path, 'reveal') },
    { label: '用 VS Code 打开', action: () => openExternal(entry.path, 'vscode') },
  ]
})

// ---------------- 拖拽到终端 ----------------

function onDragStart(event: DragEvent, entry: FileEntry) {
  if (!event.dataTransfer) return
  const payload = JSON.stringify({ path: entry.path, name: entry.name, isDir: entry.isDir })
  event.dataTransfer.setData('application/x-termdeck-path', payload)
  event.dataTransfer.setData('text/plain', entry.path)
  event.dataTransfer.effectAllowed = 'copy'
  draggingPath.value = entry.path
}

function onDragEnd() {
  draggingPath.value = ''
}

// ---------------- 文件图标 ----------------

function badgeText(entry: FileEntry): string {
  const ext = (entry.ext || '').replace('.', '').toLowerCase()
  switch (ext) {
    case 'ts':
    case 'mts':
    case 'cts':
    case 'tsx':
      return 'TS'
    case 'js':
    case 'mjs':
    case 'cjs':
    case 'jsx':
      return 'JS'
    case 'vue':
      return 'V'
    case 'json':
      return '{}'
    case 'md':
    case 'markdown':
      return 'M'
    case 'cs':
      return 'C#'
    case 'py':
      return 'PY'
    case 'css':
    case 'scss':
    case 'less':
      return '#'
    case 'html':
    case 'htm':
      return '<>'
    case 'go':
      return 'GO'
    case 'rs':
      return 'RS'
    case 'ps1':
      return 'PS'
    case 'sh':
    case 'bash':
      return '$'
    case 'yml':
    case 'yaml':
      return 'Y'
    case 'xml':
    case 'xaml':
      return 'X'
    case 'png':
    case 'jpg':
    case 'jpeg':
    case 'gif':
    case 'webp':
    case 'svg':
    case 'ico':
    case 'bmp':
      return 'IMG'
    case 'pdf':
      return 'PDF'
    default:
      return '·'
  }
}

function badgeClass(entry: FileEntry): string {
  const ext = (entry.ext || '').replace('.', '').toLowerCase()
  if (['ts', 'mts', 'cts', 'tsx'].includes(ext)) return 'b-blue'
  if (['js', 'mjs', 'cjs', 'jsx', 'json'].includes(ext)) return 'b-yellow'
  if (['vue', 'html', 'htm'].includes(ext)) return 'b-green'
  if (['md', 'markdown'].includes(ext)) return 'b-cyan'
  if (['cs', 'py', 'go', 'rs', 'java', 'php'].includes(ext)) return 'b-purple'
  if (['css', 'scss', 'less'].includes(ext)) return 'b-pink'
  if (['png', 'jpg', 'jpeg', 'gif', 'webp', 'svg', 'ico', 'bmp'].includes(ext)) return 'b-green'
  if (ext === 'pdf') return 'b-red'
  return 'b-gray'
}

onMounted(() => {
  void loadDir('')
})

onBeforeUnmount(() => {
  if (refreshTimer) window.clearTimeout(refreshTimer)
})
</script>

<template>
  <div class="file-tree">
    <div class="tree-toolbar">
      <span class="ws-label ellipsis" :title="workspaces.active?.path">{{ workspaces.active?.name }}</span>
      <button class="icon-btn" title="刷新文件树" @click="refresh">
        <svg width="13" height="13" viewBox="0 0 14 14">
          <path d="M12 7a5 5 0 1 1-1.5-3.5M12 2.5v2.6H9.4" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round" />
        </svg>
      </button>
      <button class="icon-btn" title="在资源管理器中打开工作空间" @click="revealRoot">
        <svg width="13" height="13" viewBox="0 0 14 14">
          <path d="M1.5 4.2c0-.6.5-1.1 1.1-1.1h2.8l1.2 1.4h4.8c.6 0 1.1.5 1.1 1.1v4.7c0 .6-.5 1.1-1.1 1.1H2.6c-.6 0-1.1-.5-1.1-1.1V4.2z" fill="none" stroke="currentColor" stroke-width="1.2" />
        </svg>
      </button>
    </div>

    <div class="tree-body" @contextmenu.prevent="openBlankMenu">
      <div v-if="rootLoading" class="empty-hint">正在读取目录…</div>
      <div v-else-if="listings['']?.error" class="tree-error">{{ listings[''].error }}</div>
      <div v-else-if="rows.length === 0" class="empty-hint">目录为空</div>
      <div
        v-for="row in rows"
        :key="row.entry.path"
        class="tree-row"
        :class="{ dir: row.entry.isDir, dragging: draggingPath === row.entry.path }"
        :style="{ paddingLeft: 8 + row.depth * 14 + 'px' }"
        :title="row.entry.path"
        draggable="true"
        @click="openEntry(row.entry)"
        @contextmenu.prevent.stop="openEntryMenu($event, row.entry)"
        @dragstart="onDragStart($event, row.entry)"
        @dragend="onDragEnd"
      >
        <span v-if="row.entry.isDir" class="chevron" :class="{ open: expanded[row.entry.path] }">
          <svg width="10" height="10" viewBox="0 0 10 10">
            <path d="M3 1.5L7 5 3 8.5" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round" />
          </svg>
        </span>
        <span v-else class="chevron-space"></span>
        <span v-if="row.entry.isDir" class="folder-icon" :class="{ open: expanded[row.entry.path] }">
          <svg width="14" height="14" viewBox="0 0 14 14">
            <path d="M1.5 4c0-.6.4-1 1-1h2.7l1.1 1.3h5.2c.6 0 1 .4 1 1v5c0 .6-.4 1-1 1H2.5c-.6 0-1-.4-1-1V4z" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linejoin="round" />
          </svg>
        </span>
        <span v-else class="file-badge" :class="badgeClass(row.entry)">{{ badgeText(row.entry) }}</span>
        <span class="row-name ellipsis">{{ row.entry.name }}</span>
      </div>
    </div>

    <ContextMenu v-if="menu" :x="menu.x" :y="menu.y" :items="menuItems" @close="menu = null" />
  </div>
</template>

<style scoped>
.file-tree {
  display: flex;
  flex-direction: column;
  height: 100%;
  min-height: 0;
}
.tree-toolbar {
  height: 32px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  gap: 2px;
  padding: 0 6px 0 10px;
  border-bottom: 1px solid var(--border-subtle);
  background: var(--bg-sidebar);
}
.ws-label {
  flex: 1;
  min-width: 0;
  font-size: 12px;
  font-weight: 600;
  color: var(--text-dim);
  text-transform: uppercase;
  letter-spacing: 0.4px;
}
.tree-body {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding: 4px 0 12px;
}
.tree-row {
  display: flex;
  align-items: center;
  gap: 4px;
  height: 24px;
  padding-right: 8px;
  cursor: pointer;
  color: var(--text-dim);
  font-size: 12.5px;
  white-space: nowrap;
}
.tree-row:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.tree-row.dragging {
  opacity: 0.45;
}
.chevron {
  width: 14px;
  height: 14px;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  color: var(--text-muted);
  transition: transform 0.12s;
  flex-shrink: 0;
}
.chevron.open {
  transform: rotate(90deg);
}
.chevron-space {
  width: 14px;
  flex-shrink: 0;
}
.folder-icon {
  display: inline-flex;
  align-items: center;
  color: var(--icon-folder);
  flex-shrink: 0;
}
.folder-icon.open {
  color: var(--icon-folder-open);
}
.file-badge {
  width: 16px;
  height: 14px;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  font-size: 7.5px;
  font-weight: 700;
  font-family: var(--font-mono);
  border-radius: 2px;
  flex-shrink: 0;
  line-height: 1;
}
.b-blue {
  color: var(--icon-blue);
}
.b-yellow {
  color: var(--icon-yellow);
}
.b-green {
  color: var(--icon-green);
}
.b-cyan {
  color: var(--icon-cyan);
}
.b-purple {
  color: var(--icon-purple);
}
.b-pink {
  color: var(--icon-pink);
}
.b-red {
  color: var(--icon-red);
}
.b-gray {
  color: var(--icon-gray);
}
.row-name {
  min-width: 0;
}
.tree-error {
  color: var(--red-text);
  font-size: 12px;
  padding: 12px;
  word-break: break-all;
}
</style>
