import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
import type { ShellInfo, Workspace } from '@/bridge/contracts'

export const useWorkspacesStore = defineStore('workspaces', {
  state: () => ({
    workspaces: [] as Workspace[],
    activeId: '',
    shells: [] as ShellInfo[],
    loaded: false,
    addingFromFolder: false,
  }),
  getters: {
    active(state): Workspace | undefined {
      return state.workspaces.find((w) => w.id === state.activeId)
    },
    availableShells(state): ShellInfo[] {
      return state.shells.filter((s) => s.available)
    },
  },
  actions: {
    async load() {
      const res = await rpc.invoke('workspace.list')
      this.workspaces = res.workspaces
      this.shells = res.shells
      this.loaded = true
      if (!this.workspaces.some((w) => w.id === this.activeId)) {
        this.activeId = this.workspaces[0]?.id ?? ''
      }
    },
    async reload() {
      const res = await rpc.invoke('workspace.list')
      this.workspaces = res.workspaces
      this.shells = res.shells
    },
    async addFromFolder(): Promise<Workspace | null> {
      // 对话框打开期间忽略重复点击，避免关掉一个又弹出下一个
      if (this.addingFromFolder) return null
      this.addingFromFolder = true
      try {
        // 原生文件夹对话框是阻塞交互，用户可能停留任意长时间，不能走默认 RPC 超时
        const picked = await rpc.invoke('workspace.pickFolder', undefined, { timeoutMs: 0 })
        if (!picked.path) return null
        const ws = await rpc.invoke('workspace.add', { path: picked.path })
        await this.reload()
        return ws
      } finally {
        this.addingFromFolder = false
      }
    },
    async update(
      id: string,
      patch: { name?: string; path?: string; color?: string; icon?: string; shellId?: string; startupCommand?: string },
    ) {
      const updated = await rpc.invoke('workspace.update', { id, ...patch })
      const index = this.workspaces.findIndex((w) => w.id === id)
      if (index >= 0) this.workspaces[index] = updated
      return updated
    },
    async remove(id: string) {
      await rpc.invoke('workspace.remove', { id })
      await this.reload()
      if (this.activeId === id) this.activeId = this.workspaces[0]?.id ?? ''
    },
    setActive(id: string) {
      if (this.activeId === id) return
      this.activeId = id
      const ws = this.workspaces.find((w) => w.id === id)
      if (ws) ws.lastOpenedAt = new Date().toISOString()
      void rpc.invoke('workspace.touch', { id }).catch(() => {})
    },
    async reorder(ids: string[]) {
      const res = await rpc.invoke('workspace.reorder', { ids })
      this.workspaces = res.workspaces
    },
  },
})
