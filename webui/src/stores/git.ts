import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
import { useFilesStore } from '@/stores/files'
import { useLayoutStore } from '@/stores/layout'
import type {
  GitBranch,
  GitCommit,
  GitCommitDetail,
  GitCommitFile,
  GitFileChange,
  GitOperationResult,
  GitStatus,
} from '@/bridge/contracts'

export interface WorkspaceGitState {
  status: GitStatus | null
  loading: boolean
  error: string
  branches: GitBranch[]
  branchesLoaded: boolean
  log: GitCommit[]
  logLoading: boolean
  logLoaded: boolean
  /** 当前分支尚未推送到上游的提交 SHA 集合 */
  unpushed: string[]
  pushing: boolean
  commitDetail: GitCommitDetail | null
  commitDetailLoading: boolean
  panelTab: 'changes' | 'history'
  commitMessage: string
}

function emptyGit(): WorkspaceGitState {
  return {
    status: null,
    loading: false,
    error: '',
    branches: [],
    branchesLoaded: false,
    log: [],
    logLoading: false,
    logLoaded: false,
    unpushed: [],
    pushing: false,
    commitDetail: null,
    commitDetailLoading: false,
    panelTab: 'changes',
    commitMessage: '',
  }
}

export const useGitStore = defineStore('git', {
  state: () => ({
    byWorkspace: {} as Record<string, WorkspaceGitState>,
  }),
  actions: {
    ensure(wsId: string): WorkspaceGitState {
      if (!this.byWorkspace[wsId]) this.byWorkspace[wsId] = emptyGit()
      return this.byWorkspace[wsId]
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
        } else {
          state.branches = []
          state.branchesLoaded = false
          state.log = []
          state.unpushed = []
          state.logLoaded = false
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

    async commit(wsId: string, message: string): Promise<GitOperationResult> {
      const state = this.ensure(wsId)
      const result = await rpc.invoke('git.commit', { repoRoot: this.repoRoot(wsId), message })
      if (result.ok) {
        state.commitMessage = ''
        await this.refresh(wsId, true)
        await this.loadLog(wsId)
      }
      return result
    },

    async checkout(wsId: string, name: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.checkout', { repoRoot: this.repoRoot(wsId), name })
      await this.refresh(wsId, true)
      return result
    },

    async createBranch(wsId: string, name: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.createBranch', { repoRoot: this.repoRoot(wsId), name })
      await this.refresh(wsId, true)
      return result
    },

    async fetch(wsId: string): Promise<GitOperationResult> {
      const result = await rpc.invoke('git.fetch', { repoRoot: this.repoRoot(wsId) })
      if (result.ok) await this.refresh(wsId, true)
      return result
    },

    async push(wsId: string): Promise<GitOperationResult> {
      const state = this.ensure(wsId)
      state.pushing = true
      try {
        const result = await rpc.invoke('git.push', { repoRoot: this.repoRoot(wsId) })
        if (result.ok) {
          await this.refresh(wsId, true)
          await this.loadLog(wsId)
        }
        return result
      } finally {
        state.pushing = false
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
      await this.loadDiffTab(wsId, key, title, file.path, () =>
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
      await this.loadDiffTab(wsId, key, title, file.path, () =>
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
      load: () => Promise<{
        original: string
        modified: string
        language: string
        isBinary: boolean
        truncated: boolean
      }>,
    ) {
      const files = useFilesStore()
      const layout = useLayoutStore()
      layout.editorVisible = true
      const tab = files.openDiffTab(wsId, key, title, path)
      tab.loading = true
      tab.error = ''
      try {
        const res = await load()
        tab.original = res.original
        tab.modified = res.modified
        tab.language = res.language
        tab.isBinary = res.isBinary
        tab.truncated = res.truncated
      } catch (error) {
        tab.error = error instanceof Error ? error.message : String(error)
      } finally {
        tab.loading = false
      }
    },
  },
})
