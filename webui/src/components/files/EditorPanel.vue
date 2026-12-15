<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import { useWorkspacesStore } from '@/stores/workspaces'
import { useFilesStore, type DiffTab, type OpenFile } from '@/stores/files'
import { useLayoutStore } from '@/stores/layout'
import { fileUrl, formatBytes } from '@/utils/format'
import CodeEditor from './CodeEditor.vue'
import DiffView from './DiffView.vue'

const workspaces = useWorkspacesStore()
const files = useFilesStore()
const layout = useLayoutStore()

const wsId = computed(() => workspaces.activeId)
const state = computed(() => files.byWorkspace[wsId.value])
const openFiles = computed(() => state.value?.openFiles ?? [])
const activeFile = computed(() => openFiles.value.find((f) => f.id === state.value?.activeId))
const diffTabs = computed(() => state.value?.diffTabs ?? [])
const activeDiff = computed(() => diffTabs.value.find((d) => d.id === state.value?.activeDiffId))

function toggleDiffSideBySide(diff: DiffTab) {
  diff.sideBySide = !diff.sideBySide
}

function closeDiffTab(diff: DiffTab) {
  files.closeDiffTab(wsId.value, diff.id)
}

function isDirty(file: OpenFile) {
  return files.isDirty(file)
}

function onContentChange(file: OpenFile, value: string) {
  files.setContent(wsId.value, file.id, value)
}

async function save() {
  const file = activeFile.value
  if (!file || file.loading || file.readOnly) return
  if (!isDirty(file) && !file.externalChanged) return
  const outcome = await files.saveFile(wsId.value, file.id)
  if (outcome.ok) return
  if (outcome.conflict) {
    try {
      await ElMessageBox.confirm(
        '文件在磁盘上已被外部修改。覆盖会丢失外部改动，重新加载会丢弃当前未保存内容。',
        '保存冲突',
        {
          confirmButtonText: '强制覆盖',
          cancelButtonText: '取消',
          type: 'warning',
          distinguishCancelAndClose: true,
        },
      )
      const forced = await files.saveFile(wsId.value, file.id, true)
      if (!forced.ok) ElMessage.error(forced.message || '保存失败')
    } catch {
      // 取消
    }
    return
  }
  ElMessage.error(outcome.message || '保存失败')
}

async function closeFile(file: OpenFile) {
  if (isDirty(file)) {
    try {
      await ElMessageBox.confirm(`「${file.name}」有未保存的修改，仍要关闭吗？`, '关闭文件', {
        confirmButtonText: '放弃修改并关闭',
        cancelButtonText: '取消',
        type: 'warning',
      })
    } catch {
      return
    }
  }
  files.closeFile(wsId.value, file.id)
}

function reload(file: OpenFile) {
  void files.reloadFile(wsId.value, file.id)
}

function togglePreview(file: OpenFile) {
  void files.toggleMarkdownPreview(wsId.value, file.id)
}

function openExternal(file: OpenFile, mode: 'default' | 'vscode' | 'reveal') {
  void rpc.invoke('files.openExternal', { workspaceId: wsId.value, path: file.path, mode }).catch((error) => {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  })
}

async function copyPath(file: OpenFile) {
  const root = workspaces.active?.path ?? ''
  const full = root ? `${root}\\${file.path.replace(/\//g, '\\')}` : file.path
  try {
    await navigator.clipboard.writeText(full)
    ElMessage.success('已复制完整路径')
  } catch {
    ElMessage.error('复制失败')
  }
}

function onKeyDown(event: KeyboardEvent) {
  if ((event.ctrlKey || event.metaKey) && !event.shiftKey && event.key.toLowerCase() === 's') {
    if (!activeFile.value) return
    event.preventDefault()
    event.stopPropagation()
    void save()
  }
}

onMounted(() => window.addEventListener('keydown', onKeyDown, true))
onBeforeUnmount(() => window.removeEventListener('keydown', onKeyDown, true))
</script>

