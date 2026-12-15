import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
import type { ClaudeSessionInfo } from '@/bridge/contracts'

export interface WorkspaceClaudeSessionsState {
  sessions: ClaudeSessionInfo[]
  loading: boolean
  loaded: boolean
  error: string
  filter: 'vscode' | 'all'
  query: string
}

function emptyState(): WorkspaceClaudeSessionsState {
  return {
    sessions: [],
    loading: false,
    loaded: false,
    error: '',
    filter: 'vscode',
    query: '',
  }
}

export const useClaudeSessionsStore = defineStore('claudeSessions', {
  state: () => ({
    byWorkspace: {} as Record<string, WorkspaceClaudeSessionsState>,
  }),
  actions: {
    ensure(wsId: string): WorkspaceClaudeSessionsState {
      if (!this.byWorkspace[wsId]) this.byWorkspace[wsId] = emptyState()
      return this.byWorkspace[wsId]
    },

    async refresh(wsId: string, silent = false) {
      const state = this.ensure(wsId)
      if (!silent) state.loading = true
      try {
        const res = await rpc.invoke('claudeSessions.list', { workspaceId: wsId })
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
      const res = await rpc.invoke('claudeSessions.delete', { workspaceId: wsId, sessionId })
      if (res.ok) await this.refresh(wsId, true)
      return res.ok
    },
  },
})
