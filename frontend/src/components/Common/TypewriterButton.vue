<script setup lang="ts">
/**
 * 打字机按钮 —— 本项目主操作（CTA）的统一形态。
 *
 * 2026-12 视觉升级：此前它只有「描边胶囊」一种形态，而全站 7 处用法
 * （登录 / 写日记 / 许个愿 / 加待办 / 新增纪念日 / 贴上墙 / 导出日历）
 * **全部是页面主操作** —— 主操作却长着次要操作的样子，是全站最普遍的层级错误。
 * 同时它 hover 时字色硬编码 `#fff`，落在玫瑰渐变上对比度仅 2.68:1（不达 AA），
 * 而项目明明已为此定义了 --color-on-primary（实测 5.30~8.04:1）。
 *
 * 现在：
 *   · variant="primary"（默认）—— 实心品牌渐变，字色走 --color-on-primary；
 *   · variant="secondary"      —— 描边纸面，用于真正的次要操作。
 * 圆角从 999px 胶囊收敛到 12px，与全局 .n-button 体系一致
 * （全站胶囊按钮 + 胶囊徽章 + 圆角卡片混在一起时「什么都能点、什么都不是重点」）。
 * 打字机特征（左侧 ⏎ 短线）保留为轻量点缀，按 variant 适配配色。
 */
withDefaults(
  defineProps<{
    label?: string;
    disabled?: boolean;
    variant?: 'primary' | 'secondary';
  }>(),
  {
    label: '写日记',
    disabled: false,
    variant: 'primary',
  },
);
</script>

<template>
  <button
    type="button"
    class="typewriter-btn"
    :class="`typewriter-btn--${variant}`"
    :disabled="disabled"
    v-bind="$attrs"
  >
    <span class="tw-key tw-key--top" aria-hidden="true" />
    <span class="tw-text">{{ label }}</span>
    <span class="tw-key tw-key--b1" aria-hidden="true" />
    <span class="tw-key tw-key--b2" aria-hidden="true" />
  </button>
</template>

<style scoped>
.typewriter-btn {
  position: relative;
  display: inline-flex;
  align-items: center;
  box-sizing: border-box;
  border-radius: 12px;
  cursor: pointer;
  font-family: inherit;
  font-weight: 700;
  font-size: var(--text-sm, 13px);
  letter-spacing: 0.06em;
  line-height: 1;
  padding: 0.75em 1.35em;
  overflow: visible;
  user-select: none;
  transition:
    background-color 0.25s var(--ease-love),
    border-color 0.25s var(--ease-love),
    color 0.25s var(--ease-love),
    box-shadow 0.25s var(--ease-love),
    transform 0.15s var(--ease-love);
  -webkit-tap-highlight-color: transparent;
}

/* 左侧短线 —— 回车符号「⏎」的笔划，作为打字机特征的轻量点缀 */
.typewriter-btn::before {
  content: '';
  position: absolute;
  left: 0.85em;
  top: 50%;
  width: 0.7rem;
  height: 2px;
  border-radius: 2px;
  transform: translateY(-50%);
  transition: background 0.25s linear, width 0.25s linear, transform 0.25s linear;
}
.typewriter-btn .tw-text {
  display: block;
  line-height: 1.35;
  padding-left: 1.15em;
  text-align: left;
  transition: transform 0.25s var(--ease-love);
}
/* 键帽脚 / 顶部短线：圆角矩形形态下贴边缘不协调，隐藏 */
.tw-key { display: none; }

/* ── 一级 · 主操作：实心品牌渐变 ─────────────────────────────────────── */
.typewriter-btn--primary {
  border: 1px solid transparent;
  background: linear-gradient(135deg, var(--color-rose) 0%, var(--color-rose-vivid) 100%);
  /* 字色走 --color-on-primary（AA 达标），绝不用 #fff */
  color: var(--color-on-primary);
  box-shadow: 0 1px 2px rgba(122, 100, 98, 0.12), 0 6px 16px -6px rgba(255, 111, 125, 0.45);
}
.typewriter-btn--primary::before { background: color-mix(in srgb, var(--color-on-primary) 55%, transparent); }
html:not(.reduce-motion) .typewriter-btn--primary:hover:not(:disabled) {
  background: linear-gradient(135deg, var(--color-rose-hover) 0%, var(--color-rose) 100%);
  color: var(--color-on-primary);
  box-shadow: 0 2px 4px rgba(122, 100, 98, 0.12), 0 10px 24px -8px rgba(255, 111, 125, 0.55);
  transform: translateY(-1px);
}

/* ── 二级 · 次操作：纸面描边，hover 才转玫瑰 ─────────────────────────── */
.typewriter-btn--secondary {
  border: 1px solid var(--color-border);
  background: var(--color-surface);
  color: var(--color-ink);
  box-shadow: var(--elev-1);
}
.typewriter-btn--secondary::before { background: var(--color-rose); }
html:not(.reduce-motion) .typewriter-btn--secondary:hover:not(:disabled) {
  border-color: color-mix(in srgb, var(--color-rose) 45%, transparent);
  background: var(--color-surface);
  color: var(--color-rose-text);
  box-shadow: var(--elev-2);
  transform: translateY(-1px);
}

/* hover 时短线收缩、文字微移（打字机「敲下」的暗示） */
html:not(.reduce-motion) .typewriter-btn:hover:not(:disabled)::before {
  width: 0.45rem;
  transform: translateY(-50%) translateX(-0.2em);
}
html:not(.reduce-motion) .typewriter-btn:hover:not(:disabled) .tw-text {
  transform: translateX(0.12em);
}

/* active：按下的回弹 */
html:not(.reduce-motion) .typewriter-btn:active:not(:disabled) {
  transform: scale(0.97);
}

/* disabled：降透明度，保留骨架，不触发动效 */
.typewriter-btn:disabled {
  opacity: 0.5;
  cursor: not-allowed;
}

/* 焦点可访问性：与全站 focus 视觉一致 */
.typewriter-btn:focus-visible {
  outline: 2px solid var(--color-rose);
  outline-offset: 3px;
}
</style>
