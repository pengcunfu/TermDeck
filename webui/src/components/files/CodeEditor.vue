<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ensureMonacoTheme, monaco } from '@/utils/monaco'
import { useLayoutStore } from '@/stores/layout'
import type { GitHunk } from '@/bridge/contracts'

const props = defineProps<{
  modelValue: string
  language: string
  eol: string
  readOnly: boolean
  hunks?: GitHunk[]
  allAdded?: boolean
  blameText?: string
  blameLine?: number
  revealLine?: number
}>()
const emit = defineEmits<{
  (e: 'update:modelValue', value: string): void
  (e: 'cursor-line', line: number): void
}>()
const layout = useLayoutStore()

const container = ref<HTMLDivElement>()
let editor: monaco.editor.IStandaloneCodeEditor | null = null
let model: monaco.editor.ITextModel | null = null
let internalChange = false
let resizeObserver: ResizeObserver | null = null
let gitDecorationCollection: monaco.editor.IEditorDecorationsCollection | null = null
let blameDecorationCollection: monaco.editor.IEditorDecorationsCollection | null = null

function buildGitDecorations(): monaco.editor.IModelDeltaDecoration[] {
  if (!editor) return []
  const currentModel = editor.getModel()
  if (!currentModel) return []
  const maxLine = currentModel.getLineCount()
  const decorations: monaco.editor.IModelDeltaDecoration[] = []
  if (props.allAdded) {
    for (let line = 1; line <= maxLine; line++) {
      decorations.push({
        range: new monaco.Range(line, 1, line, 1),
        options: { isWholeLine: true, className: 'git-line-added', linesDecorationsClassName: 'git-gutter-added' },
      })
    }
    return decorations
  }
  for (const hunk of props.hunks ?? []) {
    const hasDel = hunk.lines.some((line) => line.kind === 'del')
    const adds = hunk.lines.filter((line) => line.kind === 'add' && line.newLine)
    if (adds.length === 0 && hasDel) {
      const anchor = Math.max(1, Math.min(maxLine, hunk.newStart || 1))
      decorations.push({
        range: new monaco.Range(anchor, 1, anchor, 1),
        options: { isWholeLine: true, className: 'git-line-deleted', linesDecorationsClassName: 'git-gutter-deleted' },
      })
      continue
    }
    for (const line of adds) {
      const lineNumber = Math.max(1, Math.min(maxLine, line.newLine!))
      decorations.push({
        range: new monaco.Range(lineNumber, 1, lineNumber, 1),
        options: {
          isWholeLine: true,
          className: hasDel ? 'git-line-modified' : 'git-line-added',
          linesDecorationsClassName: hasDel ? 'git-gutter-modified' : 'git-gutter-added',
        },
      })
    }
  }
  return decorations
}

function refreshGitDecorations() {
  if (!gitDecorationCollection) return
  gitDecorationCollection.set(buildGitDecorations())
}

function refreshBlameDecoration() {
  if (!blameDecorationCollection || !editor) return
  const position = editor.getPosition()
  const currentModel = editor.getModel()
  const text = props.blameText ?? ''
  if (!text || !position || !currentModel || position.lineNumber !== props.blameLine) {
    blameDecorationCollection.clear()
    return
  }
  const line = Math.min(position.lineNumber, currentModel.getLineCount())
  const column = currentModel.getLineMaxColumn(line)
  blameDecorationCollection.set([
    {
      range: new monaco.Range(line, column, line, column),
      options: {
        after: { content: '  ' + text, inlineClassName: 'git-inline-blame' },
        showIfCollapsed: true,
      },
    },
  ])
}

