import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
import type { CodexSessionInfo } from '@/bridge/contracts'

export interface WorkspaceCodexSessionsState {
  sessions: CodexSessionInfo[]
  loading: boolean
  loaded: boolean
  error: string
  query: string
}

function emptyState(): WorkspaceCodexSessionsState {
  return {
    sessions: [],
    loading: false,
    loaded: false,
    error: '',
    query: '',
  }
}

export const useCodexSessionsStore = defineStore('codexSessions', {
  state: () => ({
    byWorkspace: {} as Record<string, WorkspaceCodexSessionsState>,
  }),
  actions: {
    ensure(wsId: string): WorkspaceCodexSessionsState {
      if (!this.byWorkspace[wsId]) this.byWorkspace[wsId] = emptyState()
      return this.byWorkspace[wsId]
    },

    async refresh(wsId: string, silent = false) {
      const state = this.ensure(wsId)
      if (!silent) state.loading = true
      try {
        const res = await rpc.invoke('codexSessions.list', { workspaceId: wsId })
        state.sessions = res.sessions
        state.error = ''
        state.loaded = true
      } catch (error) {
        state.error = error instanceof Error ? error.message : String(error)
      } finally {
        state.loading = false
      }
    },

    async remove(wsId: string, sessionId: string): Promise<boolean> {
      const res = await rpc.invoke('codexSessions.delete', { workspaceId: wsId, sessionId })
      if (res.ok) await this.refresh(wsId, true)
      return res.ok
    },
  },
})
