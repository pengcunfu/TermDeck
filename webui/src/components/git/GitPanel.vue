<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { useGitStore } from '@/stores/git'
import { useFilesStore } from '@/stores/files'
import type { GitFileChange } from '@/bridge/contracts'
import { formatDateTime, formatRelativeTime, gitStatusLetter } from '@/utils/format'

const props = defineProps<{ workspaceId: string }>()
const git = useGitStore()
const files = useFilesStore()

const committing = ref(false)
const fetching = ref(false)
const state = computed(() => git.byWorkspace[props.workspaceId])
const status = computed(() => state.value?.status)
const pushStatus = computed(() => {
  const s = status.value
  if (!s?.isRepo) return { label: '', tone: 'muted', detail: '' }
  if (s.detached) return { label: '分离头指针，无法推送', tone: 'muted', detail: '当前处于分离头指针状态，没有关联分支' }
  if (!s.hasHead) return { label: '尚无提交，暂无可推送内容', tone: 'muted', detail: '当前分支还没有任何提交' }
  if (!s.upstream) {
    return {
      label: '未设置上游分支（尚未推送）',
      tone: 'muted',
      detail: `本地分支 ${s.branch} 未关联远端分支，可在终端执行 git push -u origin ${s.branch}`,
    }
  }
  const up = s.upstream
  if (s.ahead > 0 && s.behind > 0) {
    return {
      label: `已分叉 ↑${s.ahead} ↓${s.behind} · ${up}`,
      tone: 'warn',
      detail: `领先 ${up} ${s.ahead} 个提交，落后 ${s.behind} 个提交`,
    }
  }
  if (s.ahead > 0) {
    return { label: `待推送 ↑${s.ahead} → ${up}`, tone: 'pending', detail: `领先 ${up} ${s.ahead} 个提交，等待推送` }
  }
  if (s.behind > 0) {
    return { label: `待拉取 ↓${s.behind} ← ${up}`, tone: 'behind', detail: `落后 ${up} ${s.behind} 个提交，建议先拉取` }
  }
  return { label: `已同步 · ${up}`, tone: 'synced', detail: `与 ${up} 保持一致` }
})
const stagedFiles = computed(() => (status.value?.files ?? []).filter((f) => f.staged))
const unstagedFiles = computed(() =>
  (status.value?.files ?? []).filter((f) => f.unstaged || f.untracked || f.conflicted),
)
const commitMessage = computed({
  get: () => state.value?.commitMessage ?? '',
  set: (value: string) => {
    if (state.value) state.value.commitMessage = value
  },
})

function letterFor(file: GitFileChange, staged: boolean): string {
  if (file.conflicted) return '!'
  if (file.untracked) return 'U'
  return staged ? gitStatusLetter(file.index) : gitStatusLetter(file.worktree)
}

function letterClass(letter: string): string {
  switch (letter) {
    case 'M':
      return 's-yellow'
    case 'A':
    case 'U':
      return 's-green'
    case 'D':
      return 's-red'
    case 'R':
    case 'C':
      return 's-cyan'
    case '!':
      return 's-red'
    default:
      return 's-gray'
  }
}

function refresh() {
  void git.refresh(props.workspaceId)
}

const pushing = computed(() => state.value?.pushing ?? false)
const canPush = computed(() => {
  const s = status.value
  return !!s?.isRepo && !s.detached && s.hasHead && (s.ahead > 0 || !s.upstream)
})
const unpushedSet = computed(() => new Set(state.value?.unpushed ?? []))
function isUnpushed(sha: string): boolean {
  return unpushedSet.value.has(sha)
}

async function pushNow() {
  if (pushing.value) return
  const result = await git.push(props.workspaceId)
  if (result.ok) ElMessage.success('推送成功')
  else ElMessage.error(result.message || '推送失败')
}

async function fetchRemote() {
  if (fetching.value) return
  fetching.value = true
  try {
    const result = await git.fetch(props.workspaceId)
    if (!result.ok) ElMessage.error(result.message || '获取远端状态失败')
  } finally {
    fetching.value = false
  }
}

async function loadInitial() {
  const s = git.ensure(props.workspaceId)
  if (!s.status || s.loading === false) {
    await git.refresh(props.workspaceId, s.status != null)
  }
  if (s.panelTab === 'history' && !s.logLoaded) void git.loadLog(props.workspaceId)
}

