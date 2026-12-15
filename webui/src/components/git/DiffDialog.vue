<script setup lang="ts">
import { computed } from 'vue'
import { useGitStore } from '@/stores/git'
import DiffView from '@/components/files/DiffView.vue'

const git = useGitStore()
const diff = computed(() => git.diff)

function onVisibleChange(visible: boolean) {
  if (!visible) git.closeDiff()
}
</script>

<template>
  <el-dialog
    :model-value="diff.visible"
    :title="diff.title"
    width="86%"
    top="4vh"
    class="diff-dialog"
    append-to-body
    destroy-on-close
    @update:model-value="onVisibleChange"
  >
    <template #header>
      <div class="diff-header">
        <span class="diff-title ellipsis" :title="diff.title">{{ diff.title }}</span>
        <span v-if="diff.truncated" class="diff-note">内容较大，仅显示前 512KB</span>
        <button class="diff-toggle" @click="diff.sideBySide = !diff.sideBySide">
          {{ diff.sideBySide ? '切换为内联视图' : '切换为并排视图' }}
        </button>
      </div>
    </template>
    <div class="diff-body">
      <div v-if="diff.loading" class="diff-state">正在加载差异…</div>
      <div v-else-if="diff.error" class="diff-state error">{{ diff.error }}</div>
      <div v-else-if="diff.isBinary" class="diff-state">二进制文件，无法显示文本差异</div>
      <DiffView
        v-else
        :original="diff.original"
        :modified="diff.modified"
        :language="diff.language"
        :side-by-side="diff.sideBySide"
      />
    </div>
  </el-dialog>
</template>

<style scoped>
.diff-header {
  display: flex;
  align-items: center;
  gap: 12px;
  padding-right: 30px;
  min-width: 0;
}
.diff-title {
  font-size: 13.5px;
  font-weight: 600;
  color: var(--text);
  min-width: 0;
}
.diff-note {
  font-size: 11.5px;
  color: var(--yellow);
  white-space: nowrap;
}
.diff-toggle {
  margin-left: auto;
  border: 1px solid var(--border-strong);
  background: var(--bg-panel-2);
  color: var(--text-dim);
  border-radius: 5px;
  padding: 3px 10px;
  font-size: 11.5px;
  cursor: pointer;
  white-space: nowrap;
  flex-shrink: 0;
}
.diff-toggle:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.diff-body {
  height: 72vh;
  min-height: 320px;
  border: 1px solid var(--border);
  border-radius: 6px;
  overflow: hidden;
  background: var(--bg-editor);
}
.diff-state {
  height: 100%;
  display: flex;
  align-items: center;
  justify-content: center;
  color: var(--text-muted);
  font-size: 12.5px;
  padding: 20px;
  text-align: center;
}
.diff-state.error {
  color: var(--red-text);
}
</style>

<style>
.diff-dialog .el-dialog__body {
  padding: 12px 14px 14px;
}
.diff-dialog .el-dialog__header {
  padding: 12px 16px;
  margin-right: 0;
  border-bottom: 1px solid var(--border-subtle);
}
.diff-dialog .el-dialog__headerbtn {
  top: 10px;
}
</style>
