<script setup lang="ts">
import { computed } from 'vue'
import { rpc } from '@/bridge/rpc'
import { useAppStore } from '@/stores/app'
import { useWorkspacesStore } from '@/stores/workspaces'

const app = useAppStore()
const workspaces = useWorkspacesStore()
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
  background: var(--bg-elevated);
  border-bottom: 1px solid var(--border);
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
  background: linear-gradient(135deg, #4c8dff, #a371f7);
  color: #fff;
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
}
.title-info {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
  font-size: 12px;
  color: var(--text-dim);
  overflow: hidden;
}
.dot {
  width: 7px;
  height: 7px;
  border-radius: 50%;
  flex-shrink: 0;
}
.ws-name {
  color: var(--text);
  font-weight: 500;
  flex-shrink: 0;
  max-width: 160px;
}
.ws-path {
  color: var(--text-muted);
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
  color: var(--text-dim);
  display: inline-flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}
.win-btn:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.win-btn.close:hover {
  background: #c42b1c;
  color: #fff;
}
</style>
