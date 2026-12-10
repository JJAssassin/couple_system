<template>
  <component :is="as" class="ind-card-shell glass-panel">
    <header v-if="title || $slots.header" class="ind-card-head">
      <IndLed v-if="led" :size="9" />
      <span class="ind-label">{{ title }}</span>
      <slot name="header" />
    </header>
    <div class="ind-card-body"><slot /></div>
  </component>
</template>
<script setup lang="ts">
import IndLed from './IndLed.vue';
withDefaults(defineProps<{ as?: string; title?: string; led?: boolean }>(), {
  as: 'section', led: false,
});
</script>
<style scoped>
/* 2026-12 与全局 .love-card 对齐：padding 16→18 贴合新字号阶梯，
   hover 位移 -3px → -2px、投影改走 --elev-3 令牌（原来自带一套 44px 模糊的硬编码阴影，
   与 .love-card 的景深体系不一致，同一屏里两种卡片浮起高度不同 = 层次混乱）。 */
.ind-card-shell {
  position: relative;
  border-radius: var(--radius-lg); padding: 18px;
  transition: transform var(--dur-pop) var(--spring-smooth), box-shadow var(--dur-pop) var(--spring-smooth), border-color var(--dur-pop) var(--spring-smooth);
}

html:not(.reduce-motion) .ind-card-shell:hover {
  transform: translateY(-2px);
  box-shadow: var(--elev-3), inset 0 1px 0 var(--glass-hi);
  border-color: color-mix(in srgb, var(--module-accent, var(--color-rose)) 32%, transparent);
}
.ind-card-shell:active { transform: scale(0.985); }
.ind-card-head { display: flex; align-items: center; gap: 8px; margin-bottom: 14px; }
</style>
