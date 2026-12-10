<script setup lang="ts">
/**
 * ToyFace —— 玩具积木表情（Toy 风格，复刻 toy-camera 材质语言·质感增强版）：
 * 圆角方块积木 + 纵向立体渐变 + 深色描边 + 双阶厚底座 + 顶部高光带/装饰点，
 * 镜头感眼睛（描边环 + 渐变瞳孔 + 高光点），elastic 强回弹动画 + hover 3D 轻转。
 * 表情库：mood 五档心情 + 扩展表情（wink/kiss/love/shy/angry/tongue/cry/sleep/star/grin）。
 * 尺寸由 font-size 控制（默认 2.2em，可用 style="font-size:…" 缩放）。
 */
import { computed } from 'vue';

const props = withDefaults(
  defineProps<{
    type: string;
    active?: boolean;
    interactive?: boolean;
    label?: string;
  }>(),
  { active: false, interactive: false, label: '' }
);

const moodMap: Record<string, { label: string }> = {
  mood_terrible: { label: '糟糕' },
  mood_sad: { label: '难过' },
  mood_neutral: { label: '平静' },
  mood_good: { label: '开心' },
  mood_great: { label: '幸福' },
};
const aria = computed(() => props.label || moodMap[props.type]?.label || props.type);
</script>

<template>
  <span
    class="toy-face"
    :class="[`toy-${type}`, { active, 'toy-interactive': interactive }]"
    role="img"
    :aria-label="aria"
  >
    <span class="tf-body">
      <span class="tf-band" />
      <span class="tf-dot tf-dot--l" />
      <span class="tf-dot tf-dot--r" />
      <span class="tf-eye tf-eye--l" />
      <span class="tf-eye tf-eye--r" />
      <span class="tf-brow tf-brow--l" />
      <span class="tf-brow tf-brow--r" />
      <span class="tf-mouth" />
      <span class="tf-cheek tf-cheek--l" />
      <span class="tf-cheek tf-cheek--r" />
      <span class="tf-extra" />
    </span>
  </span>
</template>

