import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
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
  commitDetail: GitCommitDetail | null
  commitDetailLoading: boolean
  panelTab: 'changes' | 'history'
  commitMessage: string
}

export interface DiffState {
  visible: boolean
  loading: boolean
  title: string
  original: string
  modified: string
  language: string
  isBinary: boolean
  truncated: boolean
  error: string
  sideBySide: boolean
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
    commitDetail: null,
    commitDetailLoading: false,
    panelTab: 'changes',
    commitMessage: '',
  }
}

export const useGitStore = defineStore('git', {
  state: () => ({
    byWorkspace: {} as Record<string, WorkspaceGitState>,
    diff: {
      visible: false,
      loading: false,
      title: '',
      original: '',
      modified: '',
      language: 'plaintext',
      isBinary: false,
      truncated: false,
      error: '',
      sideBySide: true,
    } as DiffState,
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

    async loadLog(wsId: string) {
      const state = this.ensure(wsId)
      if (!state.status?.isRepo) return
      state.logLoading = true
      try {
        const res = await rpc.invoke('git.log', { repoRoot: this.repoRoot(wsId), limit: 100 })
        state.log = res.commits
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

    openDiffDialog(title: string) {
      this.diff.visible = true
      this.diff.loading = true
      this.diff.error = ''
      this.diff.title = title
      this.diff.original = ''
      this.diff.modified = ''
      this.diff.isBinary = false
      this.diff.truncated = false
    },

    async openWorktreeDiff(wsId: string, file: GitFileChange, staged: boolean) {
      const title = `${staged ? '暂存区' : file.untracked ? '未跟踪' : '工作区'} · ${file.path}`
      this.openDiffDialog(title)
      try {
        const res = await rpc.invoke('git.diff', {
          repoRoot: this.repoRoot(wsId),
          path: file.path,
          origPath: file.origPath,
          staged,
          untracked: file.untracked && !staged,
        })
        this.diff.original = res.original
        this.diff.modified = res.modified
        this.diff.language = res.language
        this.diff.isBinary = res.isBinary
        this.diff.truncated = res.truncated
      } catch (error) {
        this.diff.error = error instanceof Error ? error.message : String(error)
      } finally {
        this.diff.loading = false
      }
    },

    async openCommitFileDiff(wsId: string, sha: string, file: GitCommitFile) {
      const title = `${sha.slice(0, 7)} · ${file.path}`
      this.openDiffDialog(title)
      try {
        const res = await rpc.invoke('git.commitFileDiff', {
          repoRoot: this.repoRoot(wsId),
          sha,
          path: file.path,
          origPath: file.origPath,
          status: file.status,
        })
        this.diff.original = res.original
        this.diff.modified = res.modified
        this.diff.language = res.language
        this.diff.isBinary = res.isBinary
        this.diff.truncated = res.truncated
      } catch (error) {
        this.diff.error = error instanceof Error ? error.message : String(error)
      } finally {
        this.diff.loading = false
      }
    },

    closeDiff() {
      this.diff.visible = false
    },
  },
})
