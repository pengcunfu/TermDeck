import { defineStore } from 'pinia'
import { applyDocumentTheme, loadStoredTheme, storeTheme, type ThemeMode } from '@/utils/theme'

export const useLayoutStore = defineStore('layout', {
  state: () => ({
    sidebarWidth: 280,
    editorWidth: 520,
    sidebarCollapsed: false,
    sidebarTab: 'files' as 'files' | 'git',
    editorVisible: true,
    theme: loadStoredTheme() as ThemeMode,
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
  },
})
