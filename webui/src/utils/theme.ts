export type ThemeMode = 'dark' | 'light'

const STORAGE_KEY = 'termdeck.theme'

export function loadStoredTheme(): ThemeMode {
  try {
    return localStorage.getItem(STORAGE_KEY) === 'light' ? 'light' : 'dark'
  } catch {
    return 'dark'
  }
}

export function storeTheme(theme: ThemeMode) {
  try {
    localStorage.setItem(STORAGE_KEY, theme)
  } catch {
    // 无痕/受限环境下忽略
  }
}

export function applyDocumentTheme(theme: ThemeMode) {
  const root = document.documentElement
  root.classList.toggle('dark', theme === 'dark')
  root.classList.toggle('light', theme === 'light')
  root.dataset.theme = theme
}

/** xterm 终端配色：VS Code Dark+ / Light+ 终端色板 */
export function xtermTheme(dark: boolean) {
  if (dark) {
    return {
      background: '#1e1e1e',
      foreground: '#cccccc',
      cursor: '#aeafad',
      cursorAccent: '#1e1e1e',
      selectionBackground: 'rgba(38, 79, 120, 0.8)',
      black: '#000000',
      red: '#cd3131',
      green: '#0dbc79',
      yellow: '#e5e510',
      blue: '#2472c8',
      magenta: '#bc3fbc',
      cyan: '#11a8cd',
      white: '#e5e5e5',
      brightBlack: '#666666',
      brightRed: '#f14c4c',
      brightGreen: '#23d18b',
      brightYellow: '#f5f543',
      brightBlue: '#3b8eea',
      brightMagenta: '#d670d6',
      brightCyan: '#29b8db',
      brightWhite: '#e5e5e5',
    }
  }
  return {
    background: '#ffffff',
    foreground: '#1f2328',
    cursor: '#1f2328',
    cursorAccent: '#ffffff',
    selectionBackground: 'rgba(0, 103, 192, 0.25)',
    black: '#1f2328',
    red: '#c9252d',
    green: '#1a7f37',
    yellow: '#7a5c00',
    blue: '#0451a5',
    magenta: '#a21caf',
    cyan: '#0b7285',
    white: '#3d444d',
    brightBlack: '#59636e',
    brightRed: '#c9252d',
    brightGreen: '#1a7f37',
    brightYellow: '#8a6a00',
    brightBlue: '#0451a5',
    brightMagenta: '#a21caf',
    brightCyan: '#0b7285',
    brightWhite: '#6b7280',
  }
}
