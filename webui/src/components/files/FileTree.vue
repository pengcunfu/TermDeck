<script setup lang="ts">
import { onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import { rpc } from '@/bridge/rpc'
import type { FileEntry } from '@/bridge/contracts'
import { useFilesStore } from '@/stores/files'
import { useWorkspacesStore } from '@/stores/workspaces'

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
  // 目录被删除/重命名时把已失效的展开项收起
  for (const p of Object.keys(expanded)) {
    if (expanded[p] && listings[p]?.loaded && listings[p].entries.length === 0 && p !== '') {
      // 空目录仍然可能是合法的，不主动收起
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

    <div class="tree-body">
      <div v-if="rootLoading" class="empty-hint">正在读取目录…</div>
      <div v-else-if="listings['']?.error" class="tree-error">{{ listings[''].error }}</div>
      <div v-else-if="rows.length === 0" class="empty-hint">目录为空</div>
      <div
        v-for="row in rows"
        :key="row.entry.path"
        class="tree-row"
        :class="{ dir: row.entry.isDir }"
        :style="{ paddingLeft: 8 + row.depth * 14 + 'px' }"
        :title="row.entry.path"
        @click="openEntry(row.entry)"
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
