<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { useGitStore } from '@/stores/git'
import { useFilesStore } from '@/stores/files'
import type { GitBranch, GitFileChange, GitStash, GitTag } from '@/bridge/contracts'
import { formatDateTime, gitStatusLetter } from '@/utils/format'
import ContextMenu, { type ContextMenuItem } from '@/components/common/ContextMenu.vue'
import GitGraph from './GitGraph.vue'
import ConflictMergeDialog from './ConflictMergeDialog.vue'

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
const localBranches = computed(() => (state.value?.branches ?? []).filter((b) => !b.remote))
const remoteBranches = computed(() => (state.value?.branches ?? []).filter((b) => b.remote))
const localBranchNames = computed(() => localBranches.value.map((b) => b.name))
const stashes = computed(() => state.value?.stashes ?? [])
const conflictedFiles = computed(() => (status.value?.files ?? []).filter((f) => f.conflicted))
const commitMessage = computed({
  get: () => state.value?.commitMessage ?? '',
  set: (value: string) => {
    if (state.value) state.value.commitMessage = value
  },
})

const amend = computed({
  get: () => state.value?.amend ?? false,
  set: (value: boolean) => {
    if (state.value) state.value.amend = value
  },
})

const commitInput = ref<HTMLTextAreaElement>()
let historyCursor = -1
let historyDraft = ''
let historyDraftAmend = false
const showOutput = ref(false)
const mergePath = ref('')
const fileMenu = ref<{ x: number; y: number; file: GitFileChange; staged: boolean } | null>(null)

async function toggleAmend(value: boolean) {
  if (!state.value) return
  if (value && !status.value?.hasHead) return
  if (value && !commitMessage.value.trim()) {
    try {
      const message = await git.headMessage(props.workspaceId)
      if (message) commitMessage.value = message
    } catch {
      // 读取失败时保持空输入
    }
  }
  amend.value = value
}

function onCommitInput() {
  historyCursor = -1
  historyDraft = ''
}

function setCommitText(value: string) {
  commitMessage.value = value
  void nextTick(() => {
    const el = commitInput.value
    if (!el) return
    el.focus()
    const end = el.value.length
    el.setSelectionRange(end, end)
  })
}

function onCommitKeydown(event: KeyboardEvent) {
  const el = event.target as HTMLTextAreaElement
  if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
    event.preventDefault()
    void commit()
    return
  }
  if (event.shiftKey || event.altKey || event.ctrlKey || event.metaKey) return
  if (event.key !== 'ArrowUp' && event.key !== 'ArrowDown') return
  if (el.selectionStart !== el.selectionEnd) return
  const value = el.value
  const history = git.commitHistory
  if (event.key === 'ArrowUp') {
    // 仅当光标位于第一行时才切换历史，避免干扰多行编辑
    if (value.lastIndexOf('\n', el.selectionStart - 1) !== -1) return
    if (history.length === 0) return
    if (historyCursor === -1) {
      historyDraft = value
      historyDraftAmend = amend.value
      historyCursor = 0
    } else if (historyCursor < history.length - 1) {
      historyCursor++
    } else {
      return
    }
    event.preventDefault()
    setCommitText(history[historyCursor])
    return
  }
  // ArrowDown：仅当光标位于最后一行时才切换历史
  if (value.indexOf('\n', el.selectionStart) !== -1) return
  if (historyCursor === -1) return
  event.preventDefault()
  if (historyCursor > 0) {
    historyCursor--
    setCommitText(history[historyCursor])
  } else {
    historyCursor = -1
    setCommitText(historyDraft)
    amend.value = historyDraftAmend
  }
}

function openFileMenu(event: MouseEvent, file: GitFileChange, staged: boolean) {
  fileMenu.value = { x: event.clientX, y: event.clientY, file, staged }
}

function closeFileMenu() {
  fileMenu.value = null
}

