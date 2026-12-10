<!-- Based on Uiverse.io by BurgiSimon - https://uiverse.io/BurgiSimon/strange-hound-0
     MIT License, Copyright (c) BurgiSimon
     改造：收窄尺寸、端正长胶囊、去掉 hover 炫彩流光，保留拟物双阴影质感 -->
<template>
  <span class="uvi-ng-wrap" :class="{ 'uvi-ng-wrap--block': block }">
    <button
      :type="type"
      :disabled="disabled"
      class="uvi-ng-btn"
      v-bind="$attrs"
      @click="emit('click', $event)"
    >
      <span class="uvi-ng-label"><slot /></span>
    </button>
  </span>
</template>

<script setup lang="ts">
defineOptions({ inheritAttrs: false });

withDefaults(
  defineProps<{
    type?: 'button' | 'submit';
    disabled?: boolean;
    block?: boolean;
  }>(),
  { type: 'button', disabled: false, block: false },
);

const emit = defineEmits<{ (e: 'click', ev: MouseEvent): void }>();
</script>

<style scoped>
.uvi-ng-wrap { display: inline-block; vertical-align: middle; }
.uvi-ng-wrap--block { display: block; width: 100%; }

/* 白底描边 + 克制的双向阴影 + 端正长胶囊；类名加前缀避免与全局 .button/.span 冲突 */
.uvi-ng-btn {
  box-sizing: border-box;
  cursor: pointer;
  padding: 8px 20px;
  border-radius: var(--radius-pill); /* 长胶囊：两端半圆 */
  background-color: #fbfbfb;
  border: 1.5px solid #e4e4e4;
  box-shadow: 3px 3px 8px rgba(0, 0, 0, 0.06), -3px -3px 8px #ffffff;
  position: relative;
  overflow: hidden;
  font-family: inherit;
  line-height: 1.4;
  -webkit-tap-highlight-color: transparent;
  transition: box-shadow var(--dur-micro) var(--ease-love),
    border-color var(--dur-micro) var(--ease-love),
    transform var(--dur-micro) var(--ease-love);
}
.uvi-ng-wrap--block .uvi-ng-btn { width: 100%; }

/* hover 只做极克制的阴影加深 + 描边微染玫瑰 + 轻微上浮，不再有彩虹流光 */
html:not(.reduce-motion) .uvi-ng-btn:hover:not(:disabled) {
  border-color: var(--color-rose-soft);
  box-shadow: 4px 5px 12px rgba(255, 111, 125, 0.18), -2px -2px 8px #ffffff;
  transform: translateY(-1px);
}
.reduce-motion .uvi-ng-btn { transition: none; }

.uvi-ng-label {
  display: inline-block;
  color: var(--color-ink);
  letter-spacing: 1.5px;
  font-size: var(--text-base);
}

.uvi-ng-btn:active:not(:disabled) {
  box-shadow: inset 2px 2px 6px rgba(0, 0, 0, 0.07), inset -2px -2px 6px #ffffff;
  transform: translateY(0);
}
.uvi-ng-btn:disabled { opacity: 0.6; cursor: default; }
.uvi-ng-btn:focus-visible { outline: 2px solid var(--color-rose-vivid); outline-offset: 3px; }
</style>
