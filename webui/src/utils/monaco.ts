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
    rules: [
      { token: 'comment', foreground: '6c768b', fontStyle: 'italic' },
      { token: 'keyword', foreground: 'ff7b72' },
      { token: 'string', foreground: 'a5d6ff' },
      { token: 'number', foreground: '79c0ff' },
      { token: 'type', foreground: 'ffa657' },
    ],
    colors: {
      'editor.background': '#0f1115',
      'editor.foreground': '#d9dee8',
      'editorLineNumber.foreground': '#3f4a5f',
      'editorLineNumber.activeForeground': '#9aa4b8',
      'editor.selectionBackground': '#264f78',
      'editor.inactiveSelectionBackground': '#1f3a57',
      'editor.lineHighlightBackground': '#151b26',
      'editorCursor.foreground': '#4c8dff',
      'editorIndentGuide.background1': '#1f2633',
      'editorIndentGuide.activeBackground1': '#33405a',
      'editorWidget.background': '#171c27',
      'editorWidget.border': '#2a3346',
      'diffEditor.insertedTextBackground': '#3fb95022',
      'diffEditor.removedTextBackground': '#f8514922',
      'diffEditor.insertedLineBackground': '#3fb95015',
      'diffEditor.removedLineBackground': '#f8514915',
    },
  })
}

export { monaco }
