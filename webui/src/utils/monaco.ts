import * as monaco from 'monaco-editor'
import editorWorker from 'monaco-editor/esm/vs/editor/editor.worker?worker'
import jsonWorker from 'monaco-editor/esm/vs/language/json/json.worker?worker'
import cssWorker from 'monaco-editor/esm/vs/language/css/css.worker?worker'
import htmlWorker from 'monaco-editor/esm/vs/language/html/html.worker?worker'
import tsWorker from 'monaco-editor/esm/vs/language/typescript/ts.worker?worker'

;(self as unknown as { MonacoEnvironment: unknown }).MonacoEnvironment = {
  getWorker(_workerId: string, label: string) {
    if (label === 'json') return new jsonWorker()
    if (label === 'css' || label === 'scss' || label === 'less') return new cssWorker()
    if (label === 'html' || label === 'handlebars' || label === 'razor') return new htmlWorker()
    if (label === 'typescript' || label === 'javascript') return new tsWorker()
    return new editorWorker()
  },
}

let themeDefined = false

export function ensureMonacoTheme() {
  if (themeDefined) return
  themeDefined = true
  monaco.editor.defineTheme('termdeck-dark', {
    base: 'vs-dark',
    inherit: true,
    rules: [],
    colors: {
      'editor.background': '#1e1e1e',
      'editor.foreground': '#cccccc',
      'editorLineNumber.foreground': '#5a5a5a',
      'editorLineNumber.activeForeground': '#c6c6c6',
      'editor.selectionBackground': '#264f78',
      'editor.inactiveSelectionBackground': '#3a3d41',
      'editor.lineHighlightBackground': '#2a2d2e',
      'editorCursor.foreground': '#aeafad',
      'editorIndentGuide.background1': '#404040',
      'editorIndentGuide.activeBackground1': '#707070',
      'editorWidget.background': '#252526',
      'editorWidget.border': '#454545',
      'diffEditor.insertedTextBackground': '#9bb95533',
      'diffEditor.removedTextBackground': '#ff000033',
      'diffEditor.insertedLineBackground': '#9bb9551a',
      'diffEditor.removedLineBackground': '#ff00001a',
    },
  })
  monaco.editor.defineTheme('termdeck-light', {
    base: 'vs',
    inherit: true,
    rules: [],
    colors: {
      'editor.background': '#ffffff',
      'editor.foreground': '#1f2328',
      'editorLineNumber.foreground': '#6b7280',
      'editorLineNumber.activeForeground': '#1f2328',
      'editor.selectionBackground': '#b3d7ff',
      'editor.inactiveSelectionBackground': '#dbe4ee',
      'editor.lineHighlightBackground': '#f4f6f8',
      'editorCursor.foreground': '#1f2328',
      'editorIndentGuide.background1': '#d0d4d9',
      'editorIndentGuide.activeBackground1': '#8f969e',
      'editorWidget.background': '#eef0f2',
      'editorWidget.border': '#b9bfc6',
      'diffEditor.insertedTextBackground': '#9bb95533',
      'diffEditor.removedTextBackground': '#ff000033',
      'diffEditor.insertedLineBackground': '#9bb95522',
      'diffEditor.removedLineBackground': '#ff00001a',
    },
  })
}

export function applyMonacoTheme(theme: 'dark' | 'light') {
  ensureMonacoTheme()
  monaco.editor.setTheme(theme === 'light' ? 'termdeck-light' : 'termdeck-dark')
}

export { monaco }
