<script setup lang="ts">
import { computed } from 'vue'
import { useLayoutStore } from '@/stores/layout'
import { useWorkspacesStore } from '@/stores/workspaces'
import FileTree from '@/components/files/FileTree.vue'
import GitPanel from '@/components/git/GitPanel.vue'
import ClaudeSessionsPanel from '@/components/sessions/ClaudeSessionsPanel.vue'
import MakefilePanel from '@/components/make/MakefilePanel.vue'

const layout = useLayoutStore()
const workspaces = useWorkspacesStore()

const wsId = computed(() => workspaces.activeId)
</script>

<template>
  <aside class="sidebar">
    <div class="sidebar-tabs">
      <button class="sidebar-tab" :class="{ active: layout.sidebarTab === 'files' }" @click="layout.sidebarTab = 'files'">
        文件
      </button>
      <button class="sidebar-tab" :class="{ active: layout.sidebarTab === 'git' }" @click="layout.sidebarTab = 'git'">
        Git
      </button>
      <button
        class="sidebar-tab"
        :class="{ active: layout.sidebarTab === 'sessions' }"
        title="管理 VS Code 中的 Claude Code 会话"
        @click="layout.sidebarTab = 'sessions'"
      >
        会话
      </button>
      <button
        class="sidebar-tab"
        :class="{ active: layout.sidebarTab === 'makefile' }"
        title="识别并执行 Makefile 中的命令"
        @click="layout.sidebarTab = 'makefile'"
      >
        Makefile
      </button>
    </div>
    <div class="sidebar-body">
      <template v-if="wsId">
        <FileTree v-show="layout.sidebarTab === 'files'" :key="'ft-' + wsId" :workspace-id="wsId" />
        <GitPanel v-if="layout.sidebarTab === 'git'" :key="'git-' + wsId" :workspace-id="wsId" />
        <ClaudeSessionsPanel
          v-if="layout.sidebarTab === 'sessions'"
          :key="'sessions-' + wsId"
          :workspace-id="wsId"
        />
        <MakefilePanel
          v-if="layout.sidebarTab === 'makefile'"
          :key="'make-' + wsId"
          :workspace-id="wsId"
        />
      </template>
      <div v-else class="empty-hint">点击左侧 + 添加项目文件夹作为工作空间</div>
    </div>
  </aside>
</template>

<style scoped>
.sidebar {
  width: 100%;
  height: 100%;
  display: flex;
  flex-direction: column;
  min-width: 0;
  min-height: 0;
  background: var(--bg-sidebar);
}
.sidebar-tabs {
  display: flex;
  height: 32px;
  flex-shrink: 0;
  border-bottom: 1px solid var(--border-subtle);
  background: var(--bg-sidebar);
}
.sidebar-tab {
  flex: 1 1 0;
  min-width: 0;
  border: none;
  background: transparent;
  color: var(--text-muted);
  font-size: 12px;
  font-weight: 500;
  cursor: pointer;
  position: relative;
  letter-spacing: 0.3px;
}
.sidebar-tab:hover {
  color: var(--text-dim);
}
.sidebar-tab.active {
  color: var(--text);
}
.sidebar-tab.active::after {
  content: '';
  position: absolute;
  left: 18%;
  right: 18%;
  bottom: -1px;
  height: 2px;
  background: var(--accent);
  border-radius: 1px;
}
.sidebar-body {
  flex: 1;
  min-height: 0;
  position: relative;
  display: flex;
  flex-direction: column;
}
.sidebar-body > * {
  flex: 1;
  min-height: 0;
}
</style>