function switchTab(tab: 'changes' | 'history') {
  const s = git.ensure(props.workspaceId)
  s.panelTab = tab
  if (tab === 'history' && !s.logLoaded) void git.loadLog(props.workspaceId)
}

function showError(result: { ok: boolean; message: string }) {
  if (!result.ok && result.message) ElMessage.error(result.message)
}

async function stage(file: GitFileChange) {
  showError(await git.stage(props.workspaceId, [file.path]))
}

async function unstage(file: GitFileChange) {
  showError(await git.unstage(props.workspaceId, [file.path]))
}

async function stageAll() {
  const paths = unstagedFiles.value.map((f) => f.path)
  if (paths.length === 0) return
  showError(await git.stage(props.workspaceId, paths))
}

async function unstageAll() {
  const paths = stagedFiles.value.map((f) => f.path)
  if (paths.length === 0) return
  showError(await git.unstage(props.workspaceId, paths))
}

async function discard(file: GitFileChange) {
  if (file.untracked) {
    try {
      await ElMessageBox.confirm(`删除未跟踪文件「${file.path}」？此操作不可恢复。`, '删除文件', {
        confirmButtonText: '删除',
        cancelButtonText: '取消',
        type: 'warning',
      })
    } catch {
      return
    }
    showError(await git.deleteUntracked(props.workspaceId, [file.path]))
    return
  }
  try {
    await ElMessageBox.confirm(`放弃对「${file.path}」的未暂存修改？此操作不可恢复。`, '放弃修改', {
      confirmButtonText: '放弃修改',
      cancelButtonText: '取消',
      type: 'warning',
    })
  } catch {
    return
  }
  showError(await git.discard(props.workspaceId, [file.path]))
}

function openDiff(file: GitFileChange, staged: boolean) {
  void git.openWorktreeDiff(props.workspaceId, file, staged)
}

async function commit() {
  if (committing.value) return
  const message = commitMessage.value.trim()
  if (!message) {
    ElMessage.warning('请输入提交信息')
    return
  }
  if (stagedFiles.value.length === 0) {
    ElMessage.warning('没有已暂存的更改')
    return
  }
  committing.value = true
  try {
    const result = await git.commit(props.workspaceId, message)
    if (result.ok) ElMessage.success('提交成功')
    else ElMessage.error(result.message || '提交失败')
  } finally {
    committing.value = false
  }
}

async function checkout(name: string) {
  if (name === '__new__') {
    await createBranch()
    return
  }
  if (name === status.value?.branch) return
  const result = await git.checkout(props.workspaceId, name)
  if (!result.ok) ElMessage.error(result.message || '切换分支失败')
}

async function createBranch() {
  try {
    const result = await ElMessageBox.prompt('新分支名称', '新建并切换分支', {
      confirmButtonText: '创建',
      cancelButtonText: '取消',
      inputValidator: (value) => (value && value.trim() ? true : '分支名不能为空'),
    })
    const outcome = await git.createBranch(props.workspaceId, result.value.trim())
    if (!outcome.ok) ElMessage.error(outcome.message || '创建分支失败')
  } catch {
    // 取消
  }
}

function openCommit(sha: string) {
  void git.loadCommitDetail(props.workspaceId, sha)
}

function backToLog() {
  git.closeCommitDetail(props.workspaceId)
}

function openCommitFile(file: { path: string; origPath?: string; status: string }) {
  const detail = state.value?.commitDetail
  if (!detail) return
  void git.openCommitFileDiff(props.workspaceId, detail.commit.sha, file)
}

let pollTimer = 0
let refreshTimer = 0

watch(
  () => files.byWorkspace[props.workspaceId]?.gitVersion ?? 0,
  () => {
    if (refreshTimer) window.clearTimeout(refreshTimer)
    refreshTimer = window.setTimeout(() => {
      refreshTimer = 0
      void git.refresh(props.workspaceId, true)
    }, 400)
  },
)

watch(
  () => props.workspaceId,
  () => {
    git.closeCommitDetail(props.workspaceId)
    void loadInitial()
  },
  { immediate: true },
)

onMounted(() => {
  pollTimer = window.setInterval(() => {
    const s = git.byWorkspace[props.workspaceId]
    if (s && !s.loading && !committing.value) void git.refresh(props.workspaceId, true)
  }, 6000)
})

