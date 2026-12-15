<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { rpc } from '@/bridge/rpc'
import { useMakefilesStore } from '@/stores/makefiles'
import { useTerminalsStore } from '@/stores/terminals'
import type { MakefileTargetInfo } from '@/bridge/contracts'

const props = defineProps<{ workspaceId: string }>()
const store = useMakefilesStore()
const terminals = useTerminalsStore()
const query = ref('')

const state = computed(() => store.byWorkspace[props.workspaceId])
const targets = computed(() => state.value?.targets ?? [])

const filteredTargets = computed(() => {
  const q = query.value.trim().toLowerCase()
  if (!q) return targets.value
  return targets.value.filter(
    (t) => t.name.toLowerCase().includes(q) || (t.description ?? '').toLowerCase().includes(q),
  )
})

function refresh() {
  void store.refresh(props.workspaceId, !!state.value?.loaded)
}

function run(target: MakefileTargetInfo) {
  terminals.createTab(props.workspaceId, {
    command: `make ${target.name}`,
    title: `Make · ${target.name}`,
  })
  terminals.setFocusedPane(props.workspaceId, terminals.firstLeafId(props.workspaceId))
}

watch(
  () => props.workspaceId,
  () => {
    query.value = ''
    void store.refresh(props.workspaceId, !!state.value?.loaded)
  },
  { immediate: true },
)

// 根目录文件变化时（编辑 / 新增 / 删除 Makefile）静默重新识别
let offFilesChanged: (() => void) | null = null

onMounted(() => {
  offFilesChanged = rpc.on('files.changed', (event) => {
    if (event.workspaceId !== props.workspaceId) return
    if (!event.full && !event.dirs.includes('')) return
    void store.refresh(props.workspaceId, true)
  })
})

onBeforeUnmount(() => {
  offFilesChanged?.()
  offFilesChanged = null
})
</script>

