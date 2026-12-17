export interface ShellInfo {
  id: string
  name: string
  executable: string
  arguments: string
  available: boolean
  unixLike: boolean
}

export interface Workspace {
  id: string
  name: string
  path: string
  parentId?: string | null
  color?: string
  icon?: string
  shellId?: string
  startupCommand?: string
  order: number
  lastOpenedAt?: string
}

export interface WorkspaceIconCandidate {
  path: string
  name: string
}

export interface TerminalSessionInfo {
  sessionId: string
  workspaceId: string
  title: string
  shellId: string
  command?: string
  cols: number
  rows: number
  processId: number
  exited: boolean
  exitCode?: number
  busy: boolean
  createdAt: string
}

export interface FileEntry {
  name: string
  path: string
  isDir: boolean
  size: number
  kind: string
  ext?: string
}

export interface DirectoryListing {
  entries: FileEntry[]
  truncated: boolean
}

export interface FileReadResult {
  path: string
  kind: string
  language: string
  size: number
  mtimeMs: number
  isBinary: boolean
  truncated: boolean
  content?: string
  encoding?: string
  eol?: string
}

export interface FileWriteResult {
  ok: boolean
  conflict: boolean
  mtimeMs: number
  message?: string
}

export interface GitFileChange {
  path: string
  origPath?: string
  index: string
  worktree: string
  staged: boolean
  unstaged: boolean
  untracked: boolean
  conflicted: boolean
}

export interface GitStatus {
  isRepo: boolean
  repoRoot?: string
  error?: string
  branch: string
  detached: boolean
  oid?: string
  hasHead: boolean
  upstream?: string
  ahead: number
  behind: number
  files: GitFileChange[]
}

export interface GitHunkLine {
  kind: 'context' | 'add' | 'del'
  oldLine?: number
  newLine?: number
  text: string
}

export interface GitHunk {
  header: string
  oldStart: number
  oldLines: number
  newStart: number
  newLines: number
  lines: GitHunkLine[]
}

export interface GitDiffResult {
  original: string
  modified: string
  language: string
  isBinary: boolean
  truncated: boolean
  hunks?: GitHunk[]
}

export interface GitBranch {
  name: string
  current: boolean
  sha: string
  subject: string
  date?: string
  remote?: boolean
  upstream?: string
  track?: string
}

export interface GitTag {
  name: string
  sha: string
  subject: string
  date?: string
}

export interface GitStash {
  ref: string
  message: string
  date: string
}

export interface GitCommit {
  sha: string
  author: string
  email: string
  date: string
  subject: string
  body?: string
  parents?: string[]
  refs?: string[]
}

export interface GitCommitFile {
  path: string
  status: string
  origPath?: string
}

export interface GitCommitDetail {
  commit: GitCommit
  files: GitCommitFile[]
}

export interface GitConflictFile {
  path: string
  base: string
  ours: string
  theirs: string
  working: string
  hasBase: boolean
  hasOurs: boolean
  hasTheirs: boolean
  isBinary: boolean
}

export interface GitBlameLine {
  sha: string
  author: string
  date: string
  summary: string
}

export interface GitOperationResult {
  ok: boolean
  message: string
}

export interface ClaudeSessionInfo {
  sessionId: string
  title: string
  prompt?: string
  branch?: string
  /** 入口类型：claude-vscode / cli / claude-desktop-3p / sdk-cli 等。 */
  entrypoint?: string
  /** 最近更新时间（UTC，ISO 8601）。 */
  updatedAt: string
  sizeBytes: number
}

export interface MakefileTargetInfo {
  name: string
  description?: string
  isDefault: boolean
}

export interface MakefileInfo {
  exists: boolean
  file?: string
  targets: MakefileTargetInfo[]
}

export interface ClaudeSkillFileInfo {
  path: string
  size: number
  isMarkdown: boolean
}

export interface ClaudeSkillInfo {
  id: string
  name: string
  description: string
  source: 'user' | 'project'
  dirName: string
  directoryPath: string
  updatedAt: string
  files: ClaudeSkillFileInfo[]
}