onBeforeUnmount(() => {
  if (pollTimer) window.clearInterval(pollTimer)
  if (refreshTimer) window.clearTimeout(refreshTimer)
})
</script>

<template>
  <div class="git-panel">
    <div class="git-header">
      <template v-if="status?.isRepo">
        <el-dropdown trigger="click" max-height="320px" @command="checkout">
          <button class="branch-btn" :title="status.upstream ? `当前分支 ${status.branch}，上游 ${status.upstream}` : '切换分支'">
            <span class="branch-icon">⑂</span>
            <span class="branch-name ellipsis">{{ status.branch }}</span>
            <span v-if="status.ahead > 0 || status.behind > 0" class="ab">
              <span v-if="status.ahead > 0">↑{{ status.ahead }}</span>
              <span v-if="status.behind > 0">↓{{ status.behind }}</span>
            </span>
            <span class="caret">▾</span>
          </button>
          <template #dropdown>
            <el-dropdown-menu>
              <el-dropdown-item v-for="b in state?.branches ?? []" :key="b.name" :command="b.name" :disabled="b.current">
                <span class="branch-item">
                  <span class="check">{{ b.current ? '✓' : '' }}</span>
                  <span class="ellipsis">{{ b.name }}</span>
                </span>
              </el-dropdown-item>
              <el-dropdown-item divided command="__new__">＋ 新建分支…</el-dropdown-item>
            </el-dropdown-menu>
          </template>
        </el-dropdown>
        <button class="icon-btn" title="刷新状态" @click="refresh">
          <svg width="13" height="13" viewBox="0 0 14 14">
            <path d="M12 7a5 5 0 1 1-1.5-3.5M12 2.5v2.6H9.4" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round" />
          </svg>
        </button>
      </template>
      <span v-else class="git-title">Git</span>
    </div>

    <template v-if="status?.isRepo">
      <div class="seg">
        <button class="seg-btn" :class="{ active: (state?.panelTab ?? 'changes') === 'changes' }" @click="switchTab('changes')">
          更改
          <span v-if="status.files.length > 0" class="badge">{{ status.files.length }}</span>
        </button>
        <button class="seg-btn" :class="{ active: state?.panelTab === 'history' }" @click="switchTab('history')">历史</button>
      </div>

      <div class="push-status" :class="'push-' + pushStatus.tone" :title="pushStatus.detail">
        <span class="push-dot"></span>
        <span class="push-text ellipsis">{{ pushStatus.label }}</span>
        <button
          v-if="canPush"
          class="link-btn push-go"
          :disabled="pushing"
          :title="status.upstream ? `推送到 ${status.upstream}` : '推送并建立上游分支'"
          @click="pushNow"
        >
          {{ pushing ? '推送中…' : '推送' }}
        </button>
        <button
          class="link-btn push-fetch"
          :disabled="fetching"
          title="从远端获取最新分支状态（git fetch --prune）"
          @click="fetchRemote"
        >
          {{ fetching ? '获取中…' : '获取' }}
        </button>
      </div>

      <div v-if="state?.error" class="git-error">{{ state.error }}</div>

      <!-- 更改 -->
      <div v-if="(state?.panelTab ?? 'changes') === 'changes'" class="git-body">
        <div v-if="status.files.length === 0" class="empty-hint">工作区干净，没有未提交的更改</div>

        <template v-if="stagedFiles.length > 0">
          <div class="section-head">
            <span>已暂存的更改</span>
            <span class="count">{{ stagedFiles.length }}</span>
            <span class="spacer"></span>
            <button class="link-btn" @click="unstageAll">全部取消暂存</button>
          </div>
          <div v-for="file in stagedFiles" :key="'s:' + file.path" class="file-row" @click="openDiff(file, true)">
            <span class="status-letter" :class="letterClass(letterFor(file, true))">{{ letterFor(file, true) }}</span>
            <span class="file-name ellipsis" :title="file.origPath ? `${file.origPath} → ${file.path}` : file.path">
              {{ file.path }}
              <span v-if="file.origPath" class="orig">← {{ file.origPath }}</span>
            </span>
            <span class="row-actions">
              <button class="mini-btn" title="取消暂存" @click.stop="unstage(file)">−</button>
            </span>
          </div>
        </template>

        <template v-if="unstagedFiles.length > 0">
          <div class="section-head">
            <span>更改</span>
            <span class="count">{{ unstagedFiles.length }}</span>
            <span class="spacer"></span>
            <button class="link-btn" @click="stageAll">全部暂存</button>
          </div>
          <div v-for="file in unstagedFiles" :key="'u:' + file.path" class="file-row" @click="openDiff(file, false)">
            <span class="status-letter" :class="letterClass(letterFor(file, false))">{{ letterFor(file, false) }}</span>
            <span class="file-name ellipsis" :title="file.path">{{ file.path }}</span>
            <span class="row-actions">
              <button class="mini-btn" title="暂存" @click.stop="stage(file)">＋</button>
              <button class="mini-btn danger" :title="file.untracked ? '删除文件' : '放弃修改'" @click.stop="discard(file)">↺</button>
            </span>
          </div>
        </template>

        <div class="commit-box">
          <textarea
            v-model="commitMessage"
            class="commit-input"
            rows="3"
            placeholder="提交信息（Ctrl+Enter 提交）"
            @keydown.ctrl.enter.prevent="commit"
          ></textarea>
          <div class="commit-actions">
            <span class="commit-hint">{{ stagedFiles.length }} 个文件已暂存</span>
            <button class="commit-btn" :disabled="committing || stagedFiles.length === 0 || !commitMessage.trim()" @click="commit">
              {{ committing ? '提交中…' : '提交' }}
            </button>
          </div>
        </div>
      </div>

      <!-- 历史 -->
      <div v-else class="git-body">
        <template v-if="state?.commitDetail">
          <div class="detail-head">
            <button class="link-btn" @click="backToLog">← 返回历史</button>
          </div>
          <div class="commit-meta">
            <div class="commit-subject">{{ state.commitDetail.commit.subject }}</div>
            <div class="commit-info">
              {{ state.commitDetail.commit.author }} · {{ formatDateTime(state.commitDetail.commit.date) }}
            </div>
            <div class="commit-sha">{{ state.commitDetail.commit.sha }}</div>
          </div>
          <div class="section-head">
            <span>变更文件</span>
            <span class="count">{{ state.commitDetail.files.length }}</span>
          </div>
          <div
            v-for="file in state.commitDetail.files"
            :key="file.path"
            class="file-row"
            @click="openCommitFile(file)"
          >
            <span class="status-letter" :class="letterClass(gitStatusLetter(file.status.charAt(0)))">{{ gitStatusLetter(file.status.charAt(0)) }}</span>
            <span class="file-name ellipsis" :title="file.path">{{ file.path }}</span>
          </div>
        </template>
        <template v-else>
          <div v-if="state?.logLoading" class="empty-hint">正在加载提交历史…</div>
          <div v-else-if="(state?.log ?? []).length === 0" class="empty-hint">暂无提交记录</div>
          <div
            v-for="commit in state?.log ?? []"
            :key="commit.sha"
            class="log-row"
            :class="{ unpushed: isUnpushed(commit.sha) }"
            @click="openCommit(commit.sha)"
          >
            <div class="log-subject" :title="commit.subject">
              <span class="subject-text ellipsis">{{ commit.subject }}</span>
              <span v-if="isUnpushed(commit.sha)" class="log-unpushed" title="尚未推送到远端">↑</span>
            </div>
            <div class="log-meta">
              <span class="log-sha">{{ commit.sha.slice(0, 7) }}</span>
              <span class="ellipsis">{{ commit.author }}</span>
              <span class="log-time">{{ formatRelativeTime(commit.date) }}</span>
            </div>
          </div>
        </template>
      </div>
    </template>

    <div v-else-if="status && !status.isRepo" class="git-empty">
      <div class="git-empty-title">当前工作空间不是 Git 仓库</div>
      <div class="git-empty-tip">在终端中执行 git init 或切换到已初始化仓库的目录后，刷新即可看到状态。</div>
      <button class="link-btn" @click="refresh">重新检测</button>
    </div>
    <div v-else-if="state?.loading" class="empty-hint">正在读取 Git 状态…</div>
    <div v-else class="empty-hint">等待 Git 状态…</div>
  </div>
