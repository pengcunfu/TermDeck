<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ensureMonacoTheme, monaco } from '@/utils/monaco'
import { useLayoutStore } from '@/stores/layout'

const props = defineProps<{
  modelValue: string
  language: string
  eol: string
  readOnly: boolean
}>()
const emit = defineEmits<{ (e: 'update:modelValue', value: string): void }>()
const layout = useLayoutStore()

const container = ref<HTMLDivElement>()
let editor: monaco.editor.IStandaloneCodeEditor | null = null
let model: monaco.editor.ITextModel | null = null
let internalChange = false
let resizeObserver: ResizeObserver | null = null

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
