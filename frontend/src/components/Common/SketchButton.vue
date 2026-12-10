<template>
  <button
    type="button"
    class="sk-btn"
    :class="{ 'sk-btn--block': block, 'sk-reduced': setting.reduceMotion }"
    :style="{ '--sk-fid': 'url(#' + fid + ')' }"
    :disabled="disabled"
    :aria-label="label"
    @click="emit('click', $event)"
  >
    <!-- 手绘噪点滤镜：内联 SVG defs，useId 保证多实例唯一 -->
    <svg width="0" height="0" style="position: absolute" aria-hidden="true">
      <filter :id="fid">
        <feTurbulence type="fractalNoise" baseFrequency="0.9" numOctaves="2" seed="7" result="noise" />
        <feDisplacementMap in="SourceGraphic" in2="noise" scale="2.5" xChannelSelector="R" yChannelSelector="G" />
      </filter>
    </svg>
    <!-- 荧光笔下划线：hover 描出，按压变色重画 -->
    <span class="sk-highlight" aria-hidden="true">
      <svg viewBox="0 0 200 40" preserveAspectRatio="none">
        <path d="M10 30 Q 60 8 190 24" fill="none" />
      </svg>
    </span>
    <span class="sk-cosm" aria-hidden="true"></span>
    <span class="sk-label"><slot /></span>
  </button>
</template>

<script setup lang="ts">
import { useId } from 'vue';
import { useSettingStore } from '@/store/settingStore';

/**
 * SketchButton —— 手绘涂鸦按钮（Uiverse 灵感，项目主题适配版）
 * ---------------------------------------------------------------
 * 适配原则（finesse：动效必须有理由、色板必须锁定、降级必须完整）：
 * 1. 砍掉原版「常驻摇摆 idle」永动动画 → 只保留 hover 轻摆 / 按压回缩
 *    （有理由的反馈动效），避免噪音并兼容全局 reduce-motion。
 * 2. 荧光笔描边由原版荧光黄改为品牌玫瑰系 → 全站单一 accent 不漂移；
 *    手绘灵魂由「噪点滤镜 + 硬阴影 + 波浪下划线」保留。
 * 3. 字体走项目 --font-mono（等宽与手写气质同源）。
 * 4. 触控热区 ≥44px、:focus-visible 可见焦点环、reduce-motion 全停。
 * 用途定位：情感仪式类轻互动（如「标记和解」），不做主流程 CTA。
 */
const props = withDefaults(defineProps<{ label?: string; disabled?: boolean; block?: boolean }>(), {
  label: undefined,
  disabled: false,
  block: false,
});
const emit = defineEmits<{ (e: 'click', ev: MouseEvent): void }>();
const fid = useId();
const setting = useSettingStore();
</script>

<style scoped>
.sk-btn {
  position: relative;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  min-height: 44px;
  padding: 10px 22px;
  font-family: var(--font-mono);
  font-size: 15px;
  font-weight: 700;
  letter-spacing: 0.02em;
  color: var(--color-ink);
  background: transparent;
  border: 0;
  border-radius: 999px;
  box-shadow: 4px 4px 0 1px rgba(122, 100, 98, 0.3);
  filter: var(--sk-fid);
  cursor: pointer;
  user-select: none;
  transition: transform var(--dur-micro) var(--ease-love), box-shadow var(--dur-micro) var(--ease-love);
}
.sk-btn--block { width: 100%; }
.sk-btn:disabled { opacity: 0.55; cursor: not-allowed; }
.sk-btn:focus-visible {
  outline: 2px solid var(--color-accent, var(--color-rose));
  outline-offset: 3px;
}

/* hover：轻摆 + 微微上浮（反馈式，非永动） */
.sk-btn:hover:not(:disabled) {
  rotate: -1.5deg;
  animation: sk-hover 2.5s infinite ease-in-out;
}
@keyframes sk-hover {
  0%   { rotate: -1.5deg; translate: 0 0; }
  25%  { rotate: -2deg;   translate: 0 -2px; }
  50%  { rotate: -1.5deg; translate: 0 0; }
  75%  { rotate: -2deg;   translate: 0 -2px; }
  100% { rotate: -1.5deg; translate: 0 0; }
}

/* 按压：硬阴影内凹 + 更大幅度回弹 */
.sk-btn:active:not(:disabled) {
  box-shadow: inset 4px 4px 0 1px rgba(122, 100, 98, 0.3);
  rotate: -2.5deg;
  animation: sk-active 1s infinite ease-in-out;
}
@keyframes sk-active {
  0%   { rotate: -2.5deg; translate: 0 -1px; }
  25%  { rotate: -3deg; }
  50%  { rotate: -2deg; translate: 0 1px; }
  75%  { rotate: -3.5deg; }
  100% { rotate: -2.5deg; translate: 0 -1px; }
}

/* 荧光笔下划线：玫瑰系 */
.sk-highlight {
  position: absolute;
  inset: 0;
  pointer-events: none;
}
.sk-highlight svg { width: 100%; height: 100%; overflow: visible; }
.sk-highlight path {
  fill: rgba(255, 111, 125, 0.18);
  stroke: rgba(255, 111, 125, 0.65);
  stroke-width: 9;
  stroke-linecap: round;
  stroke-dasharray: 1000;
  stroke-dashoffset: 1000;
  transition: stroke-dashoffset 0.5s ease-in-out;
}
.sk-btn:hover:not(:disabled) .sk-highlight path { stroke-dashoffset: 0; }
.sk-btn:active:not(:disabled) .sk-highlight path {
  stroke-dashoffset: 1000;
  animation: sk-highlight 5s infinite, sk-col 0.5s forwards;
}
@keyframes sk-highlight {
  0%   { stroke-dashoffset: 0; }
  25%  { stroke-dashoffset: 1000; }
  50%  { stroke-dashoffset: 1000; }
  100% { stroke-dashoffset: 0; }
}
@keyframes sk-col {
  0%   { stroke: rgba(255, 111, 125, 0.65); }
  100% { stroke: rgba(122, 100, 98, 0.75); }
}

/* 角落小圆点：原版 button-cosm 的轻量还原（可可色） */
.sk-cosm {
  position: absolute;
  top: 8px;
  right: 10px;
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: rgba(122, 100, 98, 0.55);
  transition: transform 0.3s ease-out, translate 0.3s ease-out;
}
.sk-btn:hover:not(:disabled) .sk-cosm { translate: -2px 2px; rotate: -15deg; }
.sk-btn:active:not(:disabled) .sk-cosm { translate: 4px 6px; rotate: -135deg; }

.sk-label { position: relative; z-index: 1; }

/* 全局减弱动效：动画全停，保留静态手绘质感
   （scoped 类 + settingStore 驱动，避免 :global(X) 后代写法被编译器丢弃声明） */
.sk-reduced {
  animation: none !important;
  rotate: none !important;
  translate: none !important;
}
.sk-reduced:hover:not(:disabled) .sk-highlight path { stroke-dashoffset: 0; }
.sk-reduced:active:not(:disabled) .sk-highlight path { animation: none; }
</style>
