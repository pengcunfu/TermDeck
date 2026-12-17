import type { IBuffer, IBufferCell, IBufferLine, ILink, ILinkProvider, Terminal } from '@xterm/xterm'

const URL_PATTERN = /\b(?:https?|file):\/\/[^\s"'<>`]+/gi
const QUOTED_PATH_PATTERN = /["']((?:[A-Za-z]:[\\/]|\\\\)[^"'\r\n]+)["']/g
const PATH_PATTERN = /(?<![A-Za-z0-9_])(?:[A-Za-z]:[\\/]|\\\\[^\\\s"'<>|?*]+\\[^\s"'<>|?*]*)[^\s"'<>|?*]*/g
const TRAILING_PUNCT = /[.,;:!?'"`>。，；：！？）】」』]+$/
const BRACKET_PAIRS: Record<string, string> = { ')': '(', ']': '[', '}': '{' }

interface LinkMatch {
  index: number
  text: string
}

function countChar(text: string, ch: string): number {
  let count = 0
  for (let i = 0; i < text.length; i++) if (text[i] === ch) count++
  return count
}

/** 去掉末尾标点；成对闭合括号仅在没有对应开括号时剥离，保留如维基链接的 `Foo_(bar)`。 */
function trimTrailing(text: string): string {
  let result = text
  while (result) {
    const stripped = result.replace(TRAILING_PUNCT, '')
    if (stripped !== result) {
      result = stripped
      continue
    }
    const last = result[result.length - 1]
    const opener = BRACKET_PAIRS[last]
    if (opener && countChar(result, last) > countChar(result, opener)) {
      result = result.slice(0, -1)
      continue
    }
    break
  }
  return result
}

function findMatches(lineText: string): LinkMatch[] {
  const found: LinkMatch[] = []
  for (const match of lineText.matchAll(URL_PATTERN)) {
    const text = trimTrailing(match[0])
    if (text) found.push({ index: match.index ?? 0, text })
  }
  for (const match of lineText.matchAll(QUOTED_PATH_PATTERN)) {
    const text = trimTrailing(match[1])
    // 去掉引号后，正文起点相对匹配位置偏移 1
    if (text) found.push({ index: (match.index ?? 0) + 1, text })
  }
  for (const match of lineText.matchAll(PATH_PATTERN)) {
    const text = trimTrailing(match[0])
    if (text) found.push({ index: match.index ?? 0, text })
  }
  // 同一位置优先保留更长的匹配，再丢弃互相重叠的匹配
  found.sort((a, b) => a.index - b.index || b.text.length - a.text.length)
  const result: LinkMatch[] = []
  let end = -1
  for (const match of found) {
    if (match.index < end) continue
    result.push(match)
    end = match.index + match.text.length
  }
  return result
}

/** 取当前行及其折行窗口的文本，返回 [各行文本, 首行行号]，与 xterm 内部 LinkComputer 保持一致。 */
function getWindowedLines(buffer: IBuffer, lineIndex: number): [string[], number] {
  const lines: string[] = []
  let top = lineIndex
  let bottom = lineIndex
  let length = 0
  let line: IBufferLine | undefined = buffer.getLine(lineIndex)
  if (!line) return [lines, top]

  const firstText = line.translateToString(true)
  if (line.isWrapped && firstText[0] !== ' ') {
    let text = ''
    for (length = 0; (line = buffer.getLine(--top)) && length < 2048; ) {
      text = line.translateToString(true)
      length += text.length
      lines.push(text)
      if (!line.isWrapped || text.indexOf(' ') !== -1) break
    }
    lines.reverse()
  }
  lines.push(firstText)
  let text = ''
  for (length = 0; (line = buffer.getLine(++bottom)) && line.isWrapped && length < 2048; ) {
    text = line.translateToString(true)
    length += text.length
    lines.push(text)
    if (text.indexOf(' ') !== -1) break
  }
  return [lines, top]
}

/** 把折行窗口文本中的字符偏移映射回缓冲区坐标（行、列，均从 0 开始）。 */
function mapStrIdx(buffer: IBuffer, row: number, col: number, length: number): [number, number] {
  const nullCell: IBufferCell = buffer.getNullCell()
  let r = row
  let c = col
  let remaining = length
  while (remaining) {
    const line = buffer.getLine(r)
    if (!line) return [-1, -1]
    for (let i = c; i < line.length; ++i) {
      line.getCell(i, nullCell)
      const chars = nullCell.getChars()
      if (nullCell.getWidth()) {
        remaining -= chars.length || 1
        if (i === line.length - 1 && chars === '') {
          const next = buffer.getLine(r + 1)
          if (next && next.isWrapped) {
            next.getCell(0, nullCell)
            if (nullCell.getWidth() === 2) remaining += 1
          }
        }
      }
      if (remaining < 0) return [r, i]
    }
    r++
    c = 0
  }
  return [r, c]
}

/**
 * 终端链接提供器：识别 http(s)/file URL 与 Windows 绝对路径（盘符、UNC、引号包裹的带空格路径）。
 * 仅在按住 Ctrl（macOS 为 Cmd）并左键点击时触发 open 回调。
 */
export function createTerminalLinkProvider(term: Terminal, open: (target: string) => void): ILinkProvider {
  return {
    provideLinks(lineNumber, callback) {
      const buffer = term.buffer.active
      const [lines, top] = getWindowedLines(buffer, lineNumber - 1)
      if (!lines.length) {
        callback(undefined)
        return
      }
      const matches = findMatches(lines.join(''))
      if (!matches.length) {
        callback(undefined)
        return
      }
      const links: ILink[] = []
      for (const match of matches) {
        const [startRow, startCol] = mapStrIdx(buffer, top, 0, match.index)
        if (startRow === -1) continue
        const [endRow, endCol] = mapStrIdx(buffer, startRow, startCol, match.text.length)
        if (endRow === -1) continue
        links.push({
          range: {
            start: { x: startCol + 1, y: startRow + 1 },
            end: { x: endCol, y: endRow + 1 },
          },
          text: match.text,
          activate(event) {
            if (!event.ctrlKey && !event.metaKey) return
            event.preventDefault()
            open(match.text)
          },
        })
      }
      callback(links.length ? links : undefined)
    },
  }
}
