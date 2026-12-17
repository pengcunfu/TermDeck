<script setup lang="ts">
import { computed } from 'vue'
import type { GitCommit } from '@/bridge/contracts'
import { formatRelativeTime } from '@/utils/format'

const props = defineProps<{
  commits: GitCommit[]
  unpushed: string[]
  localBranches?: string[]
  loading?: boolean
  loadingMore?: boolean
  hasMore?: boolean
  emptyText?: string
}>()

const emit = defineEmits<{
  (e: 'select', sha: string): void
  (e: 'contextmenu', payload: { event: MouseEvent; commit: GitCommit }): void
  (e: 'load-more'): void
}>()

const ROW_HEIGHT = 46
const LANE_WIDTH = 14
const COLORS = ['#c586c0', '#4fc1ff', '#4ec9b0', '#dcdcaa', '#ce9178', '#9cdcfe', '#f48771']

interface RefBadge {
  label: string
  kind: 'head' | 'local' | 'remote' | 'tag'
}

interface GraphRow {
  commit: GitCommit
  width: number
  segments: { d: string; color: string }[]
  dots: { cx: number; cy: number; color: string }[]
  refs: RefBadge[]
}

const unpushedSet = computed(() => new Set(props.unpushed))
const localSet = computed(() => new Set(props.localBranches ?? []))

function parseRefs(rawRefs: string[]): RefBadge[] {
  const badges: RefBadge[] = []
  for (const raw of rawRefs) {
    let text = raw.trim()
    if (!text) continue
    if (text.startsWith('HEAD -> ')) {
      badges.push({ label: 'HEAD', kind: 'head' })
      text = text.slice('HEAD -> '.length).trim()
      if (text) badges.push({ label: text, kind: 'local' })
      continue
    }
    if (text === 'HEAD') {
      badges.push({ label: 'HEAD', kind: 'head' })
      continue
    }
    if (text.startsWith('tag: ')) {
      badges.push({ label: text.slice('tag: '.length), kind: 'tag' })
      continue
    }
    if (text.includes(' -> ')) text = text.split(' -> ').pop()!.trim()
    const kind = localSet.value.has(text) ? 'local' : text.includes('/') ? 'remote' : 'local'
    badges.push({ label: text, kind })
  }
  return badges
}

const rows = computed<GraphRow[]>(() => {
  const lanes: string[] = []
  const result: Omit<GraphRow, 'width'>[] = []
  let maxLanes = 1

  for (const commit of props.commits) {
    const before = [...lanes]
    let lane = before.indexOf(commit.sha)
    if (lane < 0) {
      lane = before.indexOf('')
      if (lane < 0) {
        lane = before.length
        before.push('')
      }
    }
    lanes[lane] = ''
    const parents = commit.parents ?? []
    const parentLanes: number[] = []
    parents.forEach((parent, index) => {
      let target = lanes.indexOf(parent)
      if (target < 0) {
        if (index === 0 && lanes[lane] === '') {
          target = lane
        } else {
          target = lanes.indexOf('')
          if (target < 0) {
            target = lanes.length
            lanes.push('')
          }
        }
        lanes[target] = parent
      }
      parentLanes.push(target)
    })

    const after = [...lanes]
    while (after.length > 0 && after[after.length - 1] === '') after.pop()
    maxLanes = Math.max(maxLanes, before.length, after.length, lane + 1)

    const xOf = (l: number) => l * LANE_WIDTH + LANE_WIDTH / 2
    const colorOf = (l: number) => COLORS[l % COLORS.length]
    const segments: { d: string; color: string }[] = []
    const seen = new Set<number>()

    for (let k = 0; k < before.length; k++) {
      if (k === lane || !before[k]) continue
      if (after[k] === before[k]) {
        segments.push({ d: `M ${xOf(k)} 0 L ${xOf(k)} ${ROW_HEIGHT}`, color: colorOf(k) })
        seen.add(k)
      }
    }

    const cx = xOf(lane)
    const cy = ROW_HEIGHT / 2
    if (before[lane] === commit.sha) {
      segments.push({ d: `M ${cx} 0 L ${cx} ${cy}`, color: colorOf(lane) })
    }
    for (const target of parentLanes) {
      const tx = xOf(target)
      const color = colorOf(target)
      if (target === lane) {
        segments.push({ d: `M ${cx} ${cy} L ${cx} ${ROW_HEIGHT}`, color })
      } else {
        segments.push({ d: `M ${cx} ${cy} C ${cx} ${ROW_HEIGHT}, ${tx} ${cy}, ${tx} ${ROW_HEIGHT}`, color })
        seen.add(target)
      }
    }

    result.push({
      commit,
      segments,
      dots: [{ cx, cy, color: colorOf(lane) }],
      refs: parseRefs(commit.refs ?? []),
    })
  }

  const width = Math.max(1, maxLanes) * LANE_WIDTH + 6
  return result.map((row) => ({ ...row, width }))
})
</script>

