import type { GitFileChange } from '@/bridge/contracts'

export type GitFileListMode = 'list' | 'tree'

export function fileKey(file: GitFileChange, staged: boolean): string {
  return `${staged ? 's' : 'u'}:${file.path}`
}

export function normalizeGitPath(value: string): string {
  return value.replace(/\\/g, '/').replace(/\/+$/, '')
}

export function splitGitPath(path: string): { dir: string; name: string } {
  const normalized = path.replace(/\\/g, '/')
  const slash = normalized.lastIndexOf('/')
  if (slash < 0) return { dir: '', name: normalized }
  return { dir: normalized.slice(0, slash), name: normalized.slice(slash + 1) }
}

export function statusLetterOf(file: GitFileChange, staged: boolean, fallback: (value: string) => string): string {
  if (file.conflicted) return '!'
  if (file.untracked) return 'U'
  return staged ? fallback(file.index) : fallback(file.worktree)
}

export function statusLetterClass(letter: string): string {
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

export function formatOperation(operation: string | undefined, detail?: string): string {
  switch (operation) {
    case 'merge':
      return '合并进行中'
    case 'rebase':
      return `变基进行中${detail ? ` · ${detail}` : ''}`
    case 'cherry-pick':
      return '拣选进行中'
    case 'revert':
      return '回滚进行中'
    case 'bisect':
      return '二分查找进行中'
    default:
      return ''
  }
}
