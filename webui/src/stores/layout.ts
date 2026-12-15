import { defineStore } from 'pinia'

export const useLayoutStore = defineStore('layout', {
  state: () => ({
    sidebarWidth: 280,
    editorWidth: 520,
    sidebarCollapsed: false,
    sidebarTab: 'files' as 'files' | 'git',
    editorVisible: true,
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
  },
})
