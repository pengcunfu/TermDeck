<script setup lang="ts">
import { useAppStore } from '@/stores/app'
import { useLayoutStore } from '@/stores/layout'

defineProps<{ modelValue: boolean }>()
const emit = defineEmits<{ 'update:modelValue': [value: boolean] }>()

const app = useAppStore()
const layout = useLayoutStore()

function close() {
  emit('update:modelValue', false)
}
</script>

<template>
  <el-dialog
    :model-value="modelValue"
    title="系统设置"
    width="520px"
    append-to-body
    :close-on-click-modal="true"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <div class="settings-body">
      <section class="settings-section">
        <div class="section-title">外观</div>
        <div class="setting-row">
          <div class="setting-text">
            <div class="setting-label">主题</div>
            <div class="setting-desc">切换深色或浅色界面</div>
          </div>
          <div class="segmented">
            <button
              type="button"
              :class="{ active: layout.theme === 'dark' }"
              @click="layout.applyTheme('dark')"
            >
              深色
            </button>
            <button
              type="button"
              :class="{ active: layout.theme === 'light' }"
              @click="layout.applyTheme('light')"
            >
              浅色
            </button>
          </div>
        </div>
        <div class="setting-row">
          <div class="setting-text">
            <div class="setting-label">工作空间栏布局</div>
            <div class="setting-desc">图标竖排或列表显示项目</div>
          </div>
          <div class="segmented">
            <button
              type="button"
              :class="{ active: layout.workspaceRailMode === 'icons' }"
              @click="layout.setWorkspaceRailMode('icons')"
            >
              图标
            </button>
            <button
              type="button"
              :class="{ active: layout.workspaceRailMode === 'list' }"
              @click="layout.setWorkspaceRailMode('list')"
            >
              列表
            </button>
          </div>
        </div>
      </section>

      <section class="settings-section">
        <div class="section-title">编辑器</div>
        <div class="setting-row">
          <div class="setting-text">
            <div class="setting-label">自动换行</div>
            <div class="setting-desc">超出宽度的长行自动折行显示</div>
          </div>
          <button
            type="button"
            class="switch"
            :class="{ on: layout.wordWrap }"
            role="switch"
            :aria-checked="layout.wordWrap"
            :title="layout.wordWrap ? '关闭自动换行' : '开启自动换行'"
            @click="layout.toggleWordWrap()"
          >
            <span class="switch-knob"></span>
          </button>
        </div>
      </section>

      <section class="settings-section">
        <div class="section-title">关于</div>
        <div class="about-row">
          <span class="about-label">应用</span>
          <span class="about-value">{{ app.info?.name || '燧岚工作台' }}</span>
        </div>
        <div class="about-row">
          <span class="about-label">版本</span>
          <span class="about-value">v{{ app.info?.version || '-' }}</span>
        </div>
        <div class="about-row">
          <span class="about-label">运行模式</span>
          <span class="about-value">
            <span v-if="app.info?.devMode" class="dev-tag">开发模式（Debug 构建）</span>
            <span v-else>正式版</span>
          </span>
        </div>
        <div class="about-row">
          <span class="about-label">数据目录</span>
          <span class="about-value selectable mono" :title="app.info?.dataDir">
            {{ app.info?.dataDir || '-' }}
          </span>
        </div>
      </section>
    </div>
    <template #footer>
      <button type="button" class="dialog-btn primary" @click="close">完成</button>
    </template>
  </el-dialog>
</template>

<style scoped>
.settings-body {
  display: flex;
  flex-direction: column;
  gap: 18px;
}
.settings-section {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.section-title {
  font-size: 11.5px;
  font-weight: 600;
  letter-spacing: 0.4px;
  color: var(--text-muted);
  text-transform: uppercase;
  margin-bottom: 2px;
}
.setting-row {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 16px;
  padding: 10px 12px;
  border-radius: 8px;
  background: var(--bg-panel-2);
  border: 1px solid var(--border-subtle);
}
.setting-text {
  min-width: 0;
}
.setting-label {
  font-size: 13px;
  font-weight: 500;
  color: var(--text);
}
.setting-desc {
  margin-top: 1px;
  font-size: 11.5px;
  color: var(--text-dim);
}
.segmented {
  display: inline-flex;
  padding: 2px;
  border-radius: 7px;
  background: var(--bg-input);
  border: 1px solid var(--border);
  flex-shrink: 0;
}
.segmented button {
  height: 26px;
  min-width: 52px;
  padding: 0 10px;
  border: none;
  border-radius: 5px;
  background: transparent;
  color: var(--text-dim);
  font-size: 12px;
  cursor: pointer;
}
.segmented button:hover {
  color: var(--text);
  background: var(--bg-hover);
}
.segmented button.active {
  background: var(--accent);
  color: var(--on-accent);
}
.segmented button.active:hover {
  background: var(--accent);
}
.switch {
  position: relative;
  width: 38px;
  height: 22px;
  padding: 0;
  border-radius: 999px;
  border: 1px solid var(--border-strong);
  background: var(--bg-input);
  cursor: pointer;
  flex-shrink: 0;
  transition: background 0.15s ease, border-color 0.15s ease;
}
.switch-knob {
  position: absolute;
  top: 2px;
  left: 2px;
  width: 16px;
  height: 16px;
  border-radius: 50%;
  background: var(--text-dim);
  transition: transform 0.15s ease, background 0.15s ease;
}
.switch.on {
  background: var(--accent);
  border-color: var(--accent);
}
.switch.on .switch-knob {
  transform: translateX(16px);
  background: var(--on-accent);
}
.about-row {
  display: flex;
  align-items: baseline;
  gap: 12px;
  padding: 5px 12px;
  font-size: 12.5px;
}
.about-label {
  width: 60px;
  flex-shrink: 0;
  color: var(--text-dim);
}
.about-value {
  min-width: 0;
  color: var(--text);
  overflow-wrap: anywhere;
}
.dev-tag {
  padding: 1px 6px;
  border-radius: 4px;
  background: #d97706;
  color: #fff;
  font-size: 11px;
  font-weight: 600;
}
.mono {
  font-family: var(--font-mono);
  font-size: 12px;
}
.dialog-btn {
  height: 30px;
  padding: 0 16px;
  border-radius: 6px;
  border: 1px solid var(--border-strong);
  background: transparent;
  color: var(--text);
  font-size: 12.5px;
  cursor: pointer;
}
.dialog-btn:hover {
  background: var(--bg-hover);
}
.dialog-btn.primary {
  border-color: var(--accent);
  background: var(--accent);
  color: #fff;
}
.dialog-btn.primary:hover {
  background: var(--accent-hover);
}
</style>
