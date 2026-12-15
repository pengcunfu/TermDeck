<script setup lang="ts">
import { useTerminalsStore, type PaneNode, type PaneSplit } from '@/stores/terminals'
import TerminalPane from './TerminalPane.vue'

defineOptions({ name: 'SplitTree' })

const props = defineProps<{ workspaceId: string; node: PaneNode; focusedPaneId: string }>()
const emit = defineEmits<{
  (e: 'focus', paneId: string): void
  (e: 'split', payload: { paneId: string; dir: 'row' | 'col' }): void
}>()

const terminals = useTerminalsStore()

function firstStyle(node: PaneSplit) {
  return {
    flex: `0 0 calc(${(node.ratio * 100).toFixed(2)}% - 2px)`,
    minWidth: 0,
    minHeight: 0,
  }
}

function onGutterDown(event: PointerEvent, node: PaneSplit) {
  event.preventDefault()
  event.stopPropagation()
  const gutter = event.currentTarget as HTMLElement
  const container = gutter.parentElement as HTMLElement
  const rect = container.getBoundingClientRect()
  let last = node.dir === 'row' ? event.clientX : event.clientY
  let ratio = node.ratio
  gutter.setPointerCapture(event.pointerId)

  const move = (ev: PointerEvent) => {
    const pos = node.dir === 'row' ? ev.clientX : ev.clientY
    const total = node.dir === 'row' ? rect.width : rect.height
    if (total <= 0) return
    ratio = Math.min(0.9, Math.max(0.1, ratio + (pos - last) / total))
    last = pos
    terminals.setRatio(props.workspaceId, node.id, ratio)
  }
  const up = (ev: PointerEvent) => {
    gutter.removeEventListener('pointermove', move)
    gutter.removeEventListener('pointerup', up)
    try {
      gutter.releasePointerCapture(ev.pointerId)
    } catch {
      // ignore
    }
  }
  gutter.addEventListener('pointermove', move)
  gutter.addEventListener('pointerup', up)
}
</script>

<template>
  <div v-if="node.type === 'leaf'" class="split-leaf">
    <TerminalPane
      :workspace-id="workspaceId"
      :leaf="node"
      :focused="focusedPaneId === node.id"
      @focus="(id) => emit('focus', id)"
      @split="(payload) => emit('split', payload)"
    />
  </div>
  <div v-else class="split-node" :class="node.dir">
    <div class="split-child" :style="firstStyle(node)">
      <SplitTree
        :workspace-id="workspaceId"
        :node="node.first"
        :focused-pane-id="focusedPaneId"
        @focus="(id) => emit('focus', id)"
        @split="(payload) => emit('split', payload)"
      />
    </div>
    <div class="split-gutter" :class="node.dir" @pointerdown="onGutterDown($event, node)"></div>
    <div class="split-child split-second">
      <SplitTree
        :workspace-id="workspaceId"
        :node="node.second"
        :focused-pane-id="focusedPaneId"
        @focus="(id) => emit('focus', id)"
        @split="(payload) => emit('split', payload)"
      />
    </div>
  </div>
</template>

<style scoped>
.split-leaf,
.split-node {
  width: 100%;
  height: 100%;
  min-width: 0;
  min-height: 0;
  overflow: hidden;
}
.split-node {
  display: flex;
}
.split-node.row {
  flex-direction: row;
}
.split-node.col {
  flex-direction: column;
}
.split-child {
  display: flex;
  overflow: hidden;
}
.split-second {
  flex: 1 1 0;
  min-width: 0;
  min-height: 0;
}
.split-gutter {
  flex-shrink: 0;
  background: var(--border);
  transition: background 0.12s;
  position: relative;
  z-index: 3;
}
.split-gutter.row {
  width: 4px;
  cursor: col-resize;
}
.split-gutter.col {
  height: 4px;
  cursor: row-resize;
}
.split-gutter:hover,
.split-gutter:active {
  background: var(--accent);
}
</style>
