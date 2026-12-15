import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
import type { MakefileTargetInfo } from '@/bridge/contracts'

export interface WorkspaceMakefileState {
  exists: boolean
  file: string
  targets: MakefileTargetInfo[]
  loading: boolean
  loaded: boolean
  error: string
}

function emptyState(): WorkspaceMakefileState {
  return {
    exists: false,
    file: '',
    targets: [],
    loading: false,
    loaded: false,
    error: '',
  }
}

export const useMakefilesStore = defineStore('makefiles', {
  state: () => ({
    byWorkspace: {} as Record<string, WorkspaceMakefileState>,
  }),
  actions: {
    ensure(wsId: string): WorkspaceMakefileState {
      if (!this.byWorkspace[wsId]) this.byWorkspace[wsId] = emptyState()
      return this.byWorkspace[wsId]
    },

    async refresh(wsId: string, silent = false) {
      const state = this.ensure(wsId)
      if (!silent) state.loading = true
      try {
        const res = await rpc.invoke('makefile.list', { workspaceId: wsId })
        state.exists = res.exists
        state.file = res.file ?? ''
        state.targets = res.targets
        state.error = ''
        state.loaded = true
      } catch (error) {
        state.error = error instanceof Error ? error.message : String(error)
      } finally {
        state.loading = false
      }
    },
  },
})
