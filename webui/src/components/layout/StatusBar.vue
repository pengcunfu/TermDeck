<script setup lang="ts">
import { computed } from 'vue'
import { useAppStore } from '@/stores/app'
import { useWorkspacesStore } from '@/stores/workspaces'
import { useTerminalsStore, type PaneNode } from '@/stores/terminals'
import { useGitStore } from '@/stores/git'
import { useLayoutStore } from '@/stores/layout'

const app = useAppStore()
const workspaces = useWorkspacesStore()
const terminals = useTerminalsStore()
const git = useGitStore()
const layout = useLayoutStore()

const active = computed(() => workspaces.active)

function countLeaves(node: PaneNode | undefined): number {
  if (!node) return 0
  if (node.type === 'leaf') return 1
  return countLeaves(node.first) + countLeaves(node.second)
}

const terminalCount = computed(() => {
  const wsId = workspaces.activeId
  if (!wsId) return 0
  const state = terminals.byWorkspace[wsId]
  if (!state) return 0
  return state.tabs.reduce((sum, tab) => sum + countLeaves(tab.root), 0)
})

const gitSummary = computed(() => {
  const status = git.byWorkspace[workspaces.activeId]?.status
  if (!status?.isRepo) return ''
  const changed = status.files.length
  let text = status.detached ? '分离头指针' : status.branch
  if (status.upstream) {
    if (status.ahead > 0) text += ` ↑${status.ahead}`
    if (status.behind > 0) text += ` ↓${status.behind}`
  }
  return changed > 0 ? `${text} · ${changed} 处变更` : text
})
</script>

<template>
  <footer class="statusbar">
    <button class="sb-btn" title="折叠/展开侧栏 (Ctrl+B)" @click="layout.toggleSidebar()">
      <svg width="13" height="13" viewBox="0 0 14 14">
        <path d="M2 3.5h10M2 7h10M2 10.5h10" stroke="currentColor" stroke-width="1.3" stroke-linecap="round" />
      </svg>
    </button>
    <span class="item path ellipsis" :title="active?.path">{{ active?.path || '未打开工作空间' }}</span>
    <span class="spacer"></span>
    <button v-if="gitSummary" class="item link" title="打开 Git 面板" @click="layout.sidebarCollapsed = false; layout.sidebarTab = 'git'">
      <span class="branch-icon">⑂</span>
      <span>{{ gitSummary }}</span>
    </button>
    <span class="item">{{ terminalCount }} 个终端</span>
    <span class="item muted">{{ app.info?.name }} v{{ app.info?.version }}</span>
  </footer>
</template>

<style scoped>
.statusbar {
  height: var(--statusbar-h);
  background: var(--statusbar-bg);
  border-top: 1px solid var(--statusbar-border);
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 0 10px;
  font-size: 11.5px;
  color: var(--statusbar-fg);
  flex-shrink: 0;
}
.sb-btn {
  width: 22px;
  height: 20px;
  border: none;
  border-radius: 4px;
  background: transparent;
  color: inherit;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
  padding: 0;
  flex-shrink: 0;
}
.sb-btn:hover {
  background: var(--statusbar-hover);
}
.spacer {
  flex: 1;
}
.item {
  display: inline-flex;
  align-items: center;
  gap: 5px;
  white-space: nowrap;
}
.path {
  max-width: 46vw;
  color: var(--statusbar-fg-strong);
}
.link {
  border: none;
  background: transparent;
  color: inherit;
  cursor: pointer;
  padding: 0 4px;
  height: 100%;
  font-size: 11.5px;
  font-family: inherit;
}
.link:hover {
  background: var(--statusbar-hover);
}
.muted {
  color: var(--statusbar-fg);
}
.branch-icon {
  color: inherit;
  font-size: 12px;
}
</style>