<template>
  <div class="git-graph">
    <div v-if="loading" class="empty-hint">正在加载提交历史…</div>
    <div v-else-if="commits.length === 0" class="empty-hint">{{ emptyText || '暂无提交记录' }}</div>
    <div
      v-for="row in rows"
      :key="row.commit.sha"
      class="graph-row"
      :class="{ unpushed: unpushedSet.has(row.commit.sha) }"
      :title="row.commit.body ? `${row.commit.subject}\n\n${row.commit.body}` : row.commit.subject"
      @click="emit('select', row.commit.sha)"
      @contextmenu.prevent.stop="emit('contextmenu', { event: $event, commit: row.commit })"
    >
      <svg class="graph-svg" :width="row.width" :height="ROW_HEIGHT">
        <path
          v-for="(seg, index) in row.segments"
          :key="'s' + index"
          :d="seg.d"
          :stroke="seg.color"
          stroke-width="1.6"
          fill="none"
        />
        <circle
          v-for="(dot, index) in row.dots"
          :key="'d' + index"
          :cx="dot.cx"
          :cy="dot.cy"
          r="3.5"
          :fill="dot.color"
        />
      </svg>
      <div class="graph-content">
        <div class="graph-subject">
          <span
            v-for="ref in row.refs"
            :key="ref.label"
            class="ref-badge"
            :class="'ref-' + ref.kind"
            :title="ref.label"
          >{{ ref.label }}</span>
          <span class="subject-text ellipsis" :title="row.commit.subject">{{ row.commit.subject }}</span>
          <span v-if="unpushedSet.has(row.commit.sha)" class="log-unpushed" title="尚未推送到远端">↑</span>
        </div>
        <div class="graph-meta">
          <span class="log-sha">{{ row.commit.sha.slice(0, 7) }}</span>
          <span class="ellipsis">{{ row.commit.author }}</span>
          <span class="log-time">{{ formatRelativeTime(row.commit.date) }}</span>
        </div>
      </div>
    </div>
    <button v-if="hasMore && commits.length > 0" class="load-more" :disabled="loadingMore" @click="emit('load-more')">
      <i class="codicon" :class="loadingMore ? 'codicon-loading codicon-mod-spinning' : 'codicon-chevron-down'"></i>
      <span>{{ loadingMore ? '正在加载…' : '加载更多提交' }}</span>
    </button>
    <div v-else-if="commits.length > 0" class="graph-end">已加载全部提交</div>
  </div>
</template>

<style scoped>
.git-graph {
  display: flex;
  flex-direction: column;
}
.empty-hint {
  padding: 16px 10px;
  text-align: center;
  color: var(--text-muted);
  font-size: 12px;
}
.graph-row {
  display: flex;
  align-items: stretch;
  height: 46px;
  padding-right: 8px;
  border-bottom: 1px solid var(--border-subtle);
  cursor: pointer;
}
.graph-row:hover {
  background: var(--bg-hover);
}
.graph-row.unpushed {
  background: var(--warn-bg);
}
.graph-row.unpushed:hover {
  filter: brightness(1.15);
}
.graph-svg {
  flex-shrink: 0;
  margin-left: 4px;
  display: block;
}
.graph-content {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  justify-content: center;
  padding-left: 4px;
}
.graph-subject {
  display: flex;
  align-items: center;
  gap: 5px;
  min-width: 0;
  margin-bottom: 2px;
}
.ref-badge {
  flex-shrink: 0;
  max-width: 96px;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
  padding: 0 5px;
  line-height: 16px;
  border-radius: 8px;
  font-size: 10px;
  font-weight: 600;
  border: 1px solid transparent;
}
.ref-head {
  background: var(--accent);
  color: var(--on-accent);
}
.ref-local {
  background: var(--bg-panel-2);
  border-color: var(--purple);
  color: var(--purple);
}
.ref-remote {
  background: var(--bg-panel-2);
  border-color: var(--cyan);
  color: var(--cyan);
}
.ref-tag {
  background: var(--bg-panel-2);
  border-color: var(--yellow);
  color: var(--yellow);
}
.subject-text {
  flex: 1;
  min-width: 0;
  color: var(--text);
  font-size: 12.5px;
}
.log-unpushed {
  flex-shrink: 0;
  width: 16px;
  height: 16px;
  border-radius: 50%;
  background: var(--yellow);
  color: var(--bg-sidebar);
  font-size: 10px;
  font-weight: 700;
  line-height: 16px;
  text-align: center;
}
.graph-meta {
  display: flex;
  align-items: center;
  gap: 8px;
  font-size: 11px;
  color: var(--text-muted);
}
.log-sha {
  font-family: var(--font-mono);
  color: var(--accent-hover);
}
.log-time {
  margin-left: auto;
  white-space: nowrap;
}
.load-more {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 6px;
  height: 32px;
  margin: 6px 8px 2px;
  border: 1px solid var(--border-subtle);
  border-radius: 6px;
  background: transparent;
  color: var(--accent-hover);
  font-size: 12px;
  cursor: pointer;
}
.load-more:hover:not(:disabled) {
  background: var(--bg-hover);
}
.load-more:disabled {
  color: var(--text-muted);
  cursor: default;
}
.graph-end {
  padding: 10px 8px 4px;
  text-align: center;
  color: var(--text-muted);
  font-size: 11px;
}
.codicon-mod-spinning {
  animation: spin 1s linear infinite;
}
@keyframes spin {
  from {
    transform: rotate(0deg);
  }
  to {
    transform: rotate(360deg);
  }
}
</style>