export interface ClaudeSkillContent {
  path: string
  kind: string
  language: string
  encoding: string
  eol: string
  content: string
  isBinary: boolean
  isMarkdown: boolean
  truncated: boolean
  size: number
  mtimeMs: number
}

export interface ClaudeSkillSyncStatus {
  sourceDir: string
  backupDir: string
  sourceExists: boolean
  backupExists: boolean
  watching: boolean
  syncing: boolean
  syncedAt?: string
  fileCount: number
  lastError?: string
}

export interface ClaudeSkillSyncResult {
  ok: boolean
  copied: number
  deleted: number
  fileCount: number
  syncedAt?: string
  error?: string
}

export interface AppInfo {
  name: string
  version: string
  dataDir: string
  shells: ShellInfo[]
  /** TermDeck 生成的 Claude Code hooks 配置路径，启动 claude 时通过 --settings 注入。 */
  claudeHooksSettings?: string
}

export interface Api {
  'app.ready': { params?: undefined; result: AppInfo }
  'app.info': { params?: undefined; result: AppInfo }
  'window.minimize': { params?: undefined; result: { ok: boolean } }
  'window.toggleMaximize': { params?: undefined; result: { maximized: boolean } }
  'window.close': { params?: { force?: boolean }; result: { ok: boolean } }
  'window.drag': { params?: undefined; result: { ok: boolean } }
  'window.resize': { params: { edge: 'n' | 's' | 'e' | 'w' | 'nw' | 'ne' | 'sw' | 'se' }; result: { ok: boolean } }
  'window.notify': {
    params: { kind: 'attention' | 'done'; title: string; body?: string; sessionId?: string }
    result: { ok: boolean }
  }
  'system.openExternal': { params: { target: string }; result: { ok: boolean } }
  'system.clipboardHasImage': { params?: undefined; result: { hasImage: boolean } }

  'workspace.list': { params?: undefined; result: { workspaces: Workspace[]; shells: ShellInfo[] } }
  'workspace.pathStatus': { params?: undefined; result: { paths: Record<string, boolean> } }
  'workspace.pickFolder': { params?: { title?: string }; result: { path?: string } }
  'workspace.add': { params: { path: string; name?: string; parentId?: string | null }; result: Workspace }
  'workspace.update': {
    params: { id: string; name?: string; path?: string; color?: string; icon?: string; shellId?: string; startupCommand?: string }
    result: Workspace
  }
  'workspace.pickIcon': { params?: { workspaceId?: string }; result: { icon?: string } }
  'workspace.scanIcons': {
    params: { workspaceId: string }
    result: { icons: WorkspaceIconCandidate[]; truncated: boolean }
  }
  'workspace.importIcon': {
    params: { workspaceId: string; path: string }
    result: { icon?: string }
  }
  'workspace.discardIcon': { params: { icon: string }; result: { ok: boolean } }
  'workspace.remove': { params: { id: string }; result: { ok: boolean; removedIds: string[] } }
  'workspace.move': {
    params: { id: string; parentId: string | null; beforeId?: string | null }
    result: { workspaces: Workspace[] }
  }
  'workspace.reorder': { params: { ids: string[] }; result: { workspaces: Workspace[] } }
  'workspace.touch': { params: { id: string }; result: { ok: boolean } }

  'terminal.create': {
    params: {
      workspaceId: string
      shellId?: string
      cols: number
      rows: number
      command?: string
      title?: string
      /** 终端窗格的历史标识：同一窗格重启后复用，保证命令历史独立且可延续 */
      historyId?: string
    }
    result: TerminalSessionInfo
  }
  'terminal.write': { params: { sessionId: string; data: string }; result: { ok: boolean } }
  'terminal.resize': { params: { sessionId: string; cols: number; rows: number }; result: { ok: boolean } }
  'terminal.close': { params: { sessionId: string }; result: { ok: boolean } }
  'terminal.buffer': {
    params: { sessionId: string }
    result: { data: string; exited: boolean; exitCode?: number }
  }
  'terminal.list': { params?: undefined; result: { sessions: TerminalSessionInfo[] } }

