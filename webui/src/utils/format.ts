export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`
}

export function formatRelativeTime(iso: string): string {
  const time = new Date(iso).getTime()
  if (Number.isNaN(time)) return iso
  const diff = Date.now() - time
  const minute = 60_000
  const hour = 60 * minute
  const day = 24 * hour
  if (diff < minute) return '刚刚'
  if (diff < hour) return `${Math.floor(diff / minute)} 分钟前`
  if (diff < day) return `${Math.floor(diff / hour)} 小时前`
  if (diff < 30 * day) return `${Math.floor(diff / day)} 天前`
  return new Date(iso).toLocaleDateString('zh-CN')
}

export function formatDateTime(iso: string): string {
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) return iso
  return date.toLocaleString('zh-CN', { hour12: false })
}

export function basename(path: string): string {
  const parts = path.split('/')
  return parts[parts.length - 1] || path
}

export function dirname(path: string): string {
  const index = path.lastIndexOf('/')
  return index < 0 ? '' : path.slice(0, index)
}

export function fileUrl(workspaceId: string, path: string): string {
  return `https://files.local/get?workspaceId=${encodeURIComponent(workspaceId)}&path=${encodeURIComponent(path)}`
}

/** 技能目录内媒体文件地址（图片 / PDF / 音频 / 视频预览）。 */
export function skillFileUrl(workspaceId: string, source: string, dirName: string, path: string): string {
  return (
    `https://files.local/skill?workspaceId=${encodeURIComponent(workspaceId)}` +
    `&source=${encodeURIComponent(source)}&dirName=${encodeURIComponent(dirName)}&path=${encodeURIComponent(path)}`
  )
}

export function gitStatusLabel(code: string): string {
  switch (code) {
    case 'M':
      return '修改'
    case 'A':
      return '新增'
    case 'D':
      return '删除'
    case 'R':
      return '重命名'
    case 'C':
      return '复制'
    case 'U':
      return '冲突'
    case '?':
      return '未跟踪'
    default:
      return code
  }
}

export function gitStatusLetter(code: string): string {
  switch (code) {
    case 'M':
      return 'M'
    case 'A':
      return 'A'
    case 'D':
      return 'D'
    case 'R':
      return 'R'
    case 'C':
      return 'C'
    case 'U':
      return 'U'
    case '?':
      return 'U'
    default:
      return code === '.' ? '' : code
  }
}
