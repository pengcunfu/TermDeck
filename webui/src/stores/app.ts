import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
import type { AppInfo, ShellInfo } from '@/bridge/contracts'

export const useAppStore = defineStore('app', {
  state: () => ({
    info: null as AppInfo | null,
    shells: [] as ShellInfo[],
    ready: false,
    initialized: false,
    maximized: false,
  }),
  actions: {
    async init() {
      if (this.initialized) return
      const info = await rpc.invoke('app.ready')
      this.info = info
      this.shells = info.shells
      this.ready = true
      this.initialized = true
    },
    async toggleMaximize() {
      const res = await rpc.invoke('window.toggleMaximize')
      this.maximized = res.maximized
    },
  },
})