  'files.list': {
    params: { workspaceId: string; path: string; showHidden?: boolean }
    result: DirectoryListing
  }
  'files.read': { params: { workspaceId: string; path: string }; result: FileReadResult }
  'files.write': {
    params: {
      workspaceId: string
      path: string
      content: string
      encoding: string
      eol: string
      expectedMtimeMs?: number
    }
    result: FileWriteResult
  }
  'files.markdown': { params: { markdown: string }; result: { html: string } }
  'files.createFile': { params: { workspaceId: string; path: string }; result: { path: string } }
  'files.createDir': { params: { workspaceId: string; path: string }; result: { path: string } }
  'files.rename': {
    params: { workspaceId: string; path: string; newName: string }
    result: { path: string }
  }
  'files.delete': { params: { workspaceId: string; path: string }; result: { ok: boolean } }
  'files.copy': {
    params: { workspaceId: string; sourcePath: string; destPath: string }
    result: { path: string }
  }
  'files.openExternal': {
    params: { workspaceId: string; path: string; mode: 'default' | 'vscode' | 'reveal' }
    result: { ok: boolean }
  }

  'git.status': { params: { workspaceId: string }; result: GitStatus }
  'git.diff': {
    params: { repoRoot: string; path: string; origPath?: string; staged: boolean; untracked: boolean }
    result: GitDiffResult
  }
  'git.stage': { params: { repoRoot: string; paths: string[] }; result: GitOperationResult }
  'git.unstage': { params: { repoRoot: string; paths: string[] }; result: GitOperationResult }
  'git.discard': { params: { repoRoot: string; paths: string[] }; result: GitOperationResult }
  'git.deleteUntracked': { params: { repoRoot: string; paths: string[] }; result: GitOperationResult }
  'git.commit': { params: { repoRoot: string; message: string; amend?: boolean }; result: GitOperationResult }
  'git.headMessage': { params: { repoRoot: string }; result: { message: string } }
  'git.stageHunk': { params: { repoRoot: string; path: string; hunkIndex: number }; result: GitOperationResult }
  'git.unstageHunk': { params: { repoRoot: string; path: string; hunkIndex: number }; result: GitOperationResult }
  'git.discardHunk': { params: { repoRoot: string; path: string; hunkIndex: number }; result: GitOperationResult }
  'git.stageLines': {
    params: { repoRoot: string; path: string; oldStart: number; oldEnd: number; newStart: number; newEnd: number }
    result: GitOperationResult
  }
  'git.unstageLines': {
    params: { repoRoot: string; path: string; oldStart: number; oldEnd: number; newStart: number; newEnd: number }
    result: GitOperationResult
  }
  'git.discardLines': {
    params: { repoRoot: string; path: string; oldStart: number; oldEnd: number; newStart: number; newEnd: number }
    result: GitOperationResult
  }
  'git.fetch': { params: { repoRoot: string }; result: GitOperationResult }
  'git.push': { params: { repoRoot: string }; result: GitOperationResult }
  'git.pull': { params: { repoRoot: string }; result: GitOperationResult }
  'git.sync': { params: { repoRoot: string }; result: GitOperationResult }
  'git.branches': { params: { repoRoot: string }; result: { branches: GitBranch[] } }
  'git.checkout': { params: { repoRoot: string; name: string }; result: GitOperationResult }
  'git.checkoutRemote': { params: { repoRoot: string; remoteName: string; localName?: string }; result: GitOperationResult }
  'git.createBranch': { params: { repoRoot: string; name: string }; result: GitOperationResult }
  'git.deleteBranch': { params: { repoRoot: string; name: string; force?: boolean }; result: GitOperationResult }
  'git.renameBranch': { params: { repoRoot: string; oldName: string; newName: string }; result: GitOperationResult }
  'git.mergeBranch': { params: { repoRoot: string; name: string }; result: GitOperationResult }
  'git.rebase': { params: { repoRoot: string; name: string }; result: GitOperationResult }
  'git.tags': { params: { repoRoot: string }; result: { tags: GitTag[] } }
  'git.createTag': { params: { repoRoot: string; name: string }; result: GitOperationResult }
  'git.deleteTag': { params: { repoRoot: string; name: string }; result: GitOperationResult }
  'git.stashes': { params: { repoRoot: string }; result: { stashes: GitStash[] } }
  'git.saveStash': { params: { repoRoot: string; message?: string; includeUntracked?: boolean }; result: GitOperationResult }
  'git.applyStash': { params: { repoRoot: string; stashRef: string }; result: GitOperationResult }
  'git.popStash': { params: { repoRoot: string; stashRef: string }; result: GitOperationResult }
  'git.dropStash': { params: { repoRoot: string; stashRef: string }; result: GitOperationResult }
  'git.graph': { params: { repoRoot: string; limit?: number }; result: { commits: GitCommit[] } }
  'git.revert': { params: { repoRoot: string; sha: string }; result: GitOperationResult }
  'git.cherryPick': { params: { repoRoot: string; sha: string }; result: GitOperationResult }
  'git.reset': { params: { repoRoot: string; sha: string; mode: 'soft' | 'mixed' | 'hard' }; result: GitOperationResult }
  'git.resolveConflict': {
    params: { repoRoot: string; path: string; resolution: 'ours' | 'theirs' | 'both' }
    result: GitOperationResult
  }
  'git.blameLine': { params: { repoRoot: string; path: string; line: number }; result: GitBlameLine }
  'git.conflictFile': { params: { repoRoot: string; path: string }; result: GitConflictFile }
  'git.saveConflictResolution': {
    params: { repoRoot: string; path: string; content: string }
    result: GitOperationResult
  }
  'git.log': { params: { repoRoot: string; limit?: number }; result: { commits: GitCommit[]; unpushed: string[] } }
  'git.commitDetail': { params: { repoRoot: string; sha: string }; result: GitCommitDetail }
  'git.commitFileDiff': {
    params: { repoRoot: string; sha: string; path: string; origPath?: string; status: string }
    result: GitDiffResult
  }

