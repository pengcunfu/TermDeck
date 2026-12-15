<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { ensureMonacoTheme, monaco } from '@/utils/monaco'
import { useLayoutStore } from '@/stores/layout'

const props = defineProps<{
  original: string
  modified: string
  language: string
  sideBySide: boolean
}>()

const layout = useLayoutStore()
const container = ref<HTMLDivElement>()
let diffEditor: monaco.editor.IStandaloneDiffEditor | null = null
let originalModel: monaco.editor.ITextModel | null = null
let modifiedModel: monaco.editor.ITextModel | null = null
let resizeObserver: ResizeObserver | null = null

function setModels() {
  if (!diffEditor) return
  const oldOriginal = originalModel
  const oldModified = modifiedModel
  originalModel = monaco.editor.createModel(props.original, props.language || 'plaintext')
  modifiedModel = monaco.editor.createModel(props.modified, props.language || 'plaintext')
  diffEditor.setModel({ original: originalModel, modified: modifiedModel })
  oldOriginal?.dispose()
  oldModified?.dispose()
}

onMounted(() => {
  if (!container.value) return
  ensureMonacoTheme()
  diffEditor = monaco.editor.createDiffEditor(container.value, {
    theme: layout.theme === 'light' ? 'termdeck-light' : 'termdeck-dark',
    automaticLayout: false,
    readOnly: true,
    originalEditable: false,
    renderSideBySide: props.sideBySide,
    fontSize: 13,
    lineHeight: 20,
    fontFamily: "'Cascadia Mono', 'JetBrains Mono', Consolas, 'Courier New', monospace",
    minimap: { enabled: false },
    scrollBeyondLastLine: false,
    scrollbar: { verticalScrollbarSize: 10, horizontalScrollbarSize: 10, useShadows: false },
    renderOverviewRuler: false,
    diffWordWrap: 'off',
  })
  setModels()
  resizeObserver = new ResizeObserver(() => diffEditor?.layout())
  resizeObserver.observe(container.value)
})

watch(
  () => [props.original, props.modified, props.language],
  () => {
    if (!diffEditor) return
    if (originalModel && modifiedModel) {
      const same =
        originalModel.getValue() === props.original && modifiedModel.getValue() === props.modified
      if (same) {
        monaco.editor.setModelLanguage(originalModel, props.language || 'plaintext')
        monaco.editor.setModelLanguage(modifiedModel, props.language || 'plaintext')
        return
      }
    }
    setModels()
  },
)

watch(
  () => layout.theme,
  (theme) => {
    monaco.editor.setTheme(theme === 'light' ? 'termdeck-light' : 'termdeck-dark')
  },
)

watch(
  () => props.sideBySide,
  (sideBySide) => {
    diffEditor?.updateOptions({ renderSideBySide: sideBySide })
  },
)

onBeforeUnmount(() => {
  resizeObserver?.disconnect()
  resizeObserver = null
  diffEditor?.dispose()
  diffEditor = null
  originalModel?.dispose()
  modifiedModel?.dispose()
  originalModel = null
  modifiedModel = null
})
</script>

<template>
  <div ref="container" class="diff-editor"></div>
</template>

<style scoped>
.diff-editor {
  width: 100%;
  height: 100%;
  min-height: 0;
  background: var(--bg-editor);
}
</style>
