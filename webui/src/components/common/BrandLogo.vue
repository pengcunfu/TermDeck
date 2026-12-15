<script setup lang="ts">
import { computed } from 'vue'

const props = withDefaults(defineProps<{ size?: number }>(), { size: 20 })

// 与 scripts/generate-icon.py 保持同一套 64 单位坐标系
const compact = computed(() => props.size <= 24)
const strokeWidth = computed(() => (compact.value ? 7.5 : 6.2))
const arrow = computed(() =>
  compact.value ? 'M14 19 30 32 14 45' : 'M16 20 30 32 16 44',
)
const underscore = computed(() => (compact.value ? 'M36 45h14' : 'M36 44h12'))
</script>

<template>
  <svg
    :width="size"
    :height="size"
    viewBox="0 0 64 64"
    fill="none"
    class="brand-logo"
    aria-hidden="true"
  >
    <rect width="64" height="64" rx="15" fill="#000000" />
    <path
      :d="arrow"
      stroke="#F0FDFA"
      :stroke-width="strokeWidth"
      stroke-linecap="round"
      stroke-linejoin="round"
    />
    <path
      :d="underscore"
      stroke="#FBBF24"
      :stroke-width="strokeWidth"
      stroke-linecap="round"
    />
  </svg>
</template>

<style scoped>
.brand-logo {
  display: block;
  flex-shrink: 0;
}
</style>
