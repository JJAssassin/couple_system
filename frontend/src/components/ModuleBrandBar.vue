<script setup lang="ts">
import IpIcon from '@/components/Common/IpIcon.vue';
import IndLed from '@/components/industrial/IndLed.vue';

/**
 * 模块品牌条 —— 16 个模块页顶部统一条（图标 + 标题 + 同步状态药丸）。
 * 材质来自全局 .glass-panel；布局/药丸样式收敛于此，视图不再各自拷贝。
 *
 * 视图级微调（保持零视觉变化的历史差异）：
 *  - 外边距：在视图 scoped 样式里给根元素赋 `--brand-mt` / `--brand-mb`（默认上 0 / 下 8px）
 *  - 附加类（如 `block`）：直接写在组件标签上，经 attrs 透传合并到根元素
 *  - 窄屏紧凑排版：历史上仅部分模块启用，传 `compact` 开启
 */
withDefaults(
  defineProps<{
    /** IpIcon 图标名（module_*） */
    icon: string;
    /** 标题文案，如「ALBUM · 双人相册」 */
    label: string;
    /** 图标 alt */
    alt?: string;
    /** 右侧同步状态文案 */
    status?: string;
    /** ≤767px 时启用紧凑排版（padding 10px 16px、标题 12px、药丸 3px 8px/11px） */
    compact?: boolean;
    /** 状态文字是否用药丸样式。历史事实：Conflict / DatePlan 两页从未有过药丸样式（裸 span 渲染），
     *  为守住本项「零视觉变化」契约默认 true、这两页传 false；统一与否待用户决策 */
    statusPill?: boolean;
    /** 标题是否用品牌条加强样式（mono 13px / ink / 0.1em）。历史事实：Conflict / DatePlan / Quiz
     *  三页从未有过该样式，一直回落到全局 .ind-label（0.72rem 弱化版）；这三页传 false */
    labelPlain?: boolean;
  }>(),
  { alt: '', status: '已同步', compact: false, statusPill: true, labelPlain: false }
);
</script>

<template>
  <div class="brand glass-panel" :class="{ compact }">
    <IpIcon :name="icon" :size="28" class="brand-icon" :alt="alt" />
    <h1 class="ind-label" :class="{ 'label-plain': labelPlain }">{{ label }}</h1>
    <span v-if="statusPill" class="brand-status"><IndLed color="green" :size="9" /> {{ status }}</span>
    <span v-else class="brand-status-plain"><IndLed color="green" :size="9" /> {{ status }}</span>
  </div>
</template>

<style scoped>
/* 2026-12：作为 16 个模块页统一的页头，提升标题存在感（原 13px 比正文 15px 还小，
   页头不构成层级），并把硬编码 px 收敛到字号阶梯令牌。 */
.brand {
  display: flex; align-items: center; gap: 14px; padding: 14px 18px;
  margin: var(--brand-mt, 0px) 0 var(--brand-mb, 8px);
  border-radius: var(--radius-lg);
}
.brand-icon { margin-right: 2px; flex: 0 0 auto; }
/* 品牌条加强标题（历史 13 视图 scoped 规则收口；label-plain 保留 Conflict/DatePlan/Quiz 的全局弱化回落） */
.brand .ind-label:not(.label-plain) {
  font-family: var(--font-mono); font-weight: 600; letter-spacing: 0.09em;
  font-size: var(--text-base); color: var(--color-ink); margin: 0;
}
.brand-status {
  margin-left: auto; display: inline-flex; align-items: center; gap: 6px;
  font-size: var(--text-xs); font-weight: 500; color: var(--color-ink-2);
  padding: 4px 12px; border-radius: 999px;
  background: var(--color-surface-2); border: 1px solid var(--color-border);
}
@media (max-width: 767px) {
  .brand.compact { padding: 10px 16px; }
  .brand.compact .ind-label:not(.label-plain) { font-size: var(--text-sm); }
  .brand.compact .brand-status { padding: 3px 8px; font-size: var(--text-2xs); }
}
</style>
