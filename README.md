# TermDeck（燧岚工作台）

Windows 上的多终端 / 多工作空间管理工具：把多个项目的 ConPTY 终端、文件浏览与预览编辑、Git 日常操作收进同一个轻量桌面窗口。特别适合同时开多个项目的 Claude Code——应用只管理终端，不干预 Claude 本身。

## 功能特性

### 多工作空间 + 终端

- **工作空间**：把任意项目文件夹登记为工作空间（颜色头像、重命名、排序、移除不删文件），左侧竖条一键切换
- **真实终端**：Windows ConPTY 驱动，支持 PowerShell 7 / Windows PowerShell / cmd / Git Bash，多标签、左右/上下分屏、拖拽调整比例
- **独立命令历史**：每个终端窗格拥有自己的命令历史（PowerShell / Git Bash 落盘保存），上箭头取回本终端上一条命令，不与其他终端串用；重启应用后恢复原窗格仍可继续使用
- **一键 Claude**：工具栏「Claude」按钮直接在工作空间根目录拉起 `claude`；每个工作空间可配置默认 shell 与启动命令
- **Claude 会话续接**：不自行指定会话 id，由 hooks 上报 Claude 生成的真实 session id，应用重启 / 异常退出后自动用 `--resume <id>` 接回原会话（包括用户手动输入 `claude` 启动的会话）；旧会话无 id 时退化为 `--continue`
- **Claude 状态提醒**：TermDeck 通过 Claude 用户设置中的 hooks 感知任意终端里的 Claude Code，窗格、标签与工作空间栏实时显示「运行中 / 需要确认 / 已完成」；窗口不在前台或终端不可见时，还会闪烁任务栏、播放提示音并弹出通知
- **VS Code 会话管理**：侧栏「会话」页签读取 `~/.claude/projects` 中的会话记录，按当前工作空间列出 VS Code / 终端里产生的 Claude Code 会话，支持搜索、一键在 TermDeck 终端继续（`claude --resume`）、复制会话 ID 与删除
- **不丢会话**：切换工作空间 / 标签时终端进程与输出保持运行；关闭终端或退出应用时整棵进程树可靠回收（Job Object）
- **会话恢复**：重启应用后自动恢复上次的工作空间、终端标签、分屏布局与打开的文件

### 文件

- **文件树**：懒加载目录树，自动忽略 `node_modules` / `.git` / `dist` 等重目录，磁盘变更实时刷新
- **预览与编辑**：Monaco 编辑器编辑代码/文本（编码与换行符保真、原子保存、外部修改冲突提示）；Markdown 源码/渲染切换；图片、PDF、音频、视频预览；二进制文件信息
- **快捷操作**：用 VS Code / 默认程序打开、在资源管理器中显示、复制完整路径

### Git

- 状态面板：暂存 / 未暂存 / 未跟踪 / 冲突分组，分支名与领先落后，推送状态（上游分支、待推送 / 待拉取 / 已同步）与获取远端
- 差异对比：Monaco 并排或内联视图（工作区、暂存区、提交历史通用）
- 日常操作：暂存 / 取消暂存 / 放弃修改 / 删除未跟踪 / 提交（Ctrl+Enter）
- 分支与历史：切换、新建分支、最近 100 条提交与单提交差异

### 界面主题

VS Code 风格：深色（Dark+）与浅色（Light+）两套主题，标题栏右上角太阳/月亮按钮一键切换，选择随会话记忆；终端、Monaco 编辑器、差异视图、文件树、Git 面板配色同步切换。

### 快捷键

| 快捷键 | 功能 |
|--------|------|
| `Ctrl+T` | 新建终端标签 |
| `Ctrl+W` | 关闭当前终端标签 |
| `Ctrl+Shift+5` | 左右分屏 |
| `Ctrl+Shift+'` | 上下分屏 |
| `Ctrl+B` | 折叠/展开侧栏 |
| `Ctrl+Shift+G` | 打开 Git 面板 |
| `Ctrl+S` | 保存当前文件 |
| `Ctrl+Shift+C` / `Ctrl+V`（或 `Ctrl+Shift+V`） | 终端复制 / 粘贴（Claude Code 中可粘贴剪贴板图片） |

## 系统要求

- Windows 10 1809+ / Windows 11（x64）
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- WebView2 Runtime（Windows 11 通常已内置）
- Git（Git 面板需要，已在 PATH 中）

用户数据保存在 `文档\FNSoftware\TermDeck\`（可用环境变量 `TERMDECK_DATA_DIR` 覆盖）。

## 从源码构建

```bash
make webui     # 构建 Vue 单页（首次自动 npm install）
make build     # Release 构建整个解决方案
make run       # Debug 构建并启动
make test      # xunit 单元测试（含 ConPTY 集成测试）
make publish   # 单文件发布 -> publish/win-x64/TermDeck.exe
make package   # 便携 zip + NSIS 安装程序 -> publish/release/
make upgrade   # 递增补丁版本、发布并原地升级生产安装（默认 D:/App/Tools/TermDeck/TermDeck.exe）
make bump-version # 仅递增版本号并同步 VERSION / csproj / CHANGELOG
make verify    # 校验 VERSION / csproj / CHANGELOG 一致
```

开发前端时可在 `webui/` 运行 `npm run dev`，再以环境变量 `TERMDECK_WEBUI_URL=http://localhost:5173` 启动宿主直接加载 dev server；`TERMDECK_WEBUI_DEVTOOLS=1` 打开 DevTools。

## 下载安装

最新正式版发布在 [GitHub Releases](https://github.com/pengcunfu/TermDeck/releases/latest)：

- `TermDeck-<ver>-win-x64-setup.exe`：NSIS 安装程序（按用户安装到 `%LOCALAPPDATA%\Programs\TermDeck`，无需管理员权限）
- `TermDeck-<ver>-win-x64.zip`：便携版（解压即用）
- 对应的 `.sha256` 校验文件

## 安装与发布

`make package` 在 `publish/release/` 生成本地发布产物（NSIS 安装程序、便携版 zip 与 `.sha256`）。NSIS 3.x 需安装在本机（默认探测 `D:\App\Package\NSIS3.11`，也可通过 `-NsisDir` 或环境变量 `NSIS_DIR` 指定）。

正式发版：同步 `VERSION`、`TermDeck/TermDeck.csproj` 与 `CHANGELOG.md` 并提交后执行 `make release`，脚本校验版本后创建 `v<ver>` 标签并推送，由 GitHub Actions（`.github/workflows/release.yml`）自动构建并发布 GitHub Release。

## 架构

`.NET 10 + WPF 薄宿主 + WebView2`：WPF 只负责窗口与托盘级事务，界面是嵌入 exe 的 Vue 3 + TypeScript + Pinia + Element Plus 单页应用（xterm.js 终端、Monaco 编辑器），进程内通过 WebMessage JSON-RPC 调用 `TermDeck.Core` 服务层，无本地 HTTP 服务。

```
TermDeck/        WPF 宿主（无边框窗口、WebView2、JSON-RPC bridge、本地媒体文件服务）
TermDeck.Core/   服务层（ConPTY 终端、工作空间、文件服务与监听、Git CLI 封装、会话存储）
TermDeck.Tests/  xunit 单元测试（Git 解析器、路径安全、编码检测、ConPTY 集成）
webui/           Vue 3 + Vite + TS 单页（构建产物嵌入 exe）
scripts/         构建、发布与版本校验脚本
```

## License

Apache-2.0
