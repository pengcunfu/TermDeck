import theme from './seti-icon-theme.json'
import languageMap from './seti-language-map.json'

interface IconDefinition {
  fontCharacter: string
  fontColor?: string
}

interface ThemeVariant {
  fileExtensions?: Record<string, string>
  fileNames?: Record<string, string>
  languageIds?: Record<string, string>
}

const iconDefinitions = theme.iconDefinitions as unknown as Record<string, IconDefinition>
const darkTheme = theme as unknown as ThemeVariant
const lightTheme = theme.light as unknown as ThemeVariant
const languageByExt = languageMap.extensions as Record<string, string>
const languageByName = languageMap.filenames as Record<string, string>

export interface FileIcon {
  char: string
  color: string
}

const DEFAULT_COLOR_DARK = '#d4d7d6'
const DEFAULT_COLOR_LIGHT = '#bfc2c1'

const iconCache = new Map<string, FileIcon>()

function parseFontCharacter(seq: string): string {
  const code = parseInt(seq.replace(/\\/g, ''), 16)
  return Number.isFinite(code) ? String.fromCodePoint(code) : ''
}

function definitionToIcon(id: string | undefined, light: boolean): FileIcon {
  const def = id ? iconDefinitions[id] : undefined
  if (!def) {
    return {
      char: parseFontCharacter('\\E023'),
      color: light ? DEFAULT_COLOR_LIGHT : DEFAULT_COLOR_DARK,
    }
  }
  return {
    char: parseFontCharacter(def.fontCharacter),
    color: def.fontColor || (light ? DEFAULT_COLOR_LIGHT : DEFAULT_COLOR_DARK),
  }
}

// 对应 VS Code 内置语言贡献（extensions/*/package.json 的 contributes.languages）里的扩展名与文件名
function detectLanguageId(fileName: string): string | undefined {
  const name = fileName.toLowerCase()
  const byName = languageByName[name]
  if (byName) return byName

  let dot = name.indexOf('.')
  while (dot >= 0) {
    const ext = name.slice(dot + 1)
    if (ext) {
      const id = languageByExt[ext]
      if (id) return id
    }
    dot = name.indexOf('.', dot + 1)
  }
  return undefined
}

/** 根据文件名推断 Monaco 语言标识，无法识别时返回 plaintext */
export function detectLanguage(fileName: string): string {
  return detectLanguageId(fileName) ?? 'plaintext'
}

function findIconId(fileName: string, variant: ThemeVariant): string | undefined {
  const name = fileName.toLowerCase()
  const byName = variant.fileNames?.[name]
  if (byName) return byName

  const extensions = variant.fileExtensions
  if (extensions) {
    // 与 VS Code 图标主题一致：从最长后缀开始匹配，支持 spec.ts / css.map 这类多段扩展名
    let dot = name.indexOf('.')
    while (dot >= 0) {
      const ext = name.slice(dot + 1)
      if (ext) {
        const id = extensions[ext]
        if (id) return id
      }
      dot = name.indexOf('.', dot + 1)
    }
  }

  // 普通语言文件（main.ts、package.json 等）由 Seti 的 languageIds 映射决定图标
  const languageId = detectLanguageId(fileName)
  if (languageId) {
    const id = variant.languageIds?.[languageId]
    if (id) return id
  }
  return undefined
}

function resolveDefinitionId(fileName: string, light: boolean): string | undefined {
  if (!light) return findIconId(fileName, darkTheme)

  const lightId = findIconId(fileName, lightTheme)
  if (lightId) return lightId

  // 浅色主题只覆盖部分映射，未覆盖的条目回退深色映射，并优先换用对应的 _light 定义
  const darkId = findIconId(fileName, darkTheme)
  if (!darkId) return undefined
  const suffixed = `${darkId}_light`
  return iconDefinitions[suffixed] ? suffixed : darkId
}

/** 根据文件名解析 VS Code Seti 文件图标（字体字符与颜色） */
export function resolveFileIcon(fileName: string, light: boolean): FileIcon {
  const key = `${light ? 'l' : 'd'}:${fileName.toLowerCase()}`
  const cached = iconCache.get(key)
  if (cached) return cached

  const icon = definitionToIcon(resolveDefinitionId(fileName, light), light)
  iconCache.set(key, icon)
  return icon
}