const fileMenuItems = computed<ContextMenuItem[]>(() => {
  const current = fileMenu.value
  if (!current) return []
  const { file, staged } = current
  const items: ContextMenuItem[] = []
  if (file.conflicted) {
    items.push(
      { label: '打开合并编辑器…', action: () => openMerge(file) },
      { separator: true },
      { label: '接受当前版本（ours）', action: () => void resolveConflict(file, 'ours') },
      { label: '接受传入版本（theirs）', action: () => void resolveConflict(file, 'theirs') },
      { label: '接受两者（当前 + 传入）', action: () => void resolveConflict(file, 'both') },
      { separator: true },
    )
  }
  if (staged) {
    items.push({ label: '取消暂存此文件', action: () => void unstage(file) })
  } else {
    items.push({ label: '暂存此文件', action: () => void stage(file) })
  }
  items.push({ label: '打开差异', action: () => openDiff(file, staged) })
  if (!staged && !file.conflicted) {
    items.push({
      label: file.untracked ? '删除未跟踪文件' : '放弃更改',
      danger: true,
      action: () => void discard(file),
    })
  }
  items.push(
    { separator: true },
    { label: '复制相对路径', action: () => void copyFilePath(file.path, false) },
    { label: '复制完整路径', action: () => void copyFilePath(file.path, true) },
  )
  return items
})

async function resolveConflict(file: GitFileChange, resolution: 'ours' | 'theirs' | 'both') {
  const result = await git.resolveConflict(props.workspaceId, file.path, resolution)
  if (result.ok) ElMessage.success('冲突已解决')
  else ElMessage.error(result.message || '解决冲突失败')
}

function openMerge(file: GitFileChange) {
  mergePath.value = file.path
}

async function copyFilePath(path: string, full: boolean) {
  let text = path
  if (full) {
    const root = status.value?.repoRoot ?? ''
    text = root ? `${root}\\${path.replace(/\//g, '\\')}` : path
  }
  try {
    await navigator.clipboard.writeText(text)
    ElMessage.success('已复制路径')
  } catch {
    ElMessage.error('复制失败')
  }
}

function toggleFileStage(file: GitFileChange, staged: boolean) {
  if (staged) void unstage(file)
  else void stage(file)
}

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
const pulling = computed(() => state.value?.pulling ?? false)
const syncing = computed(() => state.value?.syncing ?? false)
const busyRemote = computed(() => pushing.value || pulling.value || syncing.value)
const canPush = computed(() => {
  const s = status.value
  return !!s?.isRepo && !s.detached && s.hasHead && (s.ahead > 0 || !s.upstream)
})
const canCommit = computed(() => {
  const s = status.value
  if (!s?.isRepo || committing.value) return false
  if (!commitMessage.value.trim()) return false
  if (amend.value) return s.hasHead
  return stagedFiles.value.length > 0
})
async function pushNow() {
  if (busyRemote.value) return
  const result = await git.push(props.workspaceId)
  if (result.ok) ElMessage.success('推送成功')
  else ElMessage.error(result.message || '推送失败')
}

async function pullNow() {
  if (busyRemote.value) return
  const result = await git.pull(props.workspaceId)
  if (result.ok) ElMessage.success('拉取成功')
  else ElMessage.error(result.message || '拉取失败')
}

async function syncNow() {
  if (busyRemote.value) return
  const result = await git.sync(props.workspaceId)
  if (result.ok) ElMessage.success('同步成功')
  else ElMessage.error(result.message || '同步失败')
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
  if (s.panelTab === 'history') {
    if (!s.logLoaded) void git.loadLog(props.workspaceId)
    void git.loadGraph(props.workspaceId)
  }
}