<template>
  <div class="make-panel">
    <div class="make-header">
      <span class="make-title">{{ state?.file || 'Makefile' }}</span>
      <span class="total-badge">{{ targets.length }}</span>
      <span class="spacer"></span>
      <button class="icon-btn" title="重新识别 Makefile" @click="refresh">
        <svg width="13" height="13" viewBox="0 0 14 14">
          <path d="M12 7a5 5 0 1 1-1.5-3.5M12 2.5v2.6H9.4" fill="none" stroke="currentColor" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round" />
        </svg>
      </button>
    </div>

    <div v-if="state?.exists" class="search-wrap">
      <input
        v-model="query"
        class="search-input"
        type="text"
        placeholder="搜索目标或说明"
        spellcheck="false"
      />
      <button v-if="query" class="clear-btn" title="清空搜索" @click="query = ''">×</button>
    </div>

    <div v-if="state?.error" class="make-error">{{ state.error }}</div>

    <div v-if="state?.exists && targets.length > 0" class="make-hint">
      双击目标在终端中执行 <code>make &lt;目标&gt;</code>
    </div>

    <div class="make-body">
      <div v-if="!state?.loaded && state?.loading" class="empty-hint">正在识别 Makefile…</div>
      <div v-else-if="!state?.loaded && !state?.error" class="empty-hint">等待 Makefile 识别…</div>
      <div v-else-if="!state?.exists" class="make-empty">
        <div class="empty-title">当前工作空间根目录没有 Makefile</div>
        <div class="empty-tip">在根目录放置 Makefile、makefile 或 GNUmakefile 后，命令会自动显示在这里。</div>
      </div>
      <div v-else-if="targets.length === 0" class="make-empty">
        <div class="empty-title">没有识别到可执行目标</div>
        <div class="empty-tip">请检查 {{ state.file || 'Makefile' }} 中是否定义了目标。</div>
      </div>
      <div v-else-if="filteredTargets.length === 0" class="make-empty">
        <div class="empty-title">没有匹配的目标</div>
        <div class="empty-tip">换个关键词，或清空搜索后再看看。</div>
      </div>

      <div
        v-for="target in filteredTargets"
        :key="target.name"
        class="make-row"
        :title="`双击执行 make ${target.name}`"
        @dblclick="run(target)"
      >
        <div class="make-row-main">
          <span class="make-name">{{ target.name }}</span>
          <span v-if="target.isDefault" class="default-tag">默认</span>
          <span class="spacer"></span>
          <button class="run-btn" :title="`在终端中运行 make ${target.name}`" @click.stop="run(target)">
            <svg width="10" height="10" viewBox="0 0 12 12">
              <path d="M3 2l7 4-7 4V2z" fill="currentColor" />
            </svg>
            运行
          </button>
        </div>
        <div v-if="target.description" class="make-desc" :title="target.description">
          {{ target.description }}
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
.make-panel {
  display: flex;
  flex-direction: column;
  height: 100%;
  min-height: 0;
  background: var(--bg-sidebar);
}
.make-header {
  height: 32px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  gap: 6px;
  padding: 0 6px 0 10px;
  border-bottom: 1px solid var(--border-subtle);
}
.make-title {
  font-size: 12px;
  font-weight: 600;
  color: var(--text-dim);
  letter-spacing: 0.3px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.total-badge {
  background: var(--bg-panel-2);
  color: var(--text-muted);
  border-radius: 8px;
  font-size: 10.5px;
  padding: 0 6px;
  line-height: 15px;
}
.spacer {
  flex: 1;
}
.search-wrap {
  position: relative;
  padding: 8px 8px 4px;
  flex-shrink: 0;
}
.search-input {
  width: 100%;
  height: 28px;
  background: var(--bg-input);
  border: 1px solid var(--border-strong);
  border-radius: 6px;
  color: var(--text);
  font-size: 12px;
  padding: 0 24px 0 9px;
  outline: none;
}
.search-input:focus {
  border-color: var(--focus);
}
.search-input::placeholder {
  color: var(--text-muted);
}
.clear-btn {
  position: absolute;
  right: 14px;
  top: 22px;
  transform: translateY(-50%);
  width: 18px;
  height: 18px;
  border: none;
  border-radius: 4px;
  background: transparent;
  color: var(--text-muted);
  cursor: pointer;
  font-size: 14px;
  line-height: 1;
  padding: 0;
}
.clear-btn:hover {
  background: var(--bg-hover);
  color: var(--text);
}
.make-hint {
  flex-shrink: 0;
  padding: 2px 10px 6px;
  font-size: 11px;
  color: var(--text-muted);
}
.make-hint code {
  font-family: var(--font-mono);
  font-size: 10.5px;
  color: var(--text-dim);
}
.make-error {
  margin: 0 8px 6px;
  padding: 6px 8px;
  border-radius: 6px;
  background: var(--danger-soft);
  color: var(--red-text);
  font-size: 11.5px;
  word-break: break-all;
}
.make-body {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding: 0 8px 10px;
  display: flex;
  flex-direction: column;
  gap: 6px;
}
.make-empty {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 6px;
  padding: 28px 12px;
  text-align: center;
}
.empty-title {
  font-size: 12.5px;
  color: var(--text-dim);
  font-weight: 500;
}
.empty-tip {
  font-size: 11.5px;
  color: var(--text-muted);
  line-height: 1.6;
}
.make-row {
  border: 1px solid var(--border-subtle);
  border-radius: 8px;
  background: var(--bg-panel-2);
  padding: 7px 9px;
  cursor: pointer;
  user-select: none;
  transition: border-color 0.12s, background 0.12s;
}
.make-row:hover {
  border-color: var(--border-strong);
  background: var(--bg-hover);
}
.make-row-main {
  display: flex;
  align-items: center;
  gap: 6px;
  min-width: 0;
}
.make-name {
  font-family: var(--font-mono);
  font-size: 12.5px;
  font-weight: 500;
  color: var(--text);
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}
.default-tag {
  flex-shrink: 0;
  border-radius: 4px;
  padding: 0 5px;
  line-height: 15px;
  font-size: 10px;
  color: var(--accent-hover);
  background: var(--accent-soft);
  border: 1px solid var(--accent-border);
}
.run-btn {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  height: 22px;
  padding: 0 7px;
  border: 1px solid var(--accent-border);
  border-radius: 5px;
  background: var(--accent-soft);
  color: var(--accent-hover);
  font-size: 11.5px;
  font-weight: 500;
  cursor: pointer;
  flex-shrink: 0;
}
.run-btn:hover {
  background: var(--accent);
  color: var(--on-accent);
}
.make-desc {
  margin-top: 4px;
  font-size: 11.5px;
  color: var(--text-muted);
  line-height: 1.45;
  display: -webkit-box;
  -webkit-line-clamp: 2;
  -webkit-box-orient: vertical;
  overflow: hidden;
  word-break: break-word;
}
</style>
