<script setup lang="ts">
const props = defineProps<{ direction: 'vertical' | 'horizontal' }>()
const emit = defineEmits<{ (e: 'resize', delta: number): void }>()

function onPointerDown(event: PointerEvent) {
  event.preventDefault()
  const target = event.currentTarget as HTMLElement
  let last = props.direction === 'vertical' ? event.clientX : event.clientY
  target.setPointerCapture(event.pointerId)

  const move = (ev: PointerEvent) => {
    const pos = props.direction === 'vertical' ? ev.clientX : ev.clientY
    const delta = pos - last
    last = pos
    if (delta !== 0) emit('resize', delta)
  }
  const up = (ev: PointerEvent) => {
    target.removeEventListener('pointermove', move)
    target.removeEventListener('pointerup', up)
    try {
      target.releasePointerCapture(ev.pointerId)
    } catch {
      // ignore
    }
  }
  target.addEventListener('pointermove', move)
  target.addEventListener('pointerup', up)
}
</script>

<template>
  <div class="splitter" :class="direction" @pointerdown="onPointerDown"></div>
</template>

<style scoped>
.splitter {
  flex-shrink: 0;
  background: transparent;
  transition: background 0.12s;
  position: relative;
  z-index: 5;
}
.splitter.vertical {
  width: 5px;
  cursor: col-resize;
  margin: 0 -2px;
}
.splitter.horizontal {
  height: 5px;
  cursor: row-resize;
  margin: -2px 0;
}
.splitter:hover,
.splitter:active {
  background: var(--accent-soft);
}
</style>