<template>
  <section class="editor-panel">
    <div class="file-tabs">
      <div
        v-for="file in openFiles"
        :key="file.id"
        class="file-tab"
        :class="{ active: !activeDiff && file.id === activeFile?.id }"
        :title="file.path"
        @click="files.setActiveFile(wsId, file.id)"
        @mousedown.middle.prevent="closeFile(file)"
      >
        <span class="dirty-dot" :class="{ dirty: isDirty(file) }"></span>
        <span class="file-tab-name ellipsis">{{ file.name }}</span>
        <button class="file-tab-close" title="关闭" @click.stop="closeFile(file)">
          <svg width="10" height="10" viewBox="0 0 10 10">
            <path d="M1.5 1.5l7 7M8.5 1.5l-7 7" stroke="currentColor" stroke-width="1.2" />
          </svg>
        </button>
      </div>
      <div
        v-for="diff in diffTabs"
        :key="diff.id"
        class="file-tab diff-tab"
        :class="{ active: diff.id === activeDiff?.id }"
        :title="diff.title"
        @click="files.setActiveDiff(wsId, diff.id)"
        @mousedown.middle.prevent="closeDiffTab(diff)"
      >
        <span class="diff-tab-icon">±</span>
        <span class="file-tab-name ellipsis">{{ diff.title }}</span>
        <button class="file-tab-close" title="关闭" @click.stop="closeDiffTab(diff)">
          <svg width="10" height="10" viewBox="0 0 10 10">
            <path d="M1.5 1.5l7 7M8.5 1.5l-7 7" stroke="currentColor" stroke-width="1.2" />
          </svg>
        </button>
      </div>
    </div>

    <template v-if="activeDiff">
      <div class="editor-toolbar">
        <span class="file-path ellipsis" :title="activeDiff.title">{{ activeDiff.title }}</span>
        <span v-if="activeDiff.truncated" class="diff-note">内容较大，仅显示前 512KB</span>
        <span class="spacer"></span>
        <button class="tool-btn" title="切换内联 / 并排视图" @click="toggleDiffSideBySide(activeDiff)">
          {{ activeDiff.sideBySide ? '切换为内联视图' : '切换为并排视图' }}
        </button>
      </div>
      <div class="editor-body">
        <div v-if="activeDiff.loading" class="state-hint">正在加载差异…</div>
        <div v-else-if="activeDiff.error" class="state-hint error">{{ activeDiff.error }}</div>
        <div v-else-if="activeDiff.isBinary" class="state-hint">二进制文件，无法显示文本差异</div>
        <DiffView
          v-else
          :original="activeDiff.original"
          :modified="activeDiff.modified"
          :language="activeDiff.language"
          :side-by-side="activeDiff.sideBySide"
        />
      </div>
    </template>

    <template v-else-if="activeFile">
      <div class="editor-toolbar">
        <span class="file-path ellipsis" :title="activeFile.path">{{ activeFile.path }}</span>
        <span v-if="activeFile.encoding" class="meta">{{ activeFile.encoding }} · {{ activeFile.eol }}</span>
        <span class="spacer"></span>
        <button
          v-if="activeFile.mode === 'code' || (activeFile.mode === 'markdown' && !activeFile.previewMode)"
          class="tool-btn"
          :class="{ active: layout.wordWrap }"
          :title="layout.wordWrap ? '关闭自动换行' : '开启自动换行'"
          @click="layout.toggleWordWrap()"
        >
          自动换行
        </button>
        <button
          v-if="activeFile.mode === 'markdown'"
          class="tool-btn"
          :class="{ active: activeFile.previewMode }"
          title="切换 Markdown 预览"
          @click="togglePreview(activeFile)"
        >
          {{ activeFile.previewMode ? '源码' : '预览' }}
        </button>
        <button
          v-if="!activeFile.readOnly"
          class="tool-btn primary"
          :disabled="!isDirty(activeFile) || activeFile.saving"
          title="保存 (Ctrl+S)"
          @click="save"
        >
          {{ activeFile.saving ? '保存中…' : '保存' }}
        </button>
        <button class="icon-btn" title="重新加载" @click="reload(activeFile)">
          <svg width="13" height="13" viewBox="0 0 14 14">
            <path d="M12 7a5 5 0 1 1-1.5-3.5M12 2.5v2.6H9.4" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round" />
          </svg>
        </button>
        <button class="icon-btn" title="用 VS Code 打开" @click="openExternal(activeFile, 'vscode')">
          <svg width="13" height="13" viewBox="0 0 14 14">
            <path d="M9.5 1.5L13 3.2v7.6l-3.5 1.7L4 8.6l-2.5 2V3.4L4 5.4l5.5-3.9z" fill="none" stroke="currentColor" stroke-width="1.1" stroke-linejoin="round" />
          </svg>
        </button>
        <button class="icon-btn" title="在资源管理器中显示" @click="openExternal(activeFile, 'reveal')">
          <svg width="13" height="13" viewBox="0 0 14 14">
            <path d="M1.5 4.2c0-.6.5-1.1 1.1-1.1h2.8l1.2 1.4h4.8c.6 0 1.1.5 1.1 1.1v4.7c0 .6-.5 1.1-1.1 1.1H2.6c-.6 0-1.1-.5-1.1-1.1V4.2z" fill="none" stroke="currentColor" stroke-width="1.2" />
          </svg>
        </button>
        <button class="icon-btn" title="复制完整路径" @click="copyPath(activeFile)">
          <svg width="13" height="13" viewBox="0 0 14 14">
            <rect x="4.5" y="4.5" width="8" height="8" rx="1.2" fill="none" stroke="currentColor" stroke-width="1.2" />
            <path d="M9.5 4.5V2.7c0-.6-.5-1.1-1.1-1.1H2.6c-.6 0-1.1.5-1.1 1.1v5.8c0 .6.5 1.1 1.1 1.1h1.8" fill="none" stroke="currentColor" stroke-width="1.2" />
          </svg>
        </button>
      </div>

      <div v-if="activeFile.externalChanged" class="banner warn">
        <span>文件在磁盘上已被修改</span>
        <button class="banner-btn" @click="reload(activeFile)">重新加载</button>
      </div>
      <div v-if="activeFile.truncated" class="banner">
        <span>文件超过 2MB，仅显示前 2MB（只读）</span>
      </div>

      <div class="editor-body">
        <div v-if="activeFile.loading" class="state-hint">正在读取文件…</div>
        <div v-else-if="activeFile.error" class="state-hint error">
          <div>{{ activeFile.error }}</div>
          <button class="banner-btn" @click="reload(activeFile)">重试</button>
        </div>
        <template v-else>
          <CodeEditor
            v-if="activeFile.mode === 'code' || (activeFile.mode === 'markdown' && !activeFile.previewMode)"
            :key="activeFile.id"
            :model-value="activeFile.content"
            :language="activeFile.language"
            :eol="activeFile.eol"
            :read-only="activeFile.readOnly"
            @update:model-value="(value: string) => onContentChange(activeFile!, value)"
          />
          <div v-else-if="activeFile.mode === 'markdown'" class="md-body" v-html="activeFile.html"></div>
          <div v-else-if="activeFile.mode === 'image'" class="media-wrap">
            <img :key="activeFile.path + activeFile.mtimeMs" :src="fileUrl(wsId, activeFile.path)" :alt="activeFile.name" />
          </div>
          <iframe
            v-else-if="activeFile.mode === 'pdf'"
            class="pdf-frame"
            :src="fileUrl(wsId, activeFile.path)"
            :title="activeFile.name"
          ></iframe>
          <div v-else-if="activeFile.mode === 'audio'" class="media-center">
            <div class="media-name">{{ activeFile.name }}</div>
            <audio :key="activeFile.path + activeFile.mtimeMs" controls :src="fileUrl(wsId, activeFile.path)"></audio>
          </div>
          <div v-else-if="activeFile.mode === 'video'" class="media-center">
            <video :key="activeFile.path + activeFile.mtimeMs" controls :src="fileUrl(wsId, activeFile.path)"></video>
          </div>
          <div v-else class="binary-info">
            <div class="binary-icon">BIN</div>
            <div class="binary-title">{{ activeFile.name }}</div>
            <div class="binary-meta">{{ formatBytes(activeFile.mtimeMs ? activeFile.content.length : 0) }} · 二进制文件，无法以文本方式预览</div>
            <div class="binary-actions">
              <button class="banner-btn" @click="openExternal(activeFile, 'default')">用默认程序打开</button>
              <button class="banner-btn" @click="openExternal(activeFile, 'reveal')">在资源管理器中显示</button>
            </div>
          </div>
        </template>
      </div>
    </template>
    <div v-else class="editor-empty">
      <svg width="40" height="40" viewBox="0 0 40 40">
        <rect x="7" y="4" width="26" height="32" rx="4" fill="none" stroke="var(--border-strong)" stroke-width="2" />
        <path d="M13 14h14M13 20h14M13 26h8" stroke="var(--text-muted)" stroke-width="2" stroke-linecap="round" />
      </svg>
      <div class="empty-text">从左侧文件树选择文件查看或编辑</div>
    </div>
  </section>