<style scoped>
/* ===== 玩具积木表情：立体渐变 + 描边 + 双阶底座 + 高光 ===== */
.toy-face {
  --tf-elastic: cubic-bezier(0.68, -0.6, 0.32, 1.6);
  --tf-main: #ff6b81;
  --tf-dark: #d6455a;
  --tf-eye: #2d3436;
  --tf-cheek: rgba(255, 255, 255, 0.65);
  --tf-mouth: #2d3436;
  display: inline-flex;
  font-size: 2.2em;
  line-height: 1;
  user-select: none;
}
/* 身体：立体渐变 + 深色描边 + 双阶底座 + 顶部内高光 + 底部内暗 */
.tf-body {
  position: relative;
  width: 1em;
  height: 0.9em;
  border-radius: 0.3em 0.27em 0.21em 0.24em / 0.28em 0.31em 0.2em 0.22em;
  background:
    radial-gradient(circle at 30% 15%, rgba(255, 255, 255, 0.62) 0 6%, rgba(255, 255, 255, 0.18) 18%, transparent 34%),
    linear-gradient(180deg, color-mix(in srgb, var(--tf-main) 88%, #fff) 0%, var(--tf-main) 42%, color-mix(in srgb, var(--tf-main) 78%, #000) 100%);
  border: 0.035em solid color-mix(in srgb, var(--tf-dark) 72%, transparent);
  box-shadow:
    0 0.14em 0 color-mix(in srgb, var(--tf-dark) 94%, #000),
    0 0.24em 0 -0.04em rgba(0, 0, 0, 0.08),
    0 0.5em 0.95em -0.34em rgba(31, 27, 38, 0.45),
    inset 0 0.055em 0.09em rgba(255, 255, 255, 0.5),
    inset 0 -0.08em 0.13em rgba(0, 0, 0, 0.16),
    inset 0.03em 0 0.05em -0.02em rgba(255, 255, 255, 0.22),
    inset -0.05em -0.03em 0.08em rgba(0, 0, 0, 0.08);
  transition: transform 0.45s var(--tf-elastic), box-shadow 0.45s var(--tf-elastic);
  will-change: transform;
}
/* 环境光遮蔽：四周边缘暗角，增加球体体积感 */
.tf-body::after {
  content: '';
  position: absolute;
  inset: 0;
  border-radius: inherit;
  background: radial-gradient(130% 100% at 50% 18%, transparent 52%, rgba(0, 0, 0, 0.12) 88%, rgba(0, 0, 0, 0.16) 100%);
  z-index: 1;
  pointer-events: none;
}
/* 顶部高光带（相机 accent 条） */
.tf-band {
  position: absolute;
  top: 0.085em;
  left: 0.13em;
  right: 0.13em;
  height: 0.075em;
  background: linear-gradient(90deg, transparent 3%, rgba(255, 255, 255, 0.62) 24%, rgba(255, 255, 255, 0.3) 56%, transparent 97%);
  border-radius: 0.06em;
  z-index: 3;
  pointer-events: none;
}
/* 顶部装饰点（玩具螺丝感） */
.tf-dot {
  position: absolute;
  top: 0.2em;
  width: 0.062em;
  height: 0.062em;
  background: color-mix(in srgb, var(--tf-dark) 65%, transparent);
  border-radius: 50%;
  box-shadow: inset 0 0.012em 0.02em rgba(255, 255, 255, 0.5);
  z-index: 3;
}
.tf-dot--l { left: 0.1em; }
.tf-dot--r { right: 0.1em; }
/* 眼睛：镜头感（深色外环 + 渐变瞳孔 + 高光点） */
.tf-eye {
  position: absolute;
  top: 0.31em;
  width: 0.22em;
  height: 0.22em;
  background:
    radial-gradient(circle at 30% 24%, #ffffff 0 15%, rgba(255, 255, 255, 0.9) 20%, var(--tf-eye) 36% 68%, #0d0f12 100%);
  border-radius: 50%;
  box-shadow:
    0 0 0 0.028em color-mix(in srgb, var(--tf-dark) 58%, #000),
    inset 0 0.045em 0.08em rgba(0, 0, 0, 0.35),
    inset 0 -0.03em 0.045em rgba(255, 255, 255, 0.14),
    0 0.045em 0.06em rgba(0, 0, 0, 0.25);
  z-index: 2;
}
.tf-eye--l { left: 0.17em; }
.tf-eye--r { right: 0.17em; }
/* 眉毛 */
.tf-brow { display: none; }
/* 嘴：深色块 + 内渐变 */
.tf-mouth {
  position: absolute;
  left: 50%;
  bottom: 0.18em;
  transform: translateX(-50%);
  width: 0.3em;
  height: 0.15em;
  background: radial-gradient(circle at 50% 28%, #1c2126 0%, var(--tf-mouth) 68%, #0a0c0e 100%);
  border-radius: 0.035em 0.035em 0.14em 0.14em;
  box-shadow:
    inset 0 0.045em 0.06em rgba(0, 0, 0, 0.5),
    inset 0 -0.02em 0.03em rgba(255, 255, 255, 0.1),
    0 0.02em 0.03em rgba(0, 0, 0, 0.18);
  z-index: 2;
}
/* 腮红 */
.tf-cheek {
  position: absolute;
  top: 0.5em;
  width: 0.14em;
  height: 0.09em;
  background: radial-gradient(circle, var(--tf-cheek) 0%, transparent 74%);
  box-shadow:
    inset 0 0 0.035em rgba(255, 255, 255, 0.35),
    0 0 0 0.014em color-mix(in srgb, var(--tf-dark) 22%, transparent);
  opacity: 0.9;
  z-index: 1;
}
.tf-cheek--l { left: 0.08em; }
.tf-cheek--r { right: 0.08em; }
.tf-extra { display: none; }

/* ===== 交互：hover 上浮轻转（elastic），按下回弹，选中弹出 ===== */
.toy-interactive { cursor: pointer; }
.toy-face { perspective: 3.2em; }
html:not(.reduce-motion) .toy-interactive:hover .tf-body {
  transform: translateY(-0.09em) rotateX(5deg) rotateY(-5deg) scale(1.04);
  box-shadow:
    0 0.2em 0 color-mix(in srgb, var(--tf-dark) 94%, #000),
    0 0.3em 0 -0.04em rgba(0, 0, 0, 0.08),
    0 0.62em 1.05em -0.3em rgba(31, 27, 38, 0.5),
    inset 0 0.1em 0.13em rgba(255, 255, 255, 0.38),
    inset 0 -0.07em 0.11em rgba(0, 0, 0, 0.14);
}
html:not(.reduce-motion) .toy-interactive:active .tf-body {
  transform: translateY(0) scale(0.93);
  box-shadow:
    0 0.06em 0 color-mix(in srgb, var(--tf-dark) 94%, #000),
    0 0.1em 0 -0.03em rgba(0, 0, 0, 0.08),
    0 0.24em 0.45em -0.22em rgba(31, 27, 38, 0.32),
    inset 0 0.1em 0.13em rgba(255, 255, 255, 0.38),
    inset 0 -0.07em 0.11em rgba(0, 0, 0, 0.14);
}
html:not(.reduce-motion) .toy-face.active .tf-body {
  transform: scale(1.16) rotate(3deg) rotateX(3deg) rotateY(-3deg);
  box-shadow:
    0 0.18em 0 color-mix(in srgb, var(--tf-dark) 94%, #000),
    0 0.28em 0 -0.04em rgba(0, 0, 0, 0.08),
    0 0.6em 1.05em -0.28em rgba(31, 27, 38, 0.48),
    inset 0 0.1em 0.13em rgba(255, 255, 255, 0.38),
    inset 0 -0.07em 0.11em rgba(0, 0, 0, 0.14);
}
@media (prefers-reduced-motion: reduce) {
  .tf-body { transition: none; }
  .toy-interactive:hover .tf-body,
  .toy-face.active .tf-body { transform: none; }
  .toy-face { perspective: none; }
}

/* ===== 表情库：心情五档 ===== */
/* 糟糕：灰蓝积木，泪滴 + 波浪嘴 */
.toy-mood_terrible { --tf-main: #95a5a6; --tf-dark: #778285; }
.toy-mood_terrible .tf-mouth {
  background: transparent;
  border: 0.04em solid var(--tf-mouth);
  border-top: none;
  border-radius: 0 0 0.18em 0.18em;
  box-shadow: none;
}
.toy-mood_terrible .tf-extra {
  display: block;
  position: absolute;
  left: 50%; top: 0.12em;
  width: 0.1em; height: 0.13em;
  transform: translateX(-50%);
  background: radial-gradient(circle at 50% 30%, #e6f4ff 0 28%, #74b9ff 42% 100%);
  border-radius: 50%;
  box-shadow: 0.05em 0.13em 0 -0.01em rgba(64, 114, 168, 0.5);
  z-index: 2;
  animation: tf-drip 1.6s ease-in-out infinite;
}
@keyframes tf-drip {
  0%, 60% { transform: translateX(-50%) translateY(0) scale(1); }
  80% { transform: translateX(-50%) translateY(0.11em) scale(0.94); }
  100% { transform: translateX(-50%) translateY(0) scale(1); }
}
/* 难过：天蓝耷拉眼 + 下弯嘴 + 泪滴 */
.toy-mood_sad { --tf-main: #8395a7; --tf-dark: #66788f; --tf-cheek: rgba(255, 255, 255, 0.5); }
.toy-mood_sad .tf-eye {
  height: 0.16em;
  transform: rotate(18deg);
}
.toy-mood_sad .tf-eye--r { transform: rotate(-18deg); }
.toy-mood_sad .tf-mouth {
  background: transparent;
  border: 0.04em solid var(--tf-mouth);
  border-top: none;
  border-radius: 0 0 0.18em 0.18em;
  box-shadow: none;
}
.toy-mood_sad .tf-extra {
  display: block;
  position: absolute;
  left: 0.15em; top: 0.45em;
  width: 0.08em; height: 0.11em;
  background: radial-gradient(circle at 50% 30%, #e6f4ff 0 28%, #74b9ff 42% 100%);
  border-radius: 50%;
  z-index: 2;
  animation: tf-drip 2s ease-in-out infinite;
}
/* 平静：黄圆眼 + 平嘴 */
.toy-mood_neutral { --tf-main: #00d2d3; --tf-dark: #01a3a4; --tf-cheek: rgba(255, 255, 255, 0.65); }
.toy-mood_neutral .tf-eye { width: 0.18em; height: 0.2em; }
.toy-mood_neutral .tf-mouth {
  width: 0.22em; height: 0.05em;
  border-radius: 0.05em;
}
/* 开心：橙弯眼 + 笑嘴 */
.toy-mood_good { --tf-main: #ff6b81; --tf-dark: #d6455a; }
.toy-mood_good .tf-eye {
  height: 0.11em;
  border-radius: 0 0 0.22em 0.22em;
  background: var(--tf-eye);
  box-shadow:
    0 0 0 0.028em color-mix(in srgb, var(--tf-dark) 58%, #000),
    0 0.045em 0.06em rgba(0, 0, 0, 0.28);
}
.toy-mood_good .tf-mouth {
  width: 0.32em; height: 0.16em;
  border-radius: 0.035em 0.035em 0.16em 0.16em;
}
.toy-mood_good .tf-cheek { opacity: 0.95; }
/* 幸福：粉星星眼 + 大笑嘴 + 腮红 */
.toy-mood_great { --tf-main: #ff4757; --tf-dark: #cc3643; --tf-cheek: rgba(255, 255, 255, 0.8); }
.toy-mood_great .tf-eye { background: transparent; box-shadow: none; }
.toy-mood_great .tf-eye::before {
  content: '';
  position: absolute;
  inset: 0;
  clip-path: polygon(50% 0%, 61% 39%, 100% 50%, 61% 61%, 50% 100%, 39% 61%, 0% 50%, 39% 39%);
  background: var(--tf-eye);
  filter: drop-shadow(0 0.02em 0.02em rgba(0, 0, 0, 0.25));
}
.toy-mood_great .tf-mouth {
  width: 0.36em; height: 0.19em;
  border-radius: 0.035em 0.035em 0.18em 0.18em;
}
.toy-mood_great .tf-cheek { opacity: 1; }

/* ===== 扩展表情库 ===== */
/* 眨眼 wink：橙底，单眼闭合 + 笑嘴 */
.toy-wink { --tf-main: #ff6b81; --tf-dark: #d6455a; }
.toy-wink .tf-eye--l {
  height: 0.1em;
  border-radius: 0.09em;
  background: var(--tf-eye);
  box-shadow:
    0 0 0 0.028em color-mix(in srgb, var(--tf-dark) 58%, #000),
    0 0.045em 0.06em rgba(0, 0, 0, 0.28);
}
.toy-wink .tf-mouth { width: 0.28em; height: 0.15em; border-radius: 0.035em 0.035em 0.15em 0.15em; }
/* 亲亲 kiss：粉底，嘟嘴 + 爱心 */
.toy-kiss { --tf-main: #ff6b81; --tf-dark: #d6455a; }
.toy-kiss .tf-eye { width: 0.18em; height: 0.18em; }
.toy-kiss .tf-mouth {
  width: 0.15em; height: 0.13em;
  border-radius: 50%;
}
.toy-kiss .tf-extra {
  display: block;
  position: absolute;
  right: 0.13em; top: 0.27em;
  width: 0.11em; height: 0.11em;
  background: #ff6b81;
  clip-path: polygon(50% 0%, 100% 38%, 82% 100%, 50% 72%, 18% 100%, 0% 38%);
  transform: rotate(-12deg);
  filter: drop-shadow(0 0.02em 0.02em rgba(0, 0, 0, 0.2));
  z-index: 2;
  animation: tf-beat 0.9s ease-in-out infinite;
}
@keyframes tf-beat {
  0%, 100% { transform: rotate(-12deg) scale(1); }
  30% { transform: rotate(-12deg) scale(1.22); }
}
/* 爱心眼 love：紫底，爱心眼 */
.toy-love { --tf-main: #ff4757; --tf-dark: #cc3643; --tf-cheek: rgba(255, 255, 255, 0.8); }
.toy-love .tf-eye { background: transparent; box-shadow: none; }
.toy-love .tf-eye::before {
  content: '';
  position: absolute;
  inset: 0;
  background: var(--tf-eye);
  clip-path: polygon(50% 0%, 100% 38%, 82% 100%, 50% 72%, 18% 100%, 0% 38%);
  animation: tf-beat 1.1s ease-in-out infinite;
}
.toy-love .tf-mouth { width: 0.28em; height: 0.14em; border-radius: 0.035em 0.035em 0.15em 0.15em; }
/* 害羞 shy：粉底，斜眼 + 重腮红 */
.toy-shy { --tf-main: #ff80ab; --tf-dark: #d8798f; --tf-cheek: #ff4757; }
.toy-shy .tf-eye {
  width: 0.16em; height: 0.16em;
  transform: rotate(10deg);
  opacity: 0.82;
}
.toy-shy .tf-eye--r { transform: rotate(-10deg); }
.toy-shy .tf-mouth { width: 0.18em; height: 0.1em; border-radius: 0.09em 0.09em 0.15em 0.15em; }
.toy-shy .tf-cheek { width: 0.16em; height: 0.11em; opacity: 1; top: 0.54em; box-shadow: none; }
/* 生气 angry：红底，挑眉 + 鼓腮 */
.toy-angry { --tf-main: #ff4757; --tf-dark: #cc3643; --tf-cheek: rgba(255, 255, 255, 0.55); }
.toy-angry .tf-brow {
  display: block;
  position: absolute;
  top: 0.24em;
  width: 0.17em; height: 0.038em;
  background: var(--tf-eye);
  border-radius: 0.04em;
  box-shadow: 0 0.02em 0.02em rgba(0, 0, 0, 0.2);
  z-index: 2;
}
.toy-angry .tf-brow--l { left: 0.16em; transform: rotate(24deg); }
.toy-angry .tf-brow--r { right: 0.16em; transform: rotate(-24deg); }
.toy-angry .tf-eye { width: 0.18em; height: 0.18em; top: 0.35em; }
.toy-angry .tf-mouth {
  width: 0.21em; height: 0.1em;
  background: transparent;
  border: 0.04em solid var(--tf-mouth);
  border-bottom: none;
  border-radius: 0.13em 0.13em 0 0;
  box-shadow: none;
}
.toy-angry .tf-cheek { opacity: 0.95; top: 0.54em; }
/* 吐舌 tongue：绿底，圆眼 + 吐舌 */
.toy-tongue { --tf-main: #00d2d3; --tf-dark: #01a3a4; }
.toy-tongue .tf-mouth { width: 0.22em; height: 0.1em; border-radius: 0.07em 0.07em 0.13em 0.13em; }
.toy-tongue .tf-extra {
  display: block;
  position: absolute;
  left: 50%; bottom: 0.06em;
  transform: translateX(-50%);
  width: 0.11em; height: 0.13em;
  background: linear-gradient(180deg, #ff8a9a 0%, #ff6b81 100%);
  border-radius: 0.035em 0.035em 0.11em 0.11em;
  box-shadow: inset 0 -0.03em 0.02em rgba(0, 0, 0, 0.12), 0 0.02em 0.03em rgba(0, 0, 0, 0.15);
  z-index: 2;
}
/* 大哭 cry：深蓝底，X 眼 + 大嘴 + 双泪 */
.toy-cry { --tf-main: #01a3a4; --tf-dark: #00797a; }
.toy-cry .tf-eye { background: transparent; box-shadow: none; }
.toy-cry .tf-eye::before {
  content: '';
  position: absolute;
  inset: 0;
  background: var(--tf-eye);
  clip-path: polygon(0 0, 40% 50%, 0 100%, 15% 100%, 50% 62%, 85% 100%, 100% 100%, 60% 50%, 100% 0, 85% 0, 50% 38%, 15% 0);
}
.toy-cry .tf-mouth {
  width: 0.26em; height: 0.15em;
  background: transparent;
  border: 0.04em solid var(--tf-mouth);
  border-top: none;
  border-radius: 0 0 0.16em 0.16em;
  box-shadow: none;
}
.toy-cry .tf-extra {
  display: block;
  position: absolute;
  left: 0.12em; top: 0.45em;
  width: 0.08em; height: 0.12em;
  background: radial-gradient(circle at 50% 30%, #e6f4ff 0 28%, #74b9ff 42% 100%);
  border-radius: 50%;
  z-index: 2;
  animation: tf-drip 1.2s ease-in-out infinite;
  box-shadow: 0.3em 0.09em 0 -0.02em rgba(64, 114, 168, 0.45);
}
/* 睡觉 sleep：紫底，闭合眼 + Zzz */
.toy-sleep { --tf-main: #f7f1e3; --tf-dark: #dcd2bd; }
.toy-sleep .tf-eye {
  height: 0.09em;
  border-radius: 0.07em;
  background: var(--tf-eye);
  box-shadow:
    0 0 0 0.028em color-mix(in srgb, var(--tf-dark) 58%, #000),
    0 0.045em 0.06em rgba(0, 0, 0, 0.28);
}
.toy-sleep .tf-mouth { width: 0.17em; height: 0.05em; border-radius: 0.05em; }
.toy-sleep .tf-extra {
  display: block;
  position: absolute;
  right: -0.17em; top: 0.1em;
  font-family: var(--font-mono, monospace);
  font-size: 0.26em;
  font-weight: 800;
  color: #01a3a4;
  line-height: 1;
  text-shadow: 0 0.02em 0.02em rgba(0, 0, 0, 0.12);
  z-index: 2;
}
.toy-sleep .tf-extra::after { content: 'Z'; margin-left: 0.28em; font-size: 0.8em; opacity: 0.6; }
/* 星星眼 star：青底（相机主色），星星眼 + 大笑 */
.toy-star { --tf-main: #00d2d3; --tf-dark: #01a3a4; }
.toy-star .tf-eye { background: transparent; box-shadow: none; }
.toy-star .tf-eye::before {
  content: '';
  position: absolute;
  inset: 0;
  clip-path: polygon(50% 0%, 61% 39%, 100% 50%, 61% 61%, 50% 100%, 39% 61%, 0% 50%, 39% 39%);
  background: var(--tf-eye);
  filter: drop-shadow(0 0.02em 0.02em rgba(0, 0, 0, 0.25));
}
.toy-star .tf-mouth { width: 0.34em; height: 0.19em; border-radius: 0.035em 0.035em 0.18em 0.18em; }
/* 大笑 grin：青柠底，弯眼大笑 + 白牙 */
.toy-grin { --tf-main: #fbc531; --tf-dark: #cf9d14; }
.toy-grin .tf-eye {
  height: 0.11em;
  border-radius: 0 0 0.22em 0.22em;
  background: var(--tf-eye);
  box-shadow:
    0 0 0 0.028em color-mix(in srgb, var(--tf-dark) 58%, #000),
    0 0.045em 0.06em rgba(0, 0, 0, 0.28);
}
.toy-grin .tf-mouth {
  width: 0.32em; height: 0.19em;
  border-radius: 0.035em 0.035em 0.16em 0.16em;
}
.toy-grin .tf-extra {
  display: block;
  position: absolute;
  left: 50%; bottom: 0.05em;
  transform: translateX(-50%);
  width: 0.09em; height: 0.065em;
  background: #fff;
  border-radius: 0.045em;
  opacity: 0.92;
  box-shadow: 0 0.015em 0.02em rgba(0, 0, 0, 0.12);
  z-index: 2;
}
</style>
