# Changelog

本文件记录 TermDeck（燧岚终端台）的用户可见变更。格式参考 Keep a Changelog；版本号与根目录 `VERSION`、`TermDeck/TermDeck.csproj` 保持一致（`make verify` 校验）。

## [0.1.0] - 2026-12-15

首个可用版本。

### 新增

- 多工作空间：项目目录登记为工作空间，左侧竖条切换，重命名 / 移除 / 排序
- 终端：基于 Windows ConPTY 的真实终端，多标签 + 左右/上下分屏，可选 PowerShell 7 / Windows PowerShell / cmd / Git Bash，一键启动 Claude Code，会话输出在切换工作空间时保持不断
- 工作空间恢复：启动时恢复上次的工作空间、终端标签、分屏布局与打开的文件（终端重新拉起）
- 文件树：懒加载目录树，自动忽略 node_modules / .git / dist 等重目录，文件变更实时刷新
- 文件预览与编辑：Monaco 编辑器（代码/文本，编码与换行符保真保存、外部修改冲突提示）、Markdown 源码与渲染切换、图片 / PDF / 音频 / 视频预览、二进制文件信息；一键 VS Code / 资源管理器 / 默认程序打开、复制完整路径
- Git 面板：状态（暂存 / 未暂存 / 未跟踪 / 冲突）、分支与领先落后、Monaco 并排或内联差异、暂存 / 取消暂存 / 放弃修改 / 删除未跟踪、提交、分支切换与新建、提交历史与单提交差异
- 快捷键：Ctrl+T 新终端标签、Ctrl+W 关闭标签、Ctrl+Shift+5 左右分屏、Ctrl+Shift+' 上下分屏、Ctrl+B 折叠侧栏、Ctrl+Shift+G 打开 Git 面板、Ctrl+S 保存、终端内 Ctrl+Shift+C/V 复制粘贴
- 界面主题：VS Code 风格深色（Dark+）与浅色（Light+）双主题，标题栏一键切换并随会话记忆；终端、Monaco 编辑器、差异视图、文件树与 Git 面板配色同步切换
- 安装与发布：NSIS 安装程序（按用户安装到 `%LOCALAPPDATA%\Programs\TermDeck`，检测 .NET 10 与 WebView2，创建开始菜单/桌面快捷方式与卸载项）与便携 zip，`make package` 一键产出
