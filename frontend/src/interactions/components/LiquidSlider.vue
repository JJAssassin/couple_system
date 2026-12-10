<template>
  <div
    ref="root"
    class="fx-slider"
    :class="{ disabled, dragging }"
    role="slider"
    :aria-valuemin="min"
    :aria-valuemax="max"
    :aria-valuenow="modelValue"
    :aria-valuetext="String(display)"
    :aria-label="label"
    :tabindex="disabled ? -1 : 0"
    @pointerdown="onDown"
    @keydown="onKey"
  >
    <div ref="trackEl" class="fx-slider__track">
      <div class="fx-slider__fill" :style="{ transform: `scaleX(${pct / 100})` }" />
      <div class="fx-slider__knob-x" :style="{ transform: `translateX(${pct}%)` }">
        <div class="fx-slider__knob" />
      </div>
    </div>
    <div class="fx-slider__value" :class="{ pop }">{{ display }}</div>
  </div>
</template>

<script setup lang="ts">
import { ref, computed, toRef } from 'vue';
import { useNumberRoll } from '../composables/useNumberRoll';

const props = withDefaults(
  defineProps<{
    modelValue: number;
    min?: number;
    max?: number;
    step?: number;
    disabled?: boolean;
    decimals?: number;
    suffix?: string;
    label?: string;
  }>(),
  { min: 0, max: 100, step: 1, disabled: false, decimals: 0, suffix: '' }
);
const emit = defineEmits<{ (e: 'update:modelValue', v: number): void; (e: 'change', v: number): void }>();

const root = ref<HTMLElement>();
const trackEl = ref<HTMLElement>();
const dragging = ref(false);
const pop = ref(false);

const pct = computed(() => {
  const p = (props.modelValue - props.min) / (props.max - props.min);
  return Math.max(0, Math.min(100, p * 100));
});
const display = useNumberRoll(toRef(props, 'modelValue'), { duration: 240 });

function snap(v: number): number {
  const steps = Math.round((v - props.min) / props.step);
  const val = props.min + steps * props.step;
  return Math.max(props.min, Math.min(props.max, +val.toFixed(6)));
}
function valueFromX(clientX: number): number {
  // 必须以「轨道」的矩形为基准：根节点还含右侧数值标签与 gap（实测 412 vs 354），
  // 用根节点会把「拖到轨道最右」算成约 86%，导致永远拖不到最大值。
  const el = trackEl.value ?? root.value;
  if (!el) return props.modelValue;
  const rect = el.getBoundingClientRect();
  if (rect.width <= 0) return props.modelValue; // 未布局 / 已隐藏时不改动
  const r = (clientX - rect.left) / rect.width;
  return snap(props.min + r * (props.max - props.min));
}
function set(v: number, commit: boolean) {
  emit('update:modelValue', v);
  if (commit) {
    emit('change', v);
    pop.value = true;
    setTimeout(() => (pop.value = false), 200);
  }
}
function onDown(e: PointerEvent) {
  if (props.disabled) return;
  dragging.value = true;
  set(valueFromX(e.clientX), false);
  const move = (ev: PointerEvent) => dragging.value && set(valueFromX(ev.clientX), false);
  const up = (ev: PointerEvent) => {
    if (!dragging.value) return;
    dragging.value = false;
    set(valueFromX(ev.clientX), true);
    window.removeEventListener('pointermove', move);
    window.removeEventListener('pointerup', up);
  };
  window.addEventListener('pointermove', move);
  window.addEventListener('pointerup', up);
}
function onKey(e: KeyboardEvent) {
  if (props.disabled) return;
  const big = props.step * 10;
  let v: number | null = null;
  switch (e.key) {
    case 'ArrowRight':
    case 'ArrowUp': v = props.modelValue + props.step; break;
    case 'ArrowLeft':
    case 'ArrowDown': v = props.modelValue - props.step; break;
    case 'PageUp': v = props.modelValue + big; break;
    case 'PageDown': v = props.modelValue - big; break;
    case 'Home': v = props.min; break;
    case 'End': v = props.max; break;
    default: return;
  }
  e.preventDefault();
  set(snap(v), true);
}
</script>

<style scoped>
.fx-slider {
  display: flex; align-items: center; gap: 12px; padding: 8px 2px;
  /* ⚠️ 必须显式占满整行。本组件常被放进 naive-ui 的 .n-form-item-blank
     （其自身是 display:flex; align-items:center 的横向 flex 容器），
     此时本组件作为 flex 子项若保留默认的 flex:0 1 auto，
     就会按 fit-content 收缩成「数值标签宽度」（实测 58px），
     内部 flex:1 的轨道分不到任何剩余空间 → 轨道宽度 0，滑块整条消失。
     width:100% 在块级/纵向 flex 父级下同样成立；box-sizing 必须有，
     否则 100% 再叠加左右各 2px padding 会横向溢出。 */
  box-sizing: border-box; width: 100%; min-width: 0;
  touch-action: none; user-select: none;
}
.fx-slider.disabled { opacity: 0.5; pointer-events: none; }
.fx-slider__track {
  position: relative; flex: 1; min-width: 0; height: 6px; border-radius: 999px;
  background: var(--color-mist); overflow: visible;
}
/* 液态：填充与旋钮使用同一时长/缓动，三组动画同频同步 */
.fx-slider__fill {
  position: absolute; left: 0; top: 0; bottom: 0; width: 100%; border-radius: 999px;
  background: linear-gradient(90deg, var(--color-rose-deep, #d88593), var(--color-rose, #ff6f7d));
  transform: scaleX(0); transform-origin: left center;
  transition: transform var(--fx-dur-pop, 320ms) var(--fx-ease-out, ease);
}
/* 位移层：inset:0 使自身宽度 = 轨道宽度，于是 translateX 的百分比基准与旧的
   left: pct% 完全一致（逐帧等价）；位移走合成属性，拖拽期间零重排。 */
.fx-slider__knob-x {
  position: absolute; inset: 0;
  transform-origin: left center;
  transition: transform var(--fx-dur-pop, 320ms) var(--fx-ease-out, ease);
  pointer-events: none;
}
.fx-slider__knob {
  position: absolute; left: 0; top: 50%; width: 18px; height: 18px; border-radius: 50%;
  background: #fff; border: 2px solid var(--color-rose, #ff6f7d);
  box-shadow: 0 2px 8px rgba(255, 111, 125, 0.35);
  transform: translate(-50%, -50%);
}
/* 拖拽中关掉位移过渡：旋钮 1:1 跟手，消除逐帧缓动滞后 */
.fx-slider.dragging .fx-slider__knob-x { transition: none; }
.fx-slider__value {
  min-width: 42px; text-align: right; font-variant-numeric: tabular-nums;
  font-weight: 600; color: var(--color-ink); font-size: 14px;
  transition: transform var(--fx-dur-micro, 140ms) var(--fx-ease-back, ease);
}
.fx-slider__value.pop { transform: scale(1.18); color: var(--color-rose-text); }
html.reduce-motion .fx-slider__fill,
html.reduce-motion .fx-slider__knob-x { transition: none; }
html.reduce-motion .fx-slider__value { transition: none; }
</style>
