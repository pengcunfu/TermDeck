import { defineStore } from 'pinia'
import { rpc } from '@/bridge/rpc'
import type { ClaudeSkillInfo, ClaudeSkillSyncStatus } from '@/bridge/contracts'

export const useClaudeSkillsStore = defineStore('claudeSkills', {
  state: () => ({
    skills: [] as ClaudeSkillInfo[],
    status: null as ClaudeSkillSyncStatus | null,
    loading: false,
    loaded: false,
    error: '',
    syncing: false,
    restoring: false,
    workspaceId: '',
  }),
  actions: {
    async refresh(workspaceId: string, silent = false) {
      this.workspaceId = workspaceId
      if (!silent) this.loading = true
      try {
        const res = await rpc.invoke('claudeSkills.list', { workspaceId })
        this.skills = res.skills
        this.error = ''
        this.loaded = true
      } catch (error) {
        this.error = error instanceof Error ? error.message : String(error)
      } finally {
        this.loading = false
      }
    },

    async refreshStatus() {
      try {
        this.status = await rpc.invoke('claudeSkills.syncStatus')
      } catch (error) {
        this.error = error instanceof Error ? error.message : String(error)
      }
    },

    async syncNow() {
      if (this.syncing) return null
      this.syncing = true
      try {
        const result = await rpc.invoke('claudeSkills.syncNow')
        await this.refreshStatus()
        if (this.workspaceId) await this.refresh(this.workspaceId, true)
        return result
      } finally {
        this.syncing = false
      }
    },

    async restore() {
      if (this.restoring) return null
      this.restoring = true
      try {
        const result = await rpc.invoke('claudeSkills.restore')
        await this.refreshStatus()
        if (this.workspaceId) await this.refresh(this.workspaceId, true)
        return result
      } finally {
        this.restoring = false
      }
    },
  },
})
