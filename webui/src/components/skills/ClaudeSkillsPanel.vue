<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import { useClaudeSkillsStore } from '@/stores/claudeSkills'
import { useFilesStore } from '@/stores/files'
import { useLayoutStore } from '@/stores/layout'
import type { ClaudeSkillInfo, ClaudeSkillSyncResult } from '@/bridge/contracts'
import { formatBytes, formatRelativeTime } from '@/utils/format'

const props = defineProps<{ workspaceId: string }>()
const store = useClaudeSkillsStore()
const files = useFilesStore()
const layout = useLayoutStore()

const query = ref('')
const expandedId = ref('')

const skills = computed(() => store.skills)
const status = computed(() => store.status)

const filteredSkills = computed(() => {
  const q = query.value.trim().toLowerCase()
  if (!q) return skills.value
  return skills.value.filter((skill) =>
    [skill.name, skill.description, skill.dirName, skill.source === 'project' ? '项目' : '全局'].some((text) =>
      text.toLowerCase().includes(q),
    ),
  )
})

const statusText = computed(() => {
  const s = status.value
  if (store.syncing) return '正在同步…'
  if (!s) return '读取同步状态…'
  if (!s.sourceExists) return '未找到 ~/.claude/skills'
  if (s.lastError) return '同步异常'
  if (!s.backupExists) return '尚未生成备份'
  return `已实时同步 · ${s.fileCount} 个文件`
})

const statusClass = computed(() => {
  const s = status.value
  if (!s) return ''
  if (!s.sourceExists) return 'warn'
  if (s.lastError) return 'err'
  return s.watching ? 'ok' : ''
})

function sourceLabel(skill: ClaudeSkillInfo): string {
  return skill.source === 'project' ? '项目' : '全局'
}

function defaultFile(skill: ClaudeSkillInfo): string {
  return skill.files.find((f) => f.path.toLowerCase() === 'skill.md')?.path ?? skill.files[0]?.path ?? ''
}

function isOpen(skill: ClaudeSkillInfo, path: string): boolean {
  const state = files.byWorkspace[props.workspaceId]
  if (!state) return false
  return state.openFiles.some(
    (f) =>
      f.origin === 'skill' &&
      f.skillSource === skill.source &&
      f.skillDirName === skill.dirName &&
      f.path === path,
  )
}

function refresh() {
  void store.refresh(props.workspaceId)
  void store.refreshStatus()
}

function refreshSilent() {
  void store.refresh(props.workspaceId, true)
  void store.refreshStatus()
}

async function openFile(skill: ClaudeSkillInfo, path: string) {
  if (!path) return
  layout.editorVisible = true
  const dir = skill.directoryPath.replace(/[\\/]+$/, '')
  const displayPath = `${dir}\\${path.replace(/\//g, '\\')}`
  await files.openSkillFile(props.workspaceId, {
    source: skill.source,
    dirName: skill.dirName,
    path,
    displayPath,
  })
}

function onCardClick(skill: ClaudeSkillInfo) {
  expandedId.value = expandedId.value === skill.id ? '' : skill.id
  void openFile(skill, defaultFile(skill))
}

function onFileClick(skill: ClaudeSkillInfo, path: string) {
  expandedId.value = skill.id
  void openFile(skill, path)
}

function revealSkill(skill: ClaudeSkillInfo, path?: string) {
  void rpc
    .invoke('claudeSkills.reveal', {
      workspaceId: props.workspaceId,
      source: skill.source,
      dirName: skill.dirName,
      path,
      mode: 'reveal',
    })
    .catch((error) => ElMessage.error(error instanceof Error ? error.message : String(error)))
}