onMounted(() => {
  if (!container.value) return
  ensureMonacoTheme()
  model = monaco.editor.createModel(props.modelValue, props.language || 'plaintext')
  if (props.eol === 'crlf') {
    model.setEOL(monaco.editor.EndOfLineSequence.CRLF)
  } else {
    model.setEOL(monaco.editor.EndOfLineSequence.LF)
  }
  editor = monaco.editor.create(container.value, {
    model,
    theme: layout.theme === 'light' ? 'termdeck-light' : 'termdeck-dark',
    readOnly: props.readOnly,
    automaticLayout: false,
    minimap: { enabled: false },
    fontSize: 13,
    lineHeight: 20,
    fontFamily: "'Cascadia Mono', 'JetBrains Mono', Consolas, 'Courier New', monospace",
    scrollBeyondLastLine: false,
    smoothScrolling: true,
    tabSize: 4,
    wordWrap: layout.wordWrap ? 'on' : 'off',
    renderWhitespace: 'selection',
    padding: { top: 10, bottom: 10 },
    scrollbar: { verticalScrollbarSize: 10, horizontalScrollbarSize: 10, useShadows: false },
    overviewRulerLanes: 0,
    hideCursorInOverviewRuler: true,
    contextmenu: true,
    fixedOverflowWidgets: true,
  })
  editor.onDidChangeModelContent(() => {
    if (internalChange || !editor) return
    emit('update:modelValue', editor.getValue())
  })
  gitDecorationCollection = editor.createDecorationsCollection(buildGitDecorations())
  blameDecorationCollection = editor.createDecorationsCollection([])
  editor.onDidChangeCursorPosition((event) => {
    emit('cursor-line', event.position.lineNumber)
    refreshBlameDecoration()
  })
  emit('cursor-line', editor.getPosition()?.lineNumber ?? 1)
  resizeObserver = new ResizeObserver(() => editor?.layout())
  resizeObserver.observe(container.value)
})

watch(
  () => props.modelValue,
  (value) => {
    if (!editor || !model) return
    if (editor.getValue() === value) return
    internalChange = true
    try {
      const position = editor.getPosition()
      editor.setValue(value)
      if (position) editor.setPosition(position)
    } finally {
      internalChange = false
    }
    refreshGitDecorations()
    refreshBlameDecoration()
  },
)

watch(
  () => [props.hunks, props.allAdded],
  () => refreshGitDecorations(),
)

watch(
  () => [props.blameText, props.blameLine],
  () => refreshBlameDecoration(),
)

watch(
  () => props.revealLine,
  (line) => {
    if (!editor || !line) return
    const currentModel = editor.getModel()
    if (!currentModel) return
    const target = Math.max(1, Math.min(line, currentModel.getLineCount()))
    editor.revealLineInCenter(target)
    editor.setPosition({ lineNumber: target, column: 1 })
  },
)

watch(
  () => props.language,
  (language) => {
    if (model) monaco.editor.setModelLanguage(model, language || 'plaintext')
  },
)

watch(
  () => layout.theme,
  (theme) => {
    monaco.editor.setTheme(theme === 'light' ? 'termdeck-light' : 'termdeck-dark')
  },
)

watch(
  () => props.readOnly,
  (readOnly) => {
    editor?.updateOptions({ readOnly })
  },
)

watch(
  () => layout.wordWrap,
  (enabled) => {
    editor?.updateOptions({ wordWrap: enabled ? 'on' : 'off' })
  },
)

onBeforeUnmount(() => {
  resizeObserver?.disconnect()
  resizeObserver = null
  gitDecorationCollection?.clear()
  gitDecorationCollection = null
  blameDecorationCollection?.clear()
  blameDecorationCollection = null
  editor?.dispose()
  editor = null
  model?.dispose()
  model = null
})
</script>

<template>
  <div ref="container" class="code-editor"></div>
</template>

<style scoped>
.code-editor {
  width: 100%;
  height: 100%;
  min-height: 0;
  background: var(--bg-editor);
}
</style>

<style>
/* Monaco 装饰类由编辑器动态渲染，使用全局样式 */
.git-line-added {
  background: rgba(46, 160, 67, 0.14);
}
.git-line-modified {
  background: rgba(56, 139, 253, 0.14);
}
.git-line-deleted {
  background: rgba(248, 81, 73, 0.14);
}
.git-gutter-added {
  border-left: 3px solid #3fb950;
}
.git-gutter-modified {
  border-left: 3px solid #388bfd;
}
.git-gutter-deleted {
  border-left: 3px solid #f85149;
}
.git-inline-blame {
  color: var(--text-muted);
  font-style: italic;
  font-size: 11.5px;
  opacity: 0.85;
}
</style>