function switchTab(tab: 'changes' | 'history') {
  const s = git.ensure(props.workspaceId)
  s.panelTab = tab
  if (tab === 'history') {
    if (!s.logLoaded) void git.loadLog(props.workspaceId)
    void git.loadGraph(props.workspaceId)
  }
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

async function commit(mode: 'commit' | 'push' | 'sync' = 'commit') {
  if (committing.value) return
  const message = commitMessage.value.trim()
  if (!message) {
    ElMessage.warning('请输入提交信息')
    return
  }
  if (!amend.value && stagedFiles.value.length === 0) {
    ElMessage.warning('没有已暂存的更改')
    return
  }
  if (amend.value && !status.value?.hasHead) {
    ElMessage.warning('当前分支还没有可修补的提交')
    return
  }
  committing.value = true
  try {
    const result =
      mode === 'push'
        ? await git.commitAndPush(props.workspaceId, message, amend.value)
        : mode === 'sync'
          ? await git.commitAndSync(props.workspaceId, message, amend.value)
          : await git.commit(props.workspaceId, message, amend.value)
    if (result.ok) {
      ElMessage.success(mode === 'push' ? '提交并推送成功' : mode === 'sync' ? '提交并同步成功' : '提交成功')
    } else {
      ElMessage.error(result.message || (mode === 'commit' ? '提交失败' : mode === 'push' ? '提交并推送失败' : '提交并同步失败'))
    }
  } finally {
    committing.value = false
  }
}

async function checkout(command: string) {
  if (!command) return
  if (command === '__new__') {
    await createBranch()
    return
  }
  if (command === '__newtag__') {
    await createTag()
    return
  }
  if (command.startsWith('tag:')) return
  if (command.startsWith('remote:')) {
    const name = command.slice('remote:'.length)
    const branch = state.value?.branches.find((b) => b.remote && b.name === name)
    if (!branch) return
    const result = await git.checkoutBranch(props.workspaceId, branch)
    if (!result.ok) ElMessage.error(result.message || '切换分支失败')
    return
  }
  if (command.startsWith('branch:')) {
    const name = command.slice('branch:'.length)
    if (name === status.value?.branch) return
    const result = await git.checkout(props.workspaceId, name)
    if (!result.ok) ElMessage.error(result.message || '切换分支失败')
  }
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

async function mergeBranch(branch: GitBranch) {
  try {
    await ElMessageBox.confirm(`将「${branch.name}」合并到当前分支 ${status.value?.branch}？`, '合并分支', {
      confirmButtonText: '合并',
      cancelButtonText: '取消',
      type: 'warning',
    })
  } catch {
    return
  }
  const result = await git.mergeBranch(props.workspaceId, branch.name)
  if (result.ok) ElMessage.success(`已合并 ${branch.name}`)
  else ElMessage.error(result.message || '合并失败')
}

async function rebaseBranch(branch: GitBranch) {
  try {
    await ElMessageBox.confirm(`将当前分支 ${status.value?.branch} 变基到「${branch.name}」？`, '变基', {
      confirmButtonText: '变基',
      cancelButtonText: '取消',
      type: 'warning',
    })
  } catch {
    return
  }
  const result = await git.rebaseBranch(props.workspaceId, branch.name)
  if (result.ok) ElMessage.success(`已变基到 ${branch.name}`)
  else ElMessage.error(result.message || '变基失败')
}

async function renameBranch(branch: GitBranch) {
  try {
    const result = await ElMessageBox.prompt('新分支名称', `重命名分支 ${branch.name}`, {
      confirmButtonText: '重命名',
      cancelButtonText: '取消',
      inputValue: branch.name,
      inputValidator: (value) => (value && value.trim() ? true : '分支名不能为空'),
    })
    const newName = result.value.trim()
    if (newName === branch.name) return
    const outcome = await git.renameBranch(props.workspaceId, branch.name, newName)
    if (!outcome.ok) ElMessage.error(outcome.message || '重命名分支失败')
  } catch {
    // 取消
  }
}

async function removeBranch(branch: GitBranch) {
  try {
    await ElMessageBox.confirm(`删除本地分支「${branch.name}」？`, '删除分支', {
      confirmButtonText: '删除',
      cancelButtonText: '取消',
      type: 'warning',
    })
  } catch {
    return
  }
  let result = await git.deleteBranch(props.workspaceId, branch.name, false)
  if (!result.ok && /not fully merged|未完全合并/i.test(result.message)) {
    try {
      await ElMessageBox.confirm(`分支「${branch.name}」尚未完全合并，仍要强制删除吗？`, '强制删除分支', {
        confirmButtonText: '强制删除',
        cancelButtonText: '取消',
        type: 'warning',
      })
    } catch {
      return
    }
    result = await git.deleteBranch(props.workspaceId, branch.name, true)
  }
  if (!result.ok) ElMessage.error(result.message || '删除分支失败')
}

async function createTag() {
  try {
    const result = await ElMessageBox.prompt('标签名称（在当前 HEAD 创建轻量标签）', '新建标签', {
      confirmButtonText: '创建',
      cancelButtonText: '取消',
      inputValidator: (value) => (value && value.trim() ? true : '标签名不能为空'),
    })
    const outcome = await git.createTag(props.workspaceId, result.value.trim())
    if (outcome.ok) ElMessage.success('标签已创建')
    else ElMessage.error(outcome.message || '创建标签失败')
  } catch {
    // 取消
  }
}

async function removeTag(tag: GitTag) {
  try {
    await ElMessageBox.confirm(`删除标签「${tag.name}」？`, '删除标签', {
      confirmButtonText: '删除',
      cancelButtonText: '取消',
      type: 'warning',
    })
  } catch {
    return
  }
  const result = await git.deleteTag(props.workspaceId, tag.name)
  if (!result.ok) ElMessage.error(result.message || '删除标签失败')
}

async function stashCommand(command: string) {
  if (command === 'save') {
    await saveStash(false)
  } else if (command === 'save-untracked') {
    await saveStash(true)
  } else if (command === 'pop-latest') {
    const latest = stashes.value[0]
    if (latest) await popStash(latest)
  }
}

async function saveStash(includeUntracked: boolean) {
  let message = ''
  try {
    const result = await ElMessageBox.prompt('储藏说明（可留空）', includeUntracked ? '储藏更改（含未跟踪文件）' : '储藏更改', {
      confirmButtonText: '储藏',
      cancelButtonText: '取消',
      inputValue: '',
      inputValidator: () => true,
    })
    message = result.value.trim()
  } catch {
    return
  }
  const result = await git.saveStash(props.workspaceId, message, includeUntracked)
  if (result.ok) ElMessage.success('已储藏更改')
  else ElMessage.error(result.message || '储藏失败')
}

async function applyStash(stash: GitStash) {
  const result = await git.applyStash(props.workspaceId, stash.ref)
  if (result.ok) ElMessage.success('已应用储藏')
  else ElMessage.error(result.message || '应用储藏失败')
}

async function popStash(stash: GitStash) {
  const result = await git.popStash(props.workspaceId, stash.ref)
  if (result.ok) ElMessage.success('已弹出储藏')
  else ElMessage.error(result.message || '弹出储藏失败')
}

async function dropStash(stash: GitStash) {
  try {
    await ElMessageBox.confirm(`丢弃储藏「${stash.message}」？此操作不可恢复。`, '丢弃储藏', {
      confirmButtonText: '丢弃',
      cancelButtonText: '取消',
      type: 'warning',
    })
  } catch {
    return
  }
  const result = await git.dropStash(props.workspaceId, stash.ref)
  if (!result.ok) ElMessage.error(result.message || '丢弃储藏失败')
}

async function copySha(sha: string) {
  try {
    await navigator.clipboard.writeText(sha)
    ElMessage.success('已复制提交 SHA')
  } catch {
    ElMessage.error('复制失败')
  }
}

async function revertCommit(sha: string) {
  try {
    await ElMessageBox.confirm(`回滚提交 ${sha.slice(0, 7)}？将创建一个反向提交。`, '回滚提交', {
      confirmButtonText: '回滚',
      cancelButtonText: '取消',
      type: 'warning',
    })
  } catch {
    return
  }
  const result = await git.revertCommit(props.workspaceId, sha)
  if (result.ok) ElMessage.success('回滚成功')
  else ElMessage.error(result.message || '回滚失败')
}

async function cherryPickCommit(sha: string) {
  try {
    await ElMessageBox.confirm(`将提交 ${sha.slice(0, 7)} 拣选到当前分支？`, 'Cherry-Pick', {
      confirmButtonText: '拣选',
      cancelButtonText: '取消',
      type: 'warning',
    })
  } catch {
    return
  }
  const result = await git.cherryPickCommit(props.workspaceId, sha)
  if (result.ok) ElMessage.success('拣选成功')
  else ElMessage.error(result.message || '拣选失败')
}

async function resetCommit(sha: string, mode: 'soft' | 'mixed' | 'hard') {
  const modeLabel = mode === 'soft' ? 'Soft（保留暂存区和工作区）' : mode === 'mixed' ? 'Mixed（保留工作区）' : 'Hard（丢弃暂存区和工作区修改）'
  try {
    await ElMessageBox.confirm(`将当前分支重置到 ${sha.slice(0, 7)}，模式：${modeLabel}？`, '重置分支', {
      confirmButtonText: mode === 'hard' ? '强制重置' : '重置',
      cancelButtonText: '取消',
      type: 'warning',
    })
  } catch {
    return
  }
  const result = await git.resetCommit(props.workspaceId, sha, mode)
  if (result.ok) ElMessage.success('已重置分支')
  else ElMessage.error(result.message || '重置失败')
}

function resetCommand(command: string) {
  const sha = state.value?.commitDetail?.commit.sha
  if (!sha) return
  if (command === 'soft' || command === 'mixed' || command === 'hard') void resetCommit(sha, command)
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
              <el-dropdown-item
                v-for="b in localBranches"
                :key="'l:' + b.name"
                :command="'branch:' + b.name"
              >
                <span class="branch-item">
                  <span class="check">{{ b.current ? '✓' : '' }}</span>
                  <span class="ellipsis branch-item-name">{{ b.name }}</span>
                  <span v-if="b.track" class="branch-track">{{ b.track }}</span>
                  <span class="branch-actions">
                    <button v-if="!b.current" class="mini-btn" title="合并到当前分支" @click.stop="mergeBranch(b)">合</button>
                    <button v-if="!b.current" class="mini-btn" title="将当前分支变基到该分支" @click.stop="rebaseBranch(b)">基</button>
                    <button class="mini-btn" title="重命名分支" @click.stop="renameBranch(b)">改</button>
                    <button v-if="!b.current" class="mini-btn danger" title="删除分支" @click.stop="removeBranch(b)">删</button>
                  </span>
                </span>
              </el-dropdown-item>
              <template v-if="remoteBranches.length > 0">
                <el-dropdown-item divided disabled class="branch-section">远端分支</el-dropdown-item>
                <el-dropdown-item
                  v-for="b in remoteBranches"
                  :key="'r:' + b.name"
                  :command="'remote:' + b.name"
                >
                  <span class="branch-item">
                    <span class="check"></span>
                    <span class="ellipsis branch-item-name">{{ b.name }}</span>
                    <span class="branch-tag">远端</span>
                  </span>
                </el-dropdown-item>
              </template>
              <template v-if="(state?.tags ?? []).length > 0">
                <el-dropdown-item divided disabled class="branch-section">标签</el-dropdown-item>
                <el-dropdown-item v-for="t in state?.tags ?? []" :key="'t:' + t.name" :command="'tag:' + t.name">
                  <span class="branch-item">
                    <span class="check"></span>
                    <span class="ellipsis branch-item-name">{{ t.name }}</span>
                    <span class="branch-actions">
                      <button class="mini-btn danger" title="删除标签" @click.stop="removeTag(t)">删</button>
                    </span>
                  </span>
                </el-dropdown-item>
              </template>
              <el-dropdown-item divided command="__new__">＋ 新建分支…</el-dropdown-item>
              <el-dropdown-item command="__newtag__">＋ 新建标签…</el-dropdown-item>
            </el-dropdown-menu>
          </template>
        </el-dropdown>
        <button class="icon-btn" title="刷新状态" @click="refresh">
          <svg width="13" height="13" viewBox="0 0 14 14">
            <path d="M12 7a5 5 0 1 1-1.5-3.5M12 2.5v2.6H9.4" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round" />
          </svg>
        </button>
        <el-dropdown trigger="click" @command="stashCommand">
          <button class="icon-btn stash-btn" title="储藏更改">⤓</button>
          <template #dropdown>
            <el-dropdown-menu>
              <el-dropdown-item command="save">储藏更改</el-dropdown-item>
              <el-dropdown-item command="save-untracked">储藏更改（含未跟踪文件）</el-dropdown-item>
              <el-dropdown-item v-if="stashes.length > 0" divided command="pop-latest">弹出最近储藏</el-dropdown-item>
            </el-dropdown-menu>
          </template>
        </el-dropdown>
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
          :disabled="busyRemote"
          :title="status.upstream ? `推送到 ${status.upstream}` : '推送并建立上游分支'"
          @click="pushNow"
        >
          {{ pushing ? '推送中…' : '推送' }}
        </button>
        <button
          v-if="status.upstream"
          class="link-btn push-go"
          :disabled="busyRemote"
          :title="`从 ${status.upstream} 拉取`"
          @click="pullNow"
        >
          {{ pulling ? '拉取中…' : '拉取' }}
        </button>
        <button
          v-if="status.upstream"
          class="link-btn push-go"
          :disabled="busyRemote"
          title="先拉取再推送"
          @click="syncNow"
        >
          {{ syncing ? '同步中…' : '同步' }}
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
      <div v-if="state?.lastOutput" class="output-bar">
        <button class="link-btn" @click="showOutput = !showOutput">
          {{ showOutput ? '收起 Git 输出' : '查看 Git 输出' }}
        </button>
        <pre v-if="showOutput" class="git-output">{{ state.lastOutput }}</pre>
      </div>

      <!-- 更改 -->
      <div v-if="(state?.panelTab ?? 'changes') === 'changes'" class="git-body">
        <div v-if="status.files.length === 0" class="empty-hint">工作区干净，没有未提交的更改</div>
        <div v-if="conflictedFiles.length > 0" class="conflict-banner">
          有 {{ conflictedFiles.length }} 个文件存在合并冲突，可右键选择接受当前 / 传入 / 两者
        </div>

        <template v-if="stagedFiles.length > 0">
          <div class="section-head">
            <span>已暂存的更改</span>
            <span class="count">{{ stagedFiles.length }}</span>
            <span class="spacer"></span>
            <button class="link-btn" @click="unstageAll">全部取消暂存</button>
          </div>
          <div
            v-for="file in stagedFiles"
            :key="'s:' + file.path"
            class="file-row"
            @click="openDiff(file, true)"
            @contextmenu.prevent.stop="openFileMenu($event, file, true)"
          >
            <input
              class="file-check"
              type="checkbox"
              :checked="true"
              title="取消暂存"
              @click.stop
              @change="toggleFileStage(file, true)"
            />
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
          <div
            v-for="file in unstagedFiles"
            :key="'u:' + file.path"
            class="file-row"
            @click="openDiff(file, false)"
            @contextmenu.prevent.stop="openFileMenu($event, file, false)"
          >
            <input
              class="file-check"
              type="checkbox"
              :checked="false"
              title="暂存"
              @click.stop
              @change="toggleFileStage(file, false)"
            />
            <span class="status-letter" :class="letterClass(letterFor(file, false))">{{ letterFor(file, false) }}</span>
            <span class="file-name ellipsis" :title="file.path">{{ file.path }}</span>
            <span class="row-actions">
              <template v-if="file.conflicted">
                <button class="mini-btn" title="打开合并编辑器" @click.stop="openMerge(file)">并</button>
                <button class="mini-btn" title="接受当前版本（ours）" @click.stop="resolveConflict(file, 'ours')">当</button>
                <button class="mini-btn" title="接受传入版本（theirs）" @click.stop="resolveConflict(file, 'theirs')">传</button>
                <button class="mini-btn" title="接受两者（当前 + 传入）" @click.stop="resolveConflict(file, 'both')">双</button>
              </template>
              <button class="mini-btn" title="暂存" @click.stop="stage(file)">＋</button>
              <button v-if="!file.conflicted" class="mini-btn danger" :title="file.untracked ? '删除文件' : '放弃修改'" @click.stop="discard(file)">↺</button>
            </span>
          </div>
        </template>

        <template v-if="stashes.length > 0">
          <div class="section-head">
            <span>储藏</span>
            <span class="count">{{ stashes.length }}</span>
          </div>
          <div v-for="stash in stashes" :key="stash.ref" class="stash-row" :title="stash.message">
            <span class="stash-icon">⚑</span>
            <span class="stash-message ellipsis">{{ stash.message }}</span>
            <span class="row-actions">
              <button class="mini-btn" title="弹出储藏（应用并从列表移除）" @click="popStash(stash)">↥</button>
              <button class="mini-btn" title="应用储藏（保留在列表）" @click="applyStash(stash)">✓</button>
              <button class="mini-btn danger" title="丢弃储藏" @click="dropStash(stash)">✕</button>
            </span>
          </div>
        </template>

        <div class="commit-box">
          <textarea
            ref="commitInput"
            v-model="commitMessage"
            class="commit-input"
            rows="3"
            placeholder="提交信息（Ctrl+Enter 提交，↑↓ 取回历史）"
            @input="onCommitInput"
            @keydown="onCommitKeydown"
          ></textarea>
          <div class="commit-actions">
            <label class="amend-toggle" :class="{ disabled: !status.hasHead }" :title="status.hasHead ? '修补上一次提交（git commit --amend）' : '当前分支还没有提交'">
              <input
                type="checkbox"
                :checked="amend"
                :disabled="!status.hasHead || committing"
                @change="toggleAmend(($event.target as HTMLInputElement).checked)"
              />
              <span>Amend</span>
            </label>
            <span class="spacer"></span>
            <div class="commit-btn-group">
              <button class="commit-btn" :disabled="!canCommit" @click="commit()">
                {{ committing ? '提交中…' : amend ? '修补提交' : '提交' }}
              </button>
              <el-dropdown trigger="click" :disabled="!canCommit" @command="(cmd: string) => commit(cmd as 'push' | 'sync')">
                <button class="commit-more" :disabled="!canCommit" title="更多提交操作">▾</button>
                <template #dropdown>
                  <el-dropdown-menu>
                    <el-dropdown-item command="push" :disabled="!status.upstream">提交并推送</el-dropdown-item>
                    <el-dropdown-item command="sync" :disabled="!status.upstream">提交并同步</el-dropdown-item>
                  </el-dropdown-menu>
                </template>
              </el-dropdown>
            </div>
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
            <div v-if="(state.commitDetail.commit.parents ?? []).length > 0" class="commit-parents">
              父提交：
              <span v-for="parent in state.commitDetail.commit.parents" :key="parent" class="parent-sha">{{ parent.slice(0, 7) }}</span>
            </div>
            <pre v-if="state.commitDetail.commit.body" class="commit-body">{{ state.commitDetail.commit.body }}</pre>
            <div class="commit-actions-row">
              <button class="link-btn" @click="copySha(state.commitDetail.commit.sha)">复制 SHA</button>
              <button class="link-btn" @click="revertCommit(state.commitDetail.commit.sha)">回滚</button>
              <button class="link-btn" @click="cherryPickCommit(state.commitDetail.commit.sha)">Cherry-Pick</button>
              <el-dropdown trigger="click" @command="resetCommand">
                <button class="link-btn">重置到此提交 ▾</button>
                <template #dropdown>
                  <el-dropdown-menu>
                    <el-dropdown-item command="soft">Soft（保留暂存区和工作区）</el-dropdown-item>
                    <el-dropdown-item command="mixed">Mixed（保留工作区）</el-dropdown-item>
                    <el-dropdown-item command="hard" divided>Hard（丢弃所有修改）</el-dropdown-item>
                  </el-dropdown-menu>
                </template>
              </el-dropdown>
            </div>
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
          <GitGraph
            :commits="state?.graph ?? []"
            :unpushed="state?.unpushed ?? []"
            :local-branches="localBranchNames"
            :loading="state?.graphLoading || (!state?.graphLoaded && (state?.logLoading ?? false))"
            @select="openCommit"
          />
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

    <ContextMenu
      v-if="fileMenu"
      :x="fileMenu.x"
      :y="fileMenu.y"
      :items="fileMenuItems"
      @close="closeFileMenu"
    />

    <ConflictMergeDialog
      v-if="mergePath"
      :workspace-id="workspaceId"
      :path="mergePath"
      @close="mergePath = ''"
      @resolved="mergePath = ''"
    />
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
  width: 100%;
  max-width: 280px;
  min-width: 0;
}
.branch-item-name {
  flex: 1;
  min-width: 0;
}
.branch-track {
  flex-shrink: 0;
  font-size: 10.5px;
  color: var(--text-muted);
}
.branch-tag {
  flex-shrink: 0;
  font-size: 10px;
  color: var(--text-muted);
  border: 1px solid var(--border-subtle);
  border-radius: 6px;
  padding: 0 4px;
  line-height: 14px;
}
.branch-actions {
  display: inline-flex;
  align-items: center;
  gap: 1px;
  flex-shrink: 0;
  opacity: 0;
}
.branch-item:hover .branch-actions {
  opacity: 1;
}
.branch-actions .mini-btn {
  width: 18px;
  height: 18px;
  font-size: 10.5px;
}
.branch-section {
  font-size: 11px !important;
  color: var(--text-muted) !important;
  cursor: default !important;
  min-height: 22px !important;
  line-height: 22px !important;
}
.stash-btn {
  font-size: 14px;
}
.conflict-banner {
  margin: 0 8px 6px;
  padding: 5px 8px;
  border-radius: 6px;
  background: var(--danger-soft);
  color: var(--red-text);
  font-size: 11.5px;
  line-height: 1.5;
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
  gap: 8px;
  margin-top: 8px;
}
.commit-hint {
  font-size: 11.5px;
  color: var(--text-muted);
}
.amend-toggle {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  font-size: 11.5px;
  color: var(--text-dim);
  cursor: pointer;
  user-select: none;
}
.amend-toggle input {
  margin: 0;
  accent-color: var(--accent);
  cursor: pointer;
}
.amend-toggle.disabled {
  color: var(--text-muted);
  cursor: default;
}
.commit-btn-group {
  display: inline-flex;
  align-items: stretch;
}
.commit-btn-group .commit-btn {
  border-top-right-radius: 0;
  border-bottom-right-radius: 0;
}
.commit-more {
  height: 28px;
  width: 24px;
  border: none;
  border-left: 1px solid var(--border-subtle);
  border-radius: 0 6px 6px 0;
  background: var(--btn-primary);
  color: var(--on-accent);
  font-size: 11px;
  cursor: pointer;
  padding: 0;
}
.commit-more:hover {
  background: var(--btn-primary-hover);
}
.commit-more:disabled {
  background: var(--bg-active);
  color: var(--text-muted);
  cursor: default;
}
.file-check {
  margin: 0 1px 0 0;
  width: 13px;
  height: 13px;
  flex-shrink: 0;
  accent-color: var(--accent);
  cursor: pointer;
}
.output-bar {
  margin: 0 8px 6px;
  font-size: 11.5px;
  flex-shrink: 0;
}
.git-output {
  margin: 6px 0 0;
  padding: 6px 8px;
  max-height: 140px;
  overflow: auto;
  border-radius: 6px;
  background: var(--bg-panel-2);
  border: 1px solid var(--border-subtle);
  color: var(--text-dim);
  font-family: var(--font-mono);
  font-size: 11px;
  line-height: 1.5;
  white-space: pre-wrap;
  word-break: break-all;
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
.commit-parents {
  margin-top: 5px;
  font-size: 11px;
  color: var(--text-muted);
}
.parent-sha {
  font-family: var(--font-mono);
  color: var(--accent-hover);
  margin-right: 6px;
}
.commit-body {
  margin: 8px 0 0;
  padding-top: 8px;
  border-top: 1px solid var(--border-subtle);
  font-family: inherit;
  font-size: 12px;
  line-height: 1.55;
  color: var(--text-dim);
  white-space: pre-wrap;
  word-break: break-word;
}
.commit-actions-row {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 10px;
  margin-top: 8px;
  padding-top: 8px;
  border-top: 1px solid var(--border-subtle);
}
.commit-actions-row .link-btn {
  padding: 0;
}
.stash-row {
  display: flex;
  align-items: center;
  gap: 6px;
  height: 26px;
  padding: 0 8px 0 12px;
  font-size: 12px;
  color: var(--text-dim);
}
.stash-row:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.stash-icon {
  color: var(--purple);
  font-size: 11px;
  flex-shrink: 0;
}
.stash-message {
  flex: 1;
  min-width: 0;
}
.stash-row:hover .row-actions {
  opacity: 1;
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