async function syncNow() {
  try {
    const result = await store.syncNow()
    if (!result) return
    if (result.ok) {
      const parts: string[] = []
      if (result.copied > 0) parts.push(`复制 ${result.copied} 个文件`)
      if (result.deleted > 0) parts.push(`移除 ${result.deleted} 个文件`)
      ElMessage.success(parts.length > 0 ? `同步完成：${parts.join('，')}` : '同步完成，已是最新')
    } else {
      ElMessage.error(result.error || '同步失败')
    }
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

async function restore() {
  try {
    await ElMessageBox.confirm(
      '将用数据目录中的技能备份覆盖 ~/.claude/skills，源目录中备份里没有的文件会被删除。确定恢复吗？',
      '从备份恢复',
      { confirmButtonText: '恢复', cancelButtonText: '取消', type: 'warning' },
    )
  } catch {
    return
  }
  try {
    const result: ClaudeSkillSyncResult | null = await store.restore()
    if (!result) return
    if (result.ok) {
      ElMessage.success(`已从备份恢复 ${result.copied} 个文件`)
    } else {
      ElMessage.error(result.error || '恢复失败')
    }
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

let offSkillsChanged: (() => void) | null = null
let offFilesChanged: (() => void) | null = null

watch(
  () => props.workspaceId,
  () => {
    query.value = ''
    expandedId.value = ''
    void store.refresh(props.workspaceId)
    void store.refreshStatus()
  },
  { immediate: true },
)

onMounted(() => {
  offSkillsChanged = rpc.on('claudeSkills.changed', () => {
    refreshSilent()
  })
  offFilesChanged = rpc.on('files.changed', (event) => {
    if (event.workspaceId !== props.workspaceId) return
    if (!event.full && !event.dirs.some((d) => d === '.claude' || d.startsWith('.claude/'))) return
    refreshSilent()
  })
})

onBeforeUnmount(() => {
  offSkillsChanged?.()
  offSkillsChanged = null
  offFilesChanged?.()
  offFilesChanged = null
})
</script>

<template>
  <div class="skills-panel">
    <div class="skills-header">
      <span class="skills-title">Claude 技能</span>
      <span class="total-badge">{{ skills.length }}</span>
      <span class="spacer"></span>
      <button class="icon-btn" title="重新扫描技能" @click="refresh">
        <svg width="13" height="13" viewBox="0 0 14 14">
          <path d="M12 7a5 5 0 1 1-1.5-3.5M12 2.5v2.6H9.4" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round" />
        </svg>
      </button>
    </div>

    <div class="sync-card" :class="statusClass">
      <div class="sync-row">
        <span class="sync-dot" :class="statusClass"></span>
        <span class="sync-state" :title="statusText">{{ statusText }}</span>
        <span class="spacer"></span>
        <button class="sync-btn" :disabled="store.syncing" title="立即把 ~/.claude/skills 备份到工作台数据目录" @click="syncNow">
          <i class="codicon codicon-sync" :class="{ spin: store.syncing }"></i>
          同步
        </button>
      </div>
      <div class="sync-paths">
        <div class="sync-path" :title="status?.sourceDir">
          <span class="sync-tag">源</span>
          <span class="sync-path-text">{{ status?.sourceDir || '—' }}</span>
        </div>
        <div class="sync-path" :title="status?.backupDir">
          <span class="sync-tag">备</span>
          <span class="sync-path-text">{{ status?.backupDir || '—' }}</span>
        </div>
      </div>
      <div v-if="status?.lastError" class="sync-error">{{ status.lastError }}</div>
      <div class="sync-foot">
        <span>{{ status?.syncedAt ? `上次同步 ${formatRelativeTime(status.syncedAt)}` : '尚未同步' }}</span>
        <span class="spacer"></span>
        <button
          class="link-btn"
          :disabled="store.restoring || !status?.backupExists"
          title="用备份覆盖恢复 ~/.claude/skills"
          @click="restore"
        >
          {{ store.restoring ? '恢复中…' : '从备份恢复' }}
        </button>
      </div>
    </div>

    <div class="search-wrap">
      <input
        v-model="query"
        class="search-input"
        type="text"
        placeholder="搜索技能名称或说明"
        spellcheck="false"
      />
      <button v-if="query" class="clear-btn" title="清空搜索" @click="query = ''">×</button>
    </div>

    <div v-if="store.error" class="skills-error">{{ store.error }}</div>

    <div class="skills-body">
      <div v-if="!store.loaded && store.loading" class="empty-hint">正在扫描技能…</div>
      <div v-else-if="!store.loaded && !store.error" class="empty-hint">等待扫描技能…</div>
      <div v-else-if="skills.length === 0" class="skills-empty">
        <div class="empty-title">没有扫描到 Claude Code 技能</div>
        <div class="empty-tip">
          用户级技能放在 <code>~/.claude/skills/&lt;技能名&gt;/SKILL.md</code>，项目级技能放在工作空间的
          <code>.claude/skills/</code> 下。添加后会自动出现在这里。
        </div>
      </div>
      <div v-else-if="filteredSkills.length === 0" class="skills-empty">
        <div class="empty-title">没有匹配的技能</div>
        <div class="empty-tip">换个关键词，或清空搜索后再看看。</div>
      </div>

      <div
        v-for="skill in filteredSkills"
        :key="skill.id"
        class="skill-card"
        :class="{ expanded: expandedId === skill.id }"
      >
        <div class="skill-summary" :title="`${skill.directoryPath}\\SKILL.md`" @click="onCardClick(skill)">
          <div class="skill-head">
            <span class="skill-name">{{ skill.name }}</span>
            <span class="source-tag" :class="'src-' + skill.source">{{ sourceLabel(skill) }}</span>
          </div>
          <div v-if="skill.description" class="skill-desc">{{ skill.description }}</div>
          <div class="skill-meta">
            <span>{{ skill.files.length }} 个文件</span>
            <span v-if="skill.updatedAt">· {{ formatRelativeTime(skill.updatedAt) }}</span>
            <span class="spacer"></span>
            <span class="open-hint">点击编辑</span>
          </div>
        </div>

        <div v-if="expandedId === skill.id" class="skill-files">
          <div class="files-head">
            <span class="files-title">技能文件</span>
            <span class="spacer"></span>
            <button class="mini-btn" title="在资源管理器中打开技能目录" @click="revealSkill(skill)">
              打开目录
            </button>
          </div>
          <button
            v-for="file in skill.files"
            :key="file.path"
            class="file-row"
            :class="{ active: isOpen(skill, file.path) }"
            :title="`在编辑器中打开 ${file.path}`"
            @click="onFileClick(skill, file.path)"
          >
            <span class="file-path-name">{{ file.path }}</span>
            <span class="file-size">{{ formatBytes(file.size) }}</span>
          </button>
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.skills-panel {
  display: flex;
  flex-direction: column;
  height: 100%;
  min-height: 0;
  background: var(--bg-sidebar);
}
.skills-header {
  height: 32px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 0 6px 0 10px;
  border-bottom: 1px solid var(--border-subtle);
}
.skills-title {
  font-size: 12px;
  font-weight: 600;
  color: var(--text-dim);
  letter-spacing: 0.3px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.total-badge {
  background: var(--bg-panel-2);
  color: var(--text-muted);
  border-radius: 8px;
  font-size: 10.5px;
  padding: 0 6px;
  line-height: 15px;
}
.spacer {
  flex: 1;
}
.icon-btn {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  width: 24px;
  height: 24px;
  border: none;
  border-radius: 5px;
  background: transparent;
  color: var(--text-muted);
  cursor: pointer;
  flex-shrink: 0;
}
.icon-btn:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.sync-card {
  margin: 8px 8px 0;
  padding: 7px 9px;
  border: 1px solid var(--border-subtle);
  border-radius: 8px;
  background: var(--bg-panel-2);
  flex-shrink: 0;
  display: flex;
  flex-direction: column;
  gap: 5px;
}
.sync-row {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
}
.sync-dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: var(--text-muted);
  flex-shrink: 0;
}
.sync-dot.ok {
  background: var(--green);
}
.sync-dot.warn {
  background: var(--yellow, #d7a950);
}
.sync-dot.err {
  background: var(--red-text, #e06c75);
}
.sync-state {
  font-size: 11.5px;
  color: var(--text-dim);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.sync-btn {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  height: 22px;
  padding: 0 7px;
  border: 1px solid var(--accent-border);
  border-radius: 5px;
  background: var(--accent-soft);
  color: var(--accent-hover);
  font-size: 11.5px;
  cursor: pointer;
  flex-shrink: 0;
}
.sync-btn:hover {
  background: var(--accent);
  color: var(--on-accent);
}
.sync-btn:disabled {
  opacity: 0.55;
  cursor: default;
}
.sync-btn .codicon {
  font-size: 11px;
}
.spin {
  animation: skills-spin 0.9s linear infinite;
}
@keyframes skills-spin {
  from {
    transform: rotate(0deg);
  }
  to {
    transform: rotate(360deg);
  }
}
.sync-paths {
  display: flex;
  flex-direction: column;
  gap: 2px;
  min-width: 0;
}
.sync-path {
  display: flex;
  align-items: center;
  gap: 4px;
  min-width: 0;
  font-size: 10.5px;
  color: var(--text-muted);
}
.sync-tag {
  flex-shrink: 0;
  border-radius: 3px;
  background: var(--bg-active);
  color: var(--text-dim);
  padding: 0 3px;
  line-height: 13px;
  font-size: 9.5px;
}
.sync-path-text {
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-family: var(--font-mono);
  font-size: 10px;
}
.sync-error {
  font-size: 11px;
  color: var(--red-text);
  word-break: break-all;
}
.sync-foot {
  display: flex;
  align-items: center;
  gap: 6px;
  font-size: 10.5px;
  color: var(--text-muted);
}
.link-btn {
  border: none;
  background: transparent;
  color: var(--accent-hover);
  font-size: 11px;
  cursor: pointer;
  padding: 0 2px;
}
.link-btn:hover:not(:disabled) {
  text-decoration: underline;
}
.link-btn:disabled {
  opacity: 0.4;
  cursor: default;
}
.search-wrap {
  position: relative;
  padding: 8px 8px 4px;
  flex-shrink: 0;
}
.search-input {
  width: 100%;
  height: 28px;
  background: var(--bg-input);
  border: 1px solid var(--border-strong);
  border-radius: 6px;
  color: var(--text);
  font-size: 12px;
  padding: 0 24px 0 9px;
  outline: none;
}
.search-input:focus {
  border-color: var(--focus);
}
.search-input::placeholder {
  color: var(--text-muted);
}
.clear-btn {
  position: absolute;
  right: 14px;
  top: 22px;
  transform: translateY(-50%);
  width: 18px;
  height: 18px;
  border: none;
  border-radius: 4px;
  background: transparent;
  color: var(--text-muted);
  cursor: pointer;
  font-size: 14px;
  line-height: 1;
  padding: 0;
}
.clear-btn:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.skills-error {
  margin: 0 8px 6px;
  padding: 6px 8px;
  border-radius: 6px;
  background: var(--danger-soft);
  color: var(--red-text);
  font-size: 11.5px;
  word-break: break-all;
  flex-shrink: 0;
}
.skills-body {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding: 2px 8px 10px;
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.skills-empty {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 6px;
  padding: 28px 12px;
  text-align: center;
}
.empty-title {
  font-size: 12.5px;
  color: var(--text-dim);
  font-weight: 500;
  word-break: break-all;
}
.empty-tip {
  font-size: 11.5px;
  color: var(--text-muted);
  line-height: 1.6;
}
.empty-tip code {
  font-family: var(--font-mono);
  font-size: 10.5px;
  color: var(--text-dim);
}
.skill-card {
  border: 1px solid var(--border-subtle);
  border-radius: 8px;
  background: var(--bg-panel-2);
  transition: border-color 0.12s, background 0.12s;
  overflow: hidden;
  flex-shrink: 0;
}
.skill-card:hover,
.skill-card.expanded {
  border-color: var(--border-strong);
}
.skill-summary {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 7px 9px;
  cursor: pointer;
  min-width: 0;
}
.skill-summary:hover {
  background: var(--bg-hover);
}
.skill-head {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
}
.skill-name {
  font-family: var(--font-mono);
  font-size: 12.5px;
  font-weight: 500;
  color: var(--text);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.source-tag {
  flex-shrink: 0;
  border-radius: 4px;
  padding: 0 5px;
  line-height: 15px;
  font-size: 10px;
  border: 1px solid transparent;
  margin-left: auto;
}
.source-tag.src-user {
  color: var(--accent-hover);
  background: var(--accent-soft);
  border-color: var(--accent-border);
}
.source-tag.src-project {
  color: var(--green);
  background: rgba(115, 201, 145, 0.12);
  border-color: rgba(115, 201, 145, 0.3);
}
.skill-desc {
  font-size: 11.5px;
  color: var(--text-muted);
  line-height: 1.5;
  display: -webkit-box;
  -webkit-line-clamp: 2;
  -webkit-box-orient: vertical;
  overflow: hidden;
  word-break: break-word;
}
.skill-card.expanded .skill-desc {
  -webkit-line-clamp: 6;
}
.skill-meta {
  display: flex;
  align-items: center;
  gap: 5px;
  font-size: 10.5px;
  color: var(--text-muted);
  min-width: 0;
}
.open-hint {
  color: var(--accent-hover);
  flex-shrink: 0;
}
.skill-files {
  border-top: 1px solid var(--border-subtle);
  padding: 5px 5px 6px;
  display: flex;
  flex-direction: column;
  gap: 2px;
  background: var(--bg-sidebar);
}
.files-head {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 1px 4px 3px;
}
.files-title {
  font-size: 10.5px;
  color: var(--text-muted);
  letter-spacing: 0.2px;
}
.mini-btn {
  border: 1px solid var(--border-subtle);
  border-radius: 4px;
  background: transparent;
  color: var(--text-muted);
  font-size: 10px;
  line-height: 17px;
  padding: 0 5px;
  cursor: pointer;
}
.mini-btn:hover {
  border-color: var(--border-strong);
  color: var(--text);
  background: var(--bg-hover);
}
.file-row {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  border: none;
  border-radius: 5px;
  background: transparent;
  padding: 4px 6px;
  color: var(--text-dim);
  cursor: pointer;
  text-align: left;
  font-size: 11px;
  min-width: 0;
}
.file-row:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.file-row.active {
  background: var(--accent-soft);
  color: var(--accent-hover);
}
.file-path-name {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  font-family: var(--font-mono);
  font-size: 10.5px;
}
.file-size {
  flex-shrink: 0;
  font-size: 10px;
  color: var(--text-muted);
}
html[data-theme='light'] .source-tag.src-project {
  background: rgba(20, 108, 46, 0.14);
  border-color: rgba(20, 108, 46, 0.5);
}
</style>
