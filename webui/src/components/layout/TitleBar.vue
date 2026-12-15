<script setup lang="ts">
import { computed } from 'vue'
import { rpc } from '@/bridge/rpc'
import { useAppStore } from '@/stores/app'
import { useWorkspacesStore } from '@/stores/workspaces'
import { useLayoutStore } from '@/stores/layout'

const app = useAppStore()
const workspaces = useWorkspacesStore()
const layout = useLayoutStore()
const active = computed(() => workspaces.active)

function onMouseDown(event: MouseEvent) {
  if (event.button !== 0) return
  const target = event.target as HTMLElement
  if (target.closest('.win-buttons')) return
  void rpc.invoke('window.drag').catch(() => {})
}

function onDoubleClick(event: MouseEvent) {
  const target = event.target as HTMLElement
  if (target.closest('.win-buttons')) return
  void app.toggleMaximize()
}

function minimize() {
  void rpc.invoke('window.minimize').catch(() => {})
}

function close() {
  void rpc.invoke('window.close').catch(() => {})
}
</script>

<template>
  <header class="titlebar" @mousedown="onMouseDown" @dblclick="onDoubleClick">
    <div class="brand">
      <span class="logo">T</span>
      <span class="app-name">燧岚终端台</span>
    </div>
    <div v-if="active" class="title-info">
      <span class="dot" :style="{ background: active.color || 'var(--accent)' }"></span>
      <span class="ws-name ellipsis">{{ active.name }}</span>
      <span class="ws-path ellipsis">{{ active.path }}</span>
    </div>
    <div class="spacer"></div>
    <div class="win-buttons">
      <button class="win-btn theme-btn" :title="layout.theme === 'dark' ? '切换到浅色主题' : '切换到深色主题'" @click="layout.toggleTheme()">
        <svg v-if="layout.theme === 'dark'" width="14" height="14" viewBox="0 0 16 16">
          <circle cx="8" cy="8" r="3.2" fill="none" stroke="currentColor" stroke-width="1.3" />
          <path d="M8 1.2v1.8M8 13v1.8M1.2 8H3M13 8h1.8M3.2 3.2l1.3 1.3M11.5 11.5l1.3 1.3M12.8 3.2l-1.3 1.3M4.5 11.5l-1.3 1.3" stroke="currentColor" stroke-width="1.3" stroke-linecap="round" />
        </svg>
        <svg v-else width="14" height="14" viewBox="0 0 16 16">
          <path d="M13.2 9.8A5.8 5.8 0 0 1 6.2 2.8a5.8 5.8 0 1 0 7 7z" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round" />
        </svg>
      </button>
      <button class="win-btn" title="最小化" @click="minimize">
        <svg width="10" height="10" viewBox="0 0 10 10"><path d="M0 5h10" stroke="currentColor" stroke-width="1.2" /></svg>
      </button>
      <button class="win-btn" :title="app.maximized ? '还原' : '最大化'" @click="app.toggleMaximize()">
        <svg v-if="!app.maximized" width="10" height="10" viewBox="0 0 10 10">
          <rect x="0.6" y="0.6" width="8.8" height="8.8" fill="none" stroke="currentColor" stroke-width="1.2" />
        </svg>
        <svg v-else width="10" height="10" viewBox="0 0 10 10">
          <rect x="0.6" y="2.6" width="6.8" height="6.8" fill="none" stroke="currentColor" stroke-width="1.2" />
          <path d="M2.6 2.6V0.6h6.8v6.8H7.4" fill="none" stroke="currentColor" stroke-width="1.2" />
        </svg>
      </button>
      <button class="win-btn close" title="关闭" @click="close">
        <svg width="10" height="10" viewBox="0 0 10 10">
          <path d="M1 1l8 8M9 1l-8 8" stroke="currentColor" stroke-width="1.2" />
        </svg>
      </button>
    </div>
  </header>
</template>

<style scoped>
.titlebar {
  height: var(--titlebar-h);
  display: flex;
  align-items: center;
  gap: 14px;
  padding-left: 12px;
  background: var(--bg-titlebar);
  border-bottom: 1px solid var(--border-subtle);
  flex-shrink: 0;
}
.brand {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-shrink: 0;
}
.logo {
  width: 20px;
  height: 20px;
  border-radius: 5px;
  background: linear-gradient(135deg, var(--accent), var(--purple));
  color: var(--on-accent);
  font-weight: 700;
  font-size: 12px;
  display: inline-flex;
  align-items: center;
  justify-content: center;
}
.app-name {
  font-weight: 600;
  font-size: 12.5px;
  letter-spacing: 0.3px;
  color: var(--titlebar-text);
}
.title-info {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
  font-size: 12px;
  color: var(--titlebar-text-dim);
  overflow: hidden;
}
.dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  flex-shrink: 0;
}
.ws-name {
  color: var(--titlebar-text);
  font-weight: 500;
  flex-shrink: 0;
  max-width: 160px;
}
.ws-path {
  color: var(--titlebar-text-dim);
  opacity: 0.8;
  font-size: 11.5px;
}
.spacer {
  flex: 1;
  height: 100%;
}
.win-buttons {
  display: flex;
  height: 100%;
  flex-shrink: 0;
}
.win-btn {
  width: 44px;
  height: 100%;
  border: none;
  background: transparent;
  color: var(--titlebar-text);
  display: inline-flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}
.win-btn:hover {
  background: rgba(128, 128, 128, 0.25);
  color: var(--titlebar-text);
}
.win-btn.theme-btn {
  width: 36px;
}
.win-btn.close:hover {
  background: #c42b1c;
  color: #fff;
}
</style>
