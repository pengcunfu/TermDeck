/** Claude Code 终端会话：启动时固定 session id，重启后按 id 恢复。 */

export interface PreparedClaudeCommand {
  command: string
  /** 新会话时生成并需要持久化的 session id；恢复已有会话时保持原值。 */
  sessionId?: string
  mode: 'new' | 'resume' | 'continue'
}

const CLAUDE_EXE = /^claude(\.exe|\.cmd|\.bat)?$/i

const EXPLICIT_SESSION_ARGS = /(?:^|\s)(?:--resume|-r|--continue|-c|--session-id)(?:\s|=|$)/

const EXPLICIT_SETTINGS_ARG = /(?:^|\s)--settings(?:\s|=|$)/

/** 启动命令的第一个 token 是否是 claude（兼容完整路径与 .cmd/.exe）。 */
export function isClaudeCommand(command: string | undefined): boolean {
  if (!command) return false
  const first = command.trim().split(/\s+/)[0]?.replace(/^["']|["']$/g, '') ?? ''
  const base = first.split(/[\\/]/).pop() ?? ''
  return CLAUDE_EXE.test(base)
}

/** 命令里已经显式带了会话参数（用户自己接管恢复逻辑），不再改写。 */
export function hasExplicitSessionArgs(command: string): boolean {
  return EXPLICIT_SESSION_ARGS.test(command)
}

export function newClaudeSessionId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID()
  }
  // 极老 WebView2 的兜底：RFC 4122 v4
  const bytes = new Uint8Array(16)
  for (let i = 0; i < bytes.length; i++) bytes[i] = Math.floor(Math.random() * 256)
  bytes[6] = (bytes[6] & 0x0f) | 0x40
  bytes[8] = (bytes[8] & 0x3f) | 0x80
  const hex = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('')
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`
}

/**
 * 把 `claude` 启动命令改写成带会话参数与 TermDeck hooks 配置的版本：
 * - 已有 sessionId：`claude --resume <id>`
 * - 从旧会话恢复且无 id：`claude --continue`（接该目录最近一次会话）
 * - 新终端：生成 id 并 `claude --session-id <id>`
 * - 同时追加 `--settings "<hooks settings>"`，让 Claude Code 通过 hooks 上报运行状态
 * 非 Claude 命令返回 null；已显式带会话参数时只补 hooks 配置，不改写会话参数。
 */
export function prepareClaudeCommand(
  command: string,
  sessionId: string | undefined,
  restored: boolean,
  hooksSettingsPath?: string,
): PreparedClaudeCommand | null {
  if (!isClaudeCommand(command)) return null
  const base = command.trimEnd()
  const hooksArg =
    hooksSettingsPath && !EXPLICIT_SETTINGS_ARG.test(base) ? ` --settings "${hooksSettingsPath}"` : ''
  if (hasExplicitSessionArgs(base)) {
    return hooksArg ? { command: `${base}${hooksArg}`, mode: 'continue' } : null
  }
  if (sessionId) {
    return { command: `${base} --resume ${sessionId}${hooksArg}`, sessionId, mode: 'resume' }
  }
  if (restored) {
    return { command: `${base} --continue${hooksArg}`, mode: 'continue' }
  }
  const id = newClaudeSessionId()
  return { command: `${base} --session-id ${id}${hooksArg}`, sessionId: id, mode: 'new' }
}
