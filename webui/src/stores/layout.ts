import { defineStore } from 'pinia'
import { applyDocumentTheme, loadStoredTheme, storeTheme, type ThemeMode } from '@/utils/theme'

const WORD_WRAP_KEY = 'termdeck.wordWrap'
const RAIL_MODE_KEY = 'termdeck.workspaceRailMode'

export type WorkspaceRailMode = 'icons' | 'list'

function loadStoredRailMode(): WorkspaceRailMode {
  try {
    return localStorage.getItem(RAIL_MODE_KEY) === 'list' ? 'list' : 'icons'
  } catch {
    return 'icons'
  }
}

function storeRailMode(mode: WorkspaceRailMode) {
  try {
    localStorage.setItem(RAIL_MODE_KEY, mode)
  } catch {
    // 无痕/受限环境下忽略
  }
}

function loadStoredWordWrap(): boolean {
  try {
    return localStorage.getItem(WORD_WRAP_KEY) === '1'
  } catch {
    return false
  }
}

function storeWordWrap(value: boolean) {
  try {
    localStorage.setItem(WORD_WRAP_KEY, value ? '1' : '0')
  } catch {
    // 无痕/受限环境下忽略
  }
}

export const useLayoutStore = defineStore('layout', {
  state: () => ({
    sidebarWidth: 280,
    editorWidth: 520,
    sidebarCollapsed: false,
    sidebarTab: 'files' as 'files' | 'git' | 'sessions' | 'makefile' | 'skills',
    editorVisible: true,
    theme: loadStoredTheme() as ThemeMode,
    wordWrap: loadStoredWordWrap(),
    workspaceRailMode: loadStoredRailMode(),
  }),
  actions: {
    setSidebarWidth(width: number) {
      this.sidebarWidth = Math.min(520, Math.max(180, width))
    },
    setEditorWidth(width: number) {
      this.editorWidth = Math.min(1000, Math.max(320, width))
    },
    toggleSidebar() {
      this.sidebarCollapsed = !this.sidebarCollapsed
    },
    applyTheme(theme: ThemeMode) {
      this.theme = theme === 'light' ? 'light' : 'dark'
      applyDocumentTheme(this.theme)
      storeTheme(this.theme)
    },
    toggleTheme() {
      this.applyTheme(this.theme === 'dark' ? 'light' : 'dark')
    },
    setWordWrap(value: boolean) {
      this.wordWrap = value
      storeWordWrap(value)
    },
    toggleWordWrap() {
      this.setWordWrap(!this.wordWrap)
    },
    setWorkspaceRailMode(mode: WorkspaceRailMode) {
      this.workspaceRailMode = mode
      storeRailMode(mode)
    },
    toggleWorkspaceRailMode() {
      this.setWorkspaceRailMode(this.workspaceRailMode === 'list' ? 'icons' : 'list')
    },
  },
})