  'claudeSessions.list': { params: { workspaceId: string }; result: { sessions: ClaudeSessionInfo[] } }
  'claudeSessions.delete': { params: { workspaceId: string; sessionId: string }; result: { ok: boolean } }

  'makefile.list': { params: { workspaceId: string }; result: MakefileInfo }

  'claudeSkills.list': {
    params: { workspaceId?: string }
    result: { skills: ClaudeSkillInfo[] }
  }
  'claudeSkills.read': {
    params: { workspaceId?: string; source: 'user' | 'project'; dirName: string; path?: string }
    result: ClaudeSkillContent
  }
  'claudeSkills.write': {
    params: {
      workspaceId?: string
      source: 'user' | 'project'
      dirName: string
      path: string
      content: string
      encoding: string
      eol: string
      expectedMtimeMs?: number
    }
    result: FileWriteResult
  }
  'claudeSkills.syncStatus': { params?: undefined; result: ClaudeSkillSyncStatus }
  'claudeSkills.syncNow': { params?: undefined; result: ClaudeSkillSyncResult }
  'claudeSkills.restore': { params?: undefined; result: ClaudeSkillSyncResult }
  'claudeSkills.reveal': {
    params: { workspaceId?: string; source: 'user' | 'project'; dirName: string; path?: string; mode?: 'default' | 'vscode' | 'reveal' }
    result: { ok: boolean }
  }

  'session.load': { params?: undefined; result: { data?: string } }
  'session.save': { params: { data: string }; result: { ok: boolean } }
  'log.error': {
    params: { message: string; stack?: string; source?: string }
    result: { ok: boolean }
  }
}

export type Method = keyof Api
export type Params<M extends Method> = Api[M]['params']
export type Result<M extends Method> = Api[M]['result']

export interface EventMap {
  'terminal.data': { sessionId: string; data: string }
  'terminal.exit': { sessionId: string; exitCode: number }
  'claude.status': {
    sessionId: string
    state: 'running' | 'attention' | 'done' | 'clear' | 'session'
    message?: string
    notificationType?: string
    timestamp?: number
    /** Claude Code 真实会话 id（来自 hooks 载荷），用于持久化后续接。 */
    claudeSessionId?: string
  }
  'files.changed': { workspaceId: string; dirs: string[]; full: boolean; git: boolean }
  'claudeSkills.changed': { syncedAt?: string }
  'window.stateChanged': { state: string; maximized: boolean }
  'window.closeRequested': { runningCount: number }
  'window.notificationClicked': { sessionId?: string }
}