</template>

<style scoped>
.editor-panel {
  display: flex;
  flex-direction: column;
  height: 100%;
  min-height: 0;
  min-width: 0;
  background: var(--bg-editor);
}
.file-tabs {
  display: flex;
  align-items: stretch;
  height: 34px;
  background: var(--bg-tab-bar);
  border-bottom: 1px solid var(--border-subtle);
  overflow-x: auto;
  overflow-y: hidden;
  flex-shrink: 0;
  scrollbar-width: none;
}
.file-tabs::-webkit-scrollbar {
  display: none;
}
.file-tab {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 0 8px 0 11px;
  min-width: 96px;
  max-width: 190px;
  border-right: 1px solid var(--border-subtle);
  font-size: 12px;
  color: var(--tab-inactive-text);
  cursor: pointer;
  flex-shrink: 0;
  position: relative;
}
.file-tab:hover {
  background: var(--bg-hover);
}
.file-tab.active {
  background: var(--bg-editor);
  color: var(--text);
}
.file-tab.active::after {
  content: '';
  position: absolute;
  left: 0;
  right: 0;
  top: 0;
  height: 2px;
  background: var(--accent);
}
.diff-tab-icon {
  color: var(--accent-hover);
  font-family: var(--font-mono);
  font-size: 12px;
  font-weight: 700;
  flex-shrink: 0;
}
.diff-note {
  font-size: 11px;
  color: var(--yellow);
  white-space: nowrap;
  margin-left: 8px;
}
.dirty-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: transparent;
  flex-shrink: 0;
}
.dirty-dot.dirty {
  background: var(--yellow);
}
.file-tab-name {
  flex: 1;
  min-width: 0;
}
.file-tab-close {
  width: 18px;
  height: 18px;
  border: none;
  border-radius: 4px;
  background: transparent;
  color: var(--text-muted);
  display: inline-flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
  padding: 0;
  flex-shrink: 0;
}
.file-tab-close:hover {
  background: var(--bg-active);
  color: var(--text);
}
.editor-toolbar {
  height: 30px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  gap: 4px;
  padding: 0 6px 0 10px;
  background: var(--bg-sidebar);
  border-bottom: 1px solid var(--border-subtle);
  font-size: 11.5px;
}
.file-path {
  color: var(--text-dim);
  min-width: 0;
  max-width: 45%;
}
.meta {
  color: var(--text-muted);
  font-size: 11px;
  margin-left: 8px;
  white-space: nowrap;
}
.spacer {
  flex: 1;
}
.tool-btn {
  height: 22px;
  padding: 0 9px;
  border-radius: 5px;
  border: 1px solid var(--border-strong);
  background: transparent;
  color: var(--text-dim);
  font-size: 11.5px;
  cursor: pointer;
  white-space: nowrap;
}
.tool-btn:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.tool-btn.active {
  background: var(--accent-soft);
  color: var(--accent-hover);
  border-color: var(--accent-border);
}
.tool-btn.primary {
  background: var(--btn-primary);
  border-color: var(--btn-primary);
  color: var(--on-accent);
}
.tool-btn.primary:hover {
  background: var(--btn-primary-hover);
}
.tool-btn:disabled {
  opacity: 0.4;
  cursor: default;
}
.banner {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 6px 12px;
  font-size: 12px;
  background: var(--bg-panel-2);
  color: var(--text-dim);
  border-bottom: 1px solid var(--border);
  flex-shrink: 0;
}
.banner.warn {
  background: var(--warn-bg);
  color: var(--warn-text);
}
.banner-btn {
  border: 1px solid var(--border-strong);
  background: var(--bg-panel);
  color: var(--text);
  border-radius: 5px;
  padding: 3px 10px;
  font-size: 11.5px;
  cursor: pointer;
}
.banner-btn:hover {
  background: var(--bg-hover);
}
.editor-body {
  flex: 1;
  min-height: 0;
  min-width: 0;
  position: relative;
  overflow: hidden;
}
.state-hint {
  height: 100%;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 10px;
  color: var(--text-muted);
  font-size: 12.5px;
  padding: 20px;
  text-align: center;
  word-break: break-all;
}
.state-hint.error {
  color: var(--red-text);
}
.media-wrap {
  height: 100%;
  overflow: auto;
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 16px;
  background: repeating-conic-gradient(var(--media-checker-a) 0% 25%, var(--media-checker-b) 0% 50%) 50% / 20px 20px;
}
.media-wrap img {
  max-width: 100%;
  max-height: 100%;
  object-fit: contain;
  box-shadow: 0 6px 24px var(--shadow);
}
.pdf-frame {
  width: 100%;
  height: 100%;
  border: none;
  background: var(--bg-panel-2);
}
.media-center {
  height: 100%;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 16px;
  padding: 20px;
}
.media-name {
  color: var(--text-dim);
  font-size: 13px;
}
.media-center audio {
  width: min(420px, 90%);
}
.media-center video {
  max-width: 100%;
  max-height: 80%;
  border-radius: 6px;
  background: #000;
}
.binary-info {
  height: 100%;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 10px;
  color: var(--text-dim);
}
.binary-icon {
  width: 52px;
  height: 52px;
  border-radius: 12px;
  background: var(--bg-panel-2);
  border: 1px solid var(--border-strong);
  display: flex;
  align-items: center;
  justify-content: center;
  font-family: var(--font-mono);
  font-weight: 700;
  font-size: 12px;
  color: var(--text-muted);
}
.binary-title {
  font-size: 14px;
  color: var(--text);
}
.binary-meta {
  font-size: 12px;
  color: var(--text-muted);
}
.binary-actions {
  display: flex;
  gap: 8px;
  margin-top: 6px;
}
.editor-empty {
  flex: 1;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 12px;
  color: var(--text-muted);
  background: var(--bg-editor);
}
.empty-text {
  font-size: 12.5px;
}
</style>