</template>

<style scoped>
.git-panel {
  display: flex;
  flex-direction: column;
  height: 100%;
  min-height: 0;
  background: var(--bg-sidebar);
}
.git-header {
  height: 32px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  gap: 2px;
  padding: 0 6px 0 8px;
  border-bottom: 1px solid var(--border-subtle);
}
.git-title {
  font-size: 12px;
  font-weight: 600;
  color: var(--text-dim);
  text-transform: uppercase;
  letter-spacing: 0.4px;
}
.branch-btn {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  height: 24px;
  max-width: 100%;
  border: none;
  background: transparent;
  color: var(--text);
  font-size: 12.5px;
  cursor: pointer;
  padding: 0 6px;
  border-radius: 5px;
  min-width: 0;
  flex: 1;
}
.branch-btn:hover {
  background: var(--bg-hover);
}
.branch-icon {
  color: var(--purple);
  font-size: 13px;
  flex-shrink: 0;
}
.branch-name {
  min-width: 0;
  font-weight: 500;
}
.ab {
  display: inline-flex;
  gap: 4px;
  color: var(--text-muted);
  font-size: 11px;
  flex-shrink: 0;
}
.caret {
  color: var(--text-muted);
  font-size: 10px;
}
.branch-item {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  max-width: 260px;
}
.check {
  width: 12px;
  color: var(--green);
}
.seg {
  display: flex;
  gap: 2px;
  padding: 6px 8px;
  flex-shrink: 0;
}
.seg-btn {
  flex: 1;
  height: 26px;
  border: 1px solid transparent;
  border-radius: 6px;
  background: transparent;
  color: var(--text-dim);
  font-size: 12px;
  cursor: pointer;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 5px;
}
.seg-btn:hover {
  background: var(--bg-hover);
}
.seg-btn.active {
  background: var(--bg-panel-2);
  border-color: var(--border-strong);
  color: var(--text);
}
.badge {
  background: var(--bg-active);
  color: var(--text-dim);
  border-radius: 8px;
  font-size: 10.5px;
  padding: 0 6px;
  line-height: 15px;
}
.push-status {
  display: flex;
  align-items: center;
  gap: 6px;
  margin: 0 8px 6px;
  padding: 5px 8px;
  border-radius: 6px;
  background: var(--bg-panel-2);
  border: 1px solid var(--border-subtle);
  font-size: 11.5px;
  color: var(--text-dim);
  flex-shrink: 0;
}
.push-dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  background: var(--text-muted);
  flex-shrink: 0;
}
.push-text {
  flex: 1;
  min-width: 0;
}
.push-fetch {
  flex-shrink: 0;
}
.push-fetch:disabled {
  color: var(--text-muted);
  cursor: default;
  text-decoration: none;
}
.push-synced .push-dot {
  background: var(--green);
}
.push-pending {
  color: var(--yellow);
}
.push-pending .push-dot {
  background: var(--yellow);
}
.push-behind {
  color: var(--cyan);
}
.push-behind .push-dot {
  background: var(--cyan);
}
.push-warn {
  color: var(--red-text);
}
.push-warn .push-dot {
  background: var(--red);
}
.git-error {
  margin: 0 8px 6px;
  padding: 6px 8px;
  border-radius: 6px;
  background: var(--danger-soft);
  color: var(--red-text);
  font-size: 11.5px;
  word-break: break-all;
}
.git-body {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding-bottom: 10px;
}
.section-head {
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 6px 10px 4px;
  font-size: 11.5px;
  color: var(--text-muted);
  font-weight: 600;
  letter-spacing: 0.2px;
}
.section-head .count {
  background: var(--bg-panel-2);
  border-radius: 8px;
  padding: 0 6px;
  font-weight: 400;
  font-size: 10.5px;
}
.spacer {
  flex: 1;
}
.link-btn {
  border: none;
  background: transparent;
  color: var(--accent-hover);
  font-size: 11.5px;
  cursor: pointer;
  padding: 0 2px;
}
.link-btn:hover {
  text-decoration: underline;
}
.file-row {
  display: flex;
  align-items: center;
  gap: 7px;
  padding: 4px 8px 4px 12px;
  height: 26px;
  cursor: pointer;
  font-size: 12.5px;
  color: var(--text-dim);
}
.file-row:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.status-letter {
  width: 14px;
  text-align: center;
  font-family: var(--font-mono);
  font-size: 11.5px;
  font-weight: 700;
  flex-shrink: 0;
}
.s-yellow {
  color: var(--yellow);
}
.s-green {
  color: var(--green);
}
.s-red {
  color: var(--red);
}
.s-cyan {
  color: var(--cyan);
}
.s-gray {
  color: var(--text-muted);
}
.file-name {
  flex: 1;
  min-width: 0;
}
.orig {
  color: var(--text-muted);
  font-size: 11px;
}
.row-actions {
  display: flex;
  gap: 2px;
  flex-shrink: 0;
  opacity: 0;
}
.file-row:hover .row-actions {
  opacity: 1;
}
.mini-btn {
  width: 20px;
  height: 20px;
  border: none;
  border-radius: 4px;
  background: transparent;
  color: var(--text-dim);
  cursor: pointer;
  font-size: 13px;
  line-height: 1;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  padding: 0;
}
.mini-btn:hover {
  background: var(--bg-active);
  color: var(--text);
}
.mini-btn.danger:hover {
  background: var(--danger-soft);
  color: var(--red-text);
}
.commit-box {
  margin: 12px 10px 4px;
  border-top: 1px solid var(--border-subtle);
  padding-top: 10px;
}
.commit-input {
  width: 100%;
  resize: vertical;
  min-height: 62px;
  background: var(--bg-input);
  border: 1px solid var(--border-strong);
  border-radius: 6px;
  color: var(--text);
  padding: 7px 9px;
  font-size: 12.5px;
  font-family: inherit;
  outline: none;
}
.commit-input:focus {
  border-color: var(--focus);
}
.commit-actions {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin-top: 8px;
}
.commit-hint {
  font-size: 11.5px;
  color: var(--text-muted);
}
.commit-btn {
  height: 28px;
  padding: 0 16px;
  border: none;
  border-radius: 6px;
  background: var(--btn-primary);
  color: var(--on-accent);
  font-size: 12.5px;
  font-weight: 500;
  cursor: pointer;
}
.commit-btn:hover {
  background: var(--btn-primary-hover);
}
.commit-btn:disabled {
  background: var(--bg-active);
  color: var(--text-muted);
  cursor: default;
}
.log-row {
  padding: 7px 12px;
  border-bottom: 1px solid var(--border-subtle);
  cursor: pointer;
}
.log-row:hover {
  background: var(--bg-hover);
}
.log-row.unpushed {
  background: var(--warn-bg);
}
.log-row.unpushed:hover {
  background: var(--warn-bg);
  filter: brightness(1.15);
}
.log-subject {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
  margin-bottom: 2px;
}
.subject-text {
  flex: 1;
  min-width: 0;
  color: var(--text);
  font-size: 12.5px;
}
.log-unpushed {
  flex-shrink: 0;
  width: 16px;
  height: 16px;
  border-radius: 50%;
  background: var(--yellow);
  color: var(--bg-sidebar);
  font-size: 10px;
  font-weight: 700;
  line-height: 16px;
  text-align: center;
  pointer-events: none;
}
.push-go {
  flex-shrink: 0;
}
.log-meta {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 11px;
  color: var(--text-muted);
}
.log-sha {
  font-family: var(--font-mono);
  color: var(--accent-hover);
}
.log-time {
  margin-left: auto;
  white-space: nowrap;
}
.detail-head {
  padding: 8px 10px 2px;
}
.commit-meta {
  margin: 4px 10px 8px;
  padding: 10px;
  background: var(--bg-panel-2);
  border: 1px solid var(--border);
  border-radius: 7px;
}
.commit-subject {
  font-size: 13px;
  color: var(--text);
  font-weight: 500;
  word-break: break-word;
}
.commit-info {
  margin-top: 6px;
  font-size: 11.5px;
  color: var(--text-muted);
}
.commit-sha {
  margin-top: 3px;
  font-family: var(--font-mono);
  font-size: 11px;
  color: var(--text-muted);
  word-break: break-all;
}
.git-empty {
  flex: 1;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 8px;
  padding: 24px;
  text-align: center;
}
.git-empty-title {
  color: var(--text-dim);
  font-size: 13px;
}
.git-empty-tip {
  color: var(--text-muted);
  font-size: 12px;
  line-height: 1.6;
}
</style>
