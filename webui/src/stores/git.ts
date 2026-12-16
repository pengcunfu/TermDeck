import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
import { useFilesStore, type DiffTab, type DiffGitContext } from '@/stores/files'
import { useLayoutStore } from '@/stores/layout'
import type {
  GitBlameLine,
  GitBranch,
  GitCommit,
  GitCommitDetail,
  GitCommitFile,
  GitConflictFile,
  GitFileChange,
  GitHunk,
  GitOperationResult,
  GitStash,
  GitStatus,
  GitTag,
} from '@/bridge/contracts'

export interface WorkspaceGitState {
  status: GitStatus | null
  loading: boolean
  error: string
  branches: GitBranch[]
  branchesLoaded: boolean
  tags: GitTag[]
  stashes: GitStash[]
  log: GitCommit[]
  logLoading: boolean
  logLoaded: boolean
  graph: GitCommit[]
  graphLoading: boolean
  graphLoaded: boolean
  /** 当前分支尚未推送到上游的提交 SHA 集合 */
  unpushed: string[]
  pushing: boolean
  pulling: boolean
  syncing: boolean
  amend: boolean
  /** 最近一次 Git 操作的原始输出，失败或带 hooks 输出时供展开查看 */
  lastOutput: string
  commitDetail: GitCommitDetail | null
  commitDetailLoading: boolean
  panelTab: 'changes' | 'history'
  commitMessage: string
}

const HISTORY_KEY = 'termdeck.git.commitHistory'
const HISTORY_LIMIT = 50

function loadCommitHistory(): string[] {
  try {
    const raw = localStorage.getItem(HISTORY_KEY)
    if (!raw) return []
    const parsed = JSON.parse(raw)
    if (!Array.isArray(parsed)) return []
    return parsed.filter((item): item is string => typeof item === 'string').slice(0, HISTORY_LIMIT)
  } catch {
    return []
  }
}

function saveCommitHistory(list: string[]) {
  try {
    localStorage.setItem(HISTORY_KEY, JSON.stringify(list))
  } catch {
    // 本地存储不可用时忽略，历史仅在当前会话内生效
  }
}

function emptyGit(): WorkspaceGitState {
  return {
    status: null,
    loading: false,
    error: '',
    branches: [],
    branchesLoaded: false,
    tags: [],
    stashes: [],
    log: [],
    logLoading: false,
    logLoaded: false,
    graph: [],
    graphLoading: false,
    graphLoaded: false,
    unpushed: [],
    pushing: false,
    pulling: false,
    syncing: false,
    amend: false,
    lastOutput: '',
    commitDetail: null,
    commitDetailLoading: false,
    panelTab: 'changes',
    commitMessage: '',
  }
}

