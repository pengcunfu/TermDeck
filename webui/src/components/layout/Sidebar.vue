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
      <button
        class="sidebar-tab"
        :class="{ active: layout.sidebarTab === 'files' }"
        title="文件"
        @click="layout.sidebarTab = 'files'"
      >
        <i class="codicon codicon-files"></i>
      </button>
      <button
        class="sidebar-tab"
        :class="{ active: layout.sidebarTab === 'git' }"
        title="Git"
        @click="layout.sidebarTab = 'git'"
      >
        <i class="codicon codicon-source-control"></i>
      </button>
      <button
        class="sidebar-tab"
        :class="{ active: layout.sidebarTab === 'sessions' }"
        title="会话（管理 VS Code 中的 Claude Code 会话）"
        @click="layout.sidebarTab = 'sessions'"
      >
        <i class="codicon codicon-comment-discussion"></i>
      </button>
      <button
        class="sidebar-tab"
        :class="{ active: layout.sidebarTab === 'makefile' }"
        title="Makefile（识别并执行 Makefile 中的命令）"
        @click="layout.sidebarTab = 'makefile'"
      >
        <i class="codicon codicon-tools"></i>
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
  align-items: center;
  height: 36px;
  flex-shrink: 0;
  border-bottom: 1px solid var(--border-subtle);
  background: var(--bg-sidebar);
}
.sidebar-tab {
  width: 36px;
  height: 28px;
  padding: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  border: none;
  background: transparent;
  color: var(--text-muted);
  font-size: 16px;
  cursor: pointer;
  border-radius: var(--radius);
  margin: 0 2px;
  flex-shrink: 0;
}
.sidebar-tab:hover {
  color: var(--text-dim);
  background: var(--bg-hover);
}
.sidebar-tab.active {
  color: var(--text);
  background: var(--bg-active);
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
