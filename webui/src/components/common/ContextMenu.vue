<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted } from 'vue'

export interface ContextMenuItem {
  label?: string
  danger?: boolean
  disabled?: boolean
  separator?: boolean
  action?: () => void
}

const props = defineProps<{ x: number; y: number; items: ContextMenuItem[] }>()
const emit = defineEmits<{ (e: 'close'): void }>()

const MENU_WIDTH = 196
const ITEM_HEIGHT = 28
const SEPARATOR_HEIGHT = 9
const PADDING = 4

const style = computed(() => {
  const content = props.items.reduce((sum, item) => sum + (item.separator ? SEPARATOR_HEIGHT : ITEM_HEIGHT), 0)
  const height = content + PADDING * 2 + 2
  const left = Math.min(props.x, window.innerWidth - MENU_WIDTH - 4)
  const top = Math.min(props.y, window.innerHeight - height - 4)
  return { left: `${Math.max(4, left)}px`, top: `${Math.max(4, top)}px` }
})

function choose(item: ContextMenuItem) {
  if (item.disabled || item.separator) return
  emit('close')
  item.action?.()
}

function onPointerDown(event: PointerEvent) {
  const target = event.target as HTMLElement | null
  if (target?.closest('.ctx-menu')) return
  emit('close')
}

function onKeyDown(event: KeyboardEvent) {
  if (event.key === 'Escape') emit('close')
}

function onDismiss() {
  emit('close')
}

onMounted(() => {
  window.addEventListener('pointerdown', onPointerDown, true)
  window.addEventListener('keydown', onKeyDown, true)
  window.addEventListener('resize', onDismiss)
  window.addEventListener('blur', onDismiss)
})

onBeforeUnmount(() => {
  window.removeEventListener('pointerdown', onPointerDown, true)
  window.removeEventListener('keydown', onKeyDown, true)
  window.removeEventListener('resize', onDismiss)
  window.removeEventListener('blur', onDismiss)
})
</script>

<template>
  <Teleport to="body">
    <div class="ctx-menu" :style="style" @contextmenu.prevent>
      <template v-for="(item, index) in items" :key="item.separator ? `sep-${index}` : `${item.label}-${index}`">
        <div v-if="item.separator" class="ctx-sep"></div>
        <button
          v-else
          class="ctx-item"
          :class="{ danger: item.danger }"
          :disabled="item.disabled"
          @click="choose(item)"
        >
          {{ item.label }}
        </button>
      </template>
    </div>
  </Teleport>
</template>

<style scoped>
.ctx-menu {
  position: fixed;
  z-index: 4000;
  min-width: 140px;
  padding: 4px;
  background: var(--bg-overlay);
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  box-shadow: 0 8px 24px var(--shadow);
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.ctx-sep {
  height: 1px;
  margin: 3px 6px;
  background: var(--border-strong);
  flex-shrink: 0;
}
.ctx-item {
  height: 28px;
  padding: 0 10px;
  border: none;
  border-radius: 5px;
  background: transparent;
  color: var(--text);
  font-size: 12px;
  text-align: left;
  cursor: pointer;
  white-space: nowrap;
}
.ctx-item:hover:not(:disabled) {
  background: var(--bg-hover);
}
.ctx-item.danger {
  color: var(--red-text);
}
.ctx-item:disabled {
  opacity: 0.4;
  cursor: default;
}
</style>
