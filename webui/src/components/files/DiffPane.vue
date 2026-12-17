<script setup lang="ts">
import type { DiffTab } from '@/stores/files'
import DiffView from './DiffView.vue'

export type HunkAction = 'stage' | 'unstage' | 'discard'
export interface LineSelection {
  oldStart: number
  oldEnd: number
  newStart: number
  newEnd: number
}

defineProps<{
  diff: DiffTab
  hunkActions: HunkAction[]
}>()

const emit = defineEmits<{
  (e: 'hunk-action', payload: { action: HunkAction; hunkIndex: number }): void
  (e: 'line-selection', payload: LineSelection | null): void
}>()
</script>

<template>
  <div class="diff-pane">
    <div v-if="diff.loading" class="state-hint">正在加载差异…</div>
    <div v-else-if="diff.error" class="state-hint error">{{ diff.error }}</div>
    <div v-else-if="diff.isBinary && (diff.originalImage || diff.modifiedImage)" class="image-diff">
      <div class="image-diff-pane">
        <div class="image-diff-head">原始版本</div>
        <div class="image-diff-body">
          <img v-if="diff.originalImage" :src="diff.originalImage" alt="原始版本" />
          <span v-else class="image-diff-empty">无原始版本</span>
        </div>
      </div>
      <div class="image-diff-pane">
        <div class="image-diff-head">修改后版本</div>
        <div class="image-diff-body">
          <img v-if="diff.modifiedImage" :src="diff.modifiedImage" alt="修改后版本" />
          <span v-else class="image-diff-empty">无修改后版本</span>
        </div>
      </div>
    </div>
    <div v-else-if="diff.isBinary" class="state-hint">二进制文件，无法显示文本差异</div>
    <DiffView
      v-else
      :original="diff.original"
      :modified="diff.modified"
      :language="diff.language"
      :side-by-side="diff.sideBySide"
      :hunks="diff.hunks"
      :hunk-actions="hunkActions"
      @hunk-action="(payload) => emit('hunk-action', payload)"
      @line-selection="(payload) => emit('line-selection', payload)"
    />
  </div>
</template>

<style scoped>
.diff-pane {
  width: 100%;
  height: 100%;
  min-height: 0;
  min-width: 0;
  position: relative;
  background: var(--bg-editor);
}
.state-hint {
  height: 100%;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 10px;
  color: var(--text-muted);
  font-size: 12.5px;
  text-align: center;
  padding: 24px;
}
.state-hint.error {
  color: var(--red-text);
}
.image-diff {
  display: flex;
  flex-wrap: wrap;
  gap: 10px;
  height: 100%;
  padding: 12px;
  overflow: auto;
  background: var(--bg-editor);
}
.image-diff-pane {
  flex: 1 1 260px;
  min-width: 0;
  min-height: 160px;
  display: flex;
  flex-direction: column;
  border: 1px solid var(--border);
  border-radius: 6px;
  overflow: hidden;
  background: var(--bg-panel-2);
}
.image-diff-head {
  height: 26px;
  display: flex;
  align-items: center;
  padding: 0 10px;
  font-size: 11.5px;
  font-weight: 600;
  color: var(--text-dim);
  border-bottom: 1px solid var(--border-subtle);
  flex-shrink: 0;
}
.image-diff-body {
  flex: 1;
  min-height: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 10px;
  background-image:
    linear-gradient(45deg, color-mix(in srgb, var(--bg-hover) 55%, transparent) 25%, transparent 25%),
    linear-gradient(-45deg, color-mix(in srgb, var(--bg-hover) 55%, transparent) 25%, transparent 25%),
    linear-gradient(45deg, transparent 75%, color-mix(in srgb, var(--bg-hover) 55%, transparent) 75%),
    linear-gradient(-45deg, transparent 75%, color-mix(in srgb, var(--bg-hover) 55%, transparent) 75%);
  background-size: 16px 16px;
  background-position: 0 0, 0 8px, 8px -8px, -8px 0;
}
.image-diff-body img {
  max-width: 100%;
  max-height: 100%;
  object-fit: contain;
  display: block;
}
.image-diff-empty {
  color: var(--text-muted);
  font-size: 12px;
}
</style>