export const useGitStore = defineStore('git', {
  state: () => ({
    byWorkspace: {} as Record<string, WorkspaceGitState>,
    commitHistory: loadCommitHistory(),
  }),
  actions: {
    ensure(wsId: string): WorkspaceGitState {
      if (!this.byWorkspace[wsId]) this.byWorkspace[wsId] = emptyGit()
      return this.byWorkspace[wsId]
    },

    recordCommitMessage(message: string) {
      const text = message.trim()
      if (!text) return
      this.commitHistory = [text, ...this.commitHistory.filter((item) => item !== text)].slice(0, HISTORY_LIMIT)
      saveCommitHistory(this.commitHistory)
    },

    async refresh(wsId: string, silent = false) {
      const state = this.ensure(wsId)
      if (!silent) state.loading = true
      try {
        const status = await rpc.invoke('git.status', { workspaceId: wsId })
        state.status = status
        state.error = status.isRepo ? status.error ?? '' : ''
        if (status.isRepo) {
          await this.loadBranches(wsId, true)
          await Promise.all([this.loadTags(wsId, true), this.loadStashes(wsId, true)])
        } else {
          state.branches = []
          state.branchesLoaded = false
          state.tags = []
          state.stashes = []
          state.log = []
          state.unpushed = []
          state.logLoaded = false
          state.graph = []
          state.graphLoaded = false
        }
      } catch (error) {
        state.error = error instanceof Error ? error.message : String(error)
      } finally {
        state.loading = false
      }
    },

    repoRoot(wsId: string): string {
      const root = this.byWorkspace[wsId]?.status?.repoRoot
      if (!root) throw new Error('当前工作空间不是 Git 仓库')
      return root
    },

    async loadBranches(wsId: string, silent = false) {
      const state = this.ensure(wsId)
      if (!state.status?.isRepo) return
      if (!silent) state.loading = true
      try {
        const res = await rpc.invoke('git.branches', { repoRoot: this.repoRoot(wsId) })
        state.branches = res.branches
        state.branchesLoaded = true
      } catch {
        // 忽略分支加载失败
      } finally {
        if (!silent) state.loading = false
      }
    },

    async loadTags(wsId: string, silent = false) {
      const state = this.ensure(wsId)
      if (!state.status?.isRepo) return
      try {
        const res = await rpc.invoke('git.tags', { repoRoot: this.repoRoot(wsId) })
        state.tags = res.tags
      } catch {
        if (!silent) state.tags = []
      }
    },

    async loadStashes(wsId: string, silent = false) {
      const state = this.ensure(wsId)
      if (!state.status?.isRepo) return
      try {
        const res = await rpc.invoke('git.stashes', { repoRoot: this.repoRoot(wsId) })
        state.stashes = res.stashes
      } catch {
        if (!silent) state.stashes = []
      }
    },

    async checkoutBranch(wsId: string, branch: GitBranch): Promise<GitOperationResult> {
      if (branch.remote) {
        const localName = branch.name.includes('/') ? branch.name.slice(branch.name.indexOf('/') + 1) : branch.name
        const state = this.ensure(wsId)
        const localExists = state.branches.some((b) => !b.remote && b.name === localName)
        if (localExists) return this.checkout(wsId, localName)
        const result = await rpc.invoke('git.checkoutRemote', {
          repoRoot: this.repoRoot(wsId),
          remoteName: branch.name,
          localName,
        })
        await this.refresh(wsId, true)
        if (result.ok) await this.afterHistoryChange(wsId)
        return result
      }
      return this.checkout(wsId, branch.name)
    },

    async deleteBranch(wsId: string, name: string, force = false): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.deleteBranch', { repoRoot: this.repoRoot(wsId), name, force })
      await this.refresh(wsId, true)
      return result
    },

    async renameBranch(wsId: string, oldName: string, newName: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.renameBranch', { repoRoot: this.repoRoot(wsId), oldName, newName })
      await this.refresh(wsId, true)
      return result
    },

    async mergeBranch(wsId: string, name: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.mergeBranch', { repoRoot: this.repoRoot(wsId), name })
      await this.refresh(wsId, true)
      if (result.ok) await this.afterHistoryChange(wsId)
      return result
    },

    async rebaseBranch(wsId: string, name: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.rebase', { repoRoot: this.repoRoot(wsId), name })
      await this.refresh(wsId, true)
      if (result.ok) await this.afterHistoryChange(wsId)
      return result
    },

    async createTag(wsId: string, name: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.createTag', { repoRoot: this.repoRoot(wsId), name })
      await this.loadTags(wsId)
      return result
    },

    async deleteTag(wsId: string, name: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.deleteTag', { repoRoot: this.repoRoot(wsId), name })
      await this.loadTags(wsId)
      return result
    },

    async saveStash(wsId: string, message: string, includeUntracked: boolean): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.saveStash', { repoRoot: this.repoRoot(wsId), message, includeUntracked })
      await this.refresh(wsId, true)
      return result
    },

    async applyStash(wsId: string, stashRef: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.applyStash', { repoRoot: this.repoRoot(wsId), stashRef })
      await this.refresh(wsId, true)
      return result
    },

    async popStash(wsId: string, stashRef: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.popStash', { repoRoot: this.repoRoot(wsId), stashRef })
      await this.refresh(wsId, true)
      return result
    },

    async dropStash(wsId: string, stashRef: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.dropStash', { repoRoot: this.repoRoot(wsId), stashRef })
      await this.refresh(wsId, true)
      return result
    },

    async afterHistoryChange(wsId: string) {
      const state = this.ensure(wsId)
      await this.loadLog(wsId)
      if (state.graphLoaded) await this.loadGraph(wsId)
    },

    async loadGraph(wsId: string) {
      const state = this.ensure(wsId)
      if (!state.status?.isRepo) return
      state.graphLoading = true
      try {
        const res = await rpc.invoke('git.graph', { repoRoot: this.repoRoot(wsId), limit: 200 })
        state.graph = res.commits
        state.graphLoaded = true
      } catch {
        state.graph = []
      } finally {
        state.graphLoading = false
      }
    },

    async stage(wsId: string, paths: string[]): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.stage', { repoRoot: this.repoRoot(wsId), paths })
      await this.refresh(wsId, true)
      return result
    },

    async unstage(wsId: string, paths: string[]): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.unstage', { repoRoot: this.repoRoot(wsId), paths })
      await this.refresh(wsId, true)
      return result
    },

    async discard(wsId: string, paths: string[]): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.discard', { repoRoot: this.repoRoot(wsId), paths })
      await this.refresh(wsId, true)
      return result
    },

    async deleteUntracked(wsId: string, paths: string[]): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.deleteUntracked', { repoRoot: this.repoRoot(wsId), paths })
      await this.refresh(wsId, true)
      return result
    },

    async commit(wsId: string, message: string, amend = false): Promise<GitOperationResult> {
      const state = this.ensure(wsId)
      const result = await rpc.invoke('git.commit', { repoRoot: this.repoRoot(wsId), message, amend })
      state.lastOutput = result.message ?? ''
      if (result.ok) {
        this.recordCommitMessage(message)
        state.commitMessage = ''
        state.amend = false
        await this.refresh(wsId, true)
        await this.loadLog(wsId)
        if (state.graphLoaded) await this.loadGraph(wsId)
      }
      return result
    },

    async commitAndPush(wsId: string, message: string, amend = false): Promise<GitOperationResult> {
      const result = await this.commit(wsId, message, amend)
      if (!result.ok) return result
      return this.push(wsId)
    },

    async commitAndSync(wsId: string, message: string, amend = false): Promise<GitOperationResult> {
      const result = await this.commit(wsId, message, amend)
      if (!result.ok) return result
      return this.sync(wsId)
    },

    async headMessage(wsId: string): Promise<string> {
      const res = await rpc.invoke('git.headMessage', { repoRoot: this.repoRoot(wsId) })
      return res.message ?? ''
    },

    async checkout(wsId: string, name: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.checkout', { repoRoot: this.repoRoot(wsId), name })
      await this.refresh(wsId, true)
      if (result.ok) await this.afterHistoryChange(wsId)
      return result
    },

    async createBranch(wsId: string, name: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.createBranch', { repoRoot: this.repoRoot(wsId), name })
      await this.refresh(wsId, true)
      if (result.ok) await this.afterHistoryChange(wsId)
      return result
    },

    async revertCommit(wsId: string, sha: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.revert', { repoRoot: this.repoRoot(wsId), sha })
      await this.refresh(wsId, true)
      if (result.ok) {
        this.closeCommitDetail(wsId)
        await this.afterHistoryChange(wsId)
      }
      return result
    },

    async cherryPickCommit(wsId: string, sha: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.cherryPick', { repoRoot: this.repoRoot(wsId), sha })
      await this.refresh(wsId, true)
      if (result.ok) await this.afterHistoryChange(wsId)
      return result
    },

    async resetCommit(wsId: string, sha: string, mode: 'soft' | 'mixed' | 'hard'): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.reset', { repoRoot: this.repoRoot(wsId), sha, mode })
      await this.refresh(wsId, true)
      if (result.ok) {
        this.closeCommitDetail(wsId)
        await this.afterHistoryChange(wsId)
      }
      return result
    },

    async resolveConflict(
      wsId: string,
      path: string,
      resolution: 'ours' | 'theirs' | 'both',
    ): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.resolveConflict', {
        repoRoot: this.repoRoot(wsId),
        path,
        resolution,
      })
      await this.refresh(wsId, true)
      return result
    },

    async loadConflictFile(wsId: string, path: string): Promise<GitConflictFile> {
      return rpc.invoke('git.conflictFile', { repoRoot: this.repoRoot(wsId), path })
    },

    async saveConflictResolution(wsId: string, path: string, content: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.saveConflictResolution', {
        repoRoot: this.repoRoot(wsId),
        path,
        content,
      })
      await this.refresh(wsId, true)
      return result
    },

    async blameLine(wsId: string, path: string, line: number): Promise<GitBlameLine> {
      const state = this.byWorkspace[wsId]
      const repoRoot = state?.status?.repoRoot
      if (!repoRoot || line < 1) return { sha: '', author: '', date: '', summary: '' }
      try {
        return await rpc.invoke('git.blameLine', { repoRoot, path, line })
      } catch {
        return { sha: '', author: '', date: '', summary: '' }
      }
    },

    async applyLinesAction(
      wsId: string,
      diff: DiffTab,
      action: 'stage' | 'unstage' | 'discard',
      selection: { oldStart: number; oldEnd: number; newStart: number; newEnd: number },
    ): Promise<GitOperationResult> {
      const context = diff.gitContext
      if (!context || context.kind !== 'worktree') {
        return { ok: false, message: '当前差异不支持局部操作' }
      }
      const repoRoot = this.repoRoot(wsId)
      const method =
        action === 'stage' ? 'git.stageLines' : action === 'unstage' ? 'git.unstageLines' : 'git.discardLines'
      const result = await rpc.invoke(method, {
        repoRoot,
        path: context.path,
        oldStart: selection.oldStart,
        oldEnd: selection.oldEnd,
        newStart: selection.newStart,
        newEnd: selection.newEnd,
      })
      await this.refresh(wsId, true)
      if (result.ok) {
        try {
          await this.reloadDiffTab(wsId, diff)
        } catch (error) {
          diff.error = error instanceof Error ? error.message : String(error)
        }
      }
      return result
    },

    async fetch(wsId: string): Promise<GitOperationResult> {
      const state = this.ensure(wsId)
      const result = await rpc.invoke('git.fetch', { repoRoot: this.repoRoot(wsId) })
      state.lastOutput = result.message ?? ''
      if (result.ok) await this.refresh(wsId, true)
      return result
    },

    async pull(wsId: string): Promise<GitOperationResult> {
      const state = this.ensure(wsId)
      state.pulling = true
      try {
        const result = await rpc.invoke('git.pull', { repoRoot: this.repoRoot(wsId) })
        state.lastOutput = result.message ?? ''
        if (result.ok) {
          await this.refresh(wsId, true)
          await this.loadLog(wsId)
        }
        return result
      } finally {
        state.pulling = false
      }
    },

    async push(wsId: string): Promise<GitOperationResult> {
      const state = this.ensure(wsId)
      state.pushing = true
      try {
        const result = await rpc.invoke('git.push', { repoRoot: this.repoRoot(wsId) })
        state.lastOutput = result.message ?? ''
        if (result.ok) {
          await this.refresh(wsId, true)
          await this.loadLog(wsId)
        }
        return result
      } finally {
        state.pushing = false
      }
    },

    async sync(wsId: string): Promise<GitOperationResult> {
      const state = this.ensure(wsId)
      state.syncing = true
      try {
        const result = await rpc.invoke('git.sync', { repoRoot: this.repoRoot(wsId) })
        state.lastOutput = result.message ?? ''
        if (result.ok) {
          await this.refresh(wsId, true)
          await this.loadLog(wsId)
        }
        return result
      } finally {
        state.syncing = false
      }
    },

    async loadLog(wsId: string) {
      const state = this.ensure(wsId)
      if (!state.status?.isRepo) return
      state.logLoading = true
      try {
        const res = await rpc.invoke('git.log', { repoRoot: this.repoRoot(wsId), limit: 100 })
        state.log = res.commits
        state.unpushed = res.unpushed ?? []
        state.logLoaded = true
      } catch {
        state.log = []
      } finally {
        state.logLoading = false
      }
    },

    async loadCommitDetail(wsId: string, sha: string) {
      const state = this.ensure(wsId)
      state.commitDetailLoading = true
      state.commitDetail = null
      try {
        state.commitDetail = await rpc.invoke('git.commitDetail', { repoRoot: this.repoRoot(wsId), sha })
      } catch (error) {
        state.error = error instanceof Error ? error.message : String(error)
      } finally {
        state.commitDetailLoading = false
      }
    },

    closeCommitDetail(wsId: string) {
      const state = this.byWorkspace[wsId]
      if (state) state.commitDetail = null
    },

    async openWorktreeDiff(wsId: string, file: GitFileChange, staged: boolean) {
      const title = `${staged ? '暂存区' : file.untracked ? '未跟踪' : '工作区'} · ${file.path}`
      const key = `worktree:${staged ? 'staged' : 'worktree'}:${file.path}`
      const context: DiffGitContext = {
        kind: 'worktree',
        path: file.path,
        origPath: file.origPath,
        staged,
        untracked: file.untracked && !staged,
      }
      await this.loadDiffTab(wsId, key, title, file.path, context, () =>
        rpc.invoke('git.diff', {
          repoRoot: this.repoRoot(wsId),
          path: file.path,
          origPath: file.origPath,
          staged,
          untracked: file.untracked && !staged,
        }),
      )
    },

    async openCommitFileDiff(wsId: string, sha: string, file: GitCommitFile) {
      const title = `${sha.slice(0, 7)} · ${file.path}`
      const key = `commit:${sha}:${file.path}`
      const context: DiffGitContext = {
        kind: 'commit',
        path: file.path,
        origPath: file.origPath,
        sha,
        status: file.status,
      }
      await this.loadDiffTab(wsId, key, title, file.path, context, () =>
        rpc.invoke('git.commitFileDiff', {
          repoRoot: this.repoRoot(wsId),
          sha,
          path: file.path,
          origPath: file.origPath,
          status: file.status,
        }),
      )
    },

    async loadDiffTab(
      wsId: string,
      key: string,
      title: string,
      path: string,
      context: DiffGitContext,
      load: () => Promise<{
        original: string
        modified: string
        language: string
        isBinary: boolean
        truncated: boolean
        hunks?: GitHunk[]
      }>,
    ) {
      const files = useFilesStore()
      const layout = useLayoutStore()
      layout.editorVisible = true
      const tab = files.openDiffTab(wsId, key, title, path, context)
      tab.loading = true
      tab.error = ''
      try {
        await this.applyDiffResult(tab, await load())
      } catch (error) {
        tab.error = error instanceof Error ? error.message : String(error)
      } finally {
        tab.loading = false
      }
    },

    async applyDiffResult(
      tab: DiffTab,
      res: {
        original: string
        modified: string
        language: string
        isBinary: boolean
        truncated: boolean
        hunks?: GitHunk[]
      },
    ) {
      tab.original = res.original
      tab.modified = res.modified
      tab.language = res.language
      tab.isBinary = res.isBinary
      tab.truncated = res.truncated
      tab.hunks = res.hunks ?? []
    },

    async reloadDiffTab(wsId: string, diff: DiffTab) {
      const context = diff.gitContext
      if (!context) return
      const repoRoot = this.repoRoot(wsId)
      const res =
        context.kind === 'worktree'
          ? await rpc.invoke('git.diff', {
              repoRoot,
              path: context.path,
              origPath: context.origPath,
              staged: context.staged ?? false,
              untracked: context.untracked ?? false,
            })
          : await rpc.invoke('git.commitFileDiff', {
              repoRoot,
              sha: context.sha ?? '',
              path: context.path,
              origPath: context.origPath,
              status: context.status ?? '',
            })
      await this.applyDiffResult(diff, res)
    },

    async applyHunkAction(
      wsId: string,
      diff: DiffTab,
      action: 'stage' | 'unstage' | 'discard',
      hunkIndex: number,
    ): Promise<GitOperationResult> {
      const context = diff.gitContext
      if (!context || context.kind !== 'worktree') {
        return { ok: false, message: '当前差异不支持局部操作' }
      }
      const repoRoot = this.repoRoot(wsId)
      const method =
        action === 'stage' ? 'git.stageHunk' : action === 'unstage' ? 'git.unstageHunk' : 'git.discardHunk'
      const result = await rpc.invoke(method, { repoRoot, path: context.path, hunkIndex })
      await this.refresh(wsId, true)
      if (result.ok) {
        try {
          await this.reloadDiffTab(wsId, diff)
        } catch (error) {
          diff.error = error instanceof Error ? error.message : String(error)
        }
      }
      return result
    },
  },
})
