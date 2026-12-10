<template>
  <div
    ref="rootEl"
    class="ag"
    :class="{ 'ag--vertical': vertical, [className]: !!className }"
    :style="rootStyle"
    role="list"
    :aria-label="ariaLabel"
  >
    <div
      v-for="(item, i) in items"
      :key="i"
      :ref="setPanelEl(i)"
      class="ag-panel"
      :class="{ 'ag-panel--active': active === i }"
      :style="{ borderRadius: `${radius}px` }"
      role="listitem"
      tabindex="0"
      :aria-current="active === i ? 'true' : undefined"
      :aria-label="item.label"
      @mouseenter="handleEnter(i)"
      @focus="active = i"
      @click="handleClick(i)"
      @keydown="handleKeyDown(i, $event)"
    >
      <span class="ag-frame">
        <span class="ag-media" :ref="setMediaEl(i)">
          <img :src="item.image" :alt="item.alt || item.label || ''" draggable="false" loading="lazy" />
        </span>
        <span class="ag-overlay" aria-hidden="true" />
      </span>
      <span v-if="showLabels" class="ag-label" aria-hidden="true">
        <span class="ag-bar" :ref="setBarEl(i)" />
        <span class="ag-text" :ref="setTextEl(i)">{{ item.label }}</span>
      </span>
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, computed, onMounted, onBeforeUnmount, watch } from 'vue';
import { gsap } from 'gsap';
import { useSettingStore } from '@/store/settingStore';

export interface GalleryItem {
  image: string;
  label: string;
  alt?: string;
}

const props = withDefaults(
  defineProps<{
    items: GalleryItem[];
    defaultIndex?: number;
    accentColor?: string;
    overlayColor?: string;
    textColor?: string;
    height?: number;
    gap?: number;
    radius?: number;
    expandRatio?: number;
    orientation?: 'horizontal' | 'vertical';
    duration?: number;
    ease?: string;
    parallax?: number;
    tilt?: number;
    stagger?: number;
    trigger?: 'hover' | 'click';
    showLabels?: boolean;
    grayscale?: boolean;
    ariaLabel?: string;
    className?: string;
  }>(),
  {
    defaultIndex: 2,
    accentColor: '#FF6F7D',
    overlayColor: '#241117',
    textColor: '#ffffff',
    height: 340,
    gap: 8,
    radius: 14,
    expandRatio: 0.52,
    orientation: 'horizontal',
    duration: 0.55,
    ease: 'power3.out',
    parallax: 0.5,
    tilt: 6,
    stagger: 0.06,
    trigger: 'hover',
    showLabels: true,
    grayscale: true,
    ariaLabel: '回忆精选画廊',
    className: '',
  },
);

const emit = defineEmits<{ (e: 'open', item: GalleryItem): void }>();

const setting = useSettingStore();

const rootEl = ref<HTMLElement | null>(null);
const panelEls: HTMLElement[] = [];
const mediaEls: HTMLElement[] = [];
const barEls: HTMLElement[] = [];
const textEls: HTMLElement[] = [];

const setPanelEl = (i: number) => (el: unknown) => { if (el) panelEls[i] = el as HTMLElement; };
const setMediaEl = (i: number) => (el: unknown) => { if (el) mediaEls[i] = el as HTMLElement; };
const setBarEl = (i: number) => (el: unknown) => { if (el) barEls[i] = el as HTMLElement; };
const setTextEl = (i: number) => (el: unknown) => { if (el) textEls[i] = el as HTMLElement; };

const vertical = computed(() => props.orientation === 'vertical');
const count = computed(() => props.items.length);

const clampN = (v: number, min: number, max: number) => Math.min(Math.max(v, min), max);

const active = ref(clampN(props.defaultIndex, 0, Math.max(0, props.items.length - 1)));

watch(
  () => props.items.length,
  (n) => { active.value = clampN(active.value, 0, Math.max(0, n - 1)); },
);

const rootStyle = computed<Record<string, string>>(() => ({
  '--ag-accent': props.accentColor,
  '--ag-overlay': props.overlayColor,
  '--ag-text': props.textColor,
  '--ag-gap': `${props.gap}px`,
  '--ag-radius': `${props.radius}px`,
  height: vertical.value ? `${Math.round(props.height * 1.6)}px` : `${props.height}px`,
}));

const mediaSizeRef = ref(320);
let firstRun = true;
let tl: gsap.core.Timeline | null = null;

function applyLayout(animate: boolean) {
  const panels = panelEls;
  if (!panels.length) return;
  const r = clampN(props.expandRatio, 0.2, 0.9);
  const grow = count.value > 1 ? (r * (count.value - 1)) / (1 - r) : 1;
  const mediaSize = mediaSizeRef.value;
  tl?.kill();
  const dur = animate && !setting.reduceMotion ? props.duration : 0;
  const ease = props.ease;
  const useAnim = dur > 0;
  // 首帧 / prefers-reduced-motion 直接落最终样式（不走 GSAP tween：duration:0 的
  // tween 依赖下一 tick 才 render，被后续 applyLayout kill 后会丢，导致首帧不展开）
  const setFinal = (panel: HTMLElement, media: HTMLElement | null, bar: HTMLElement | null, text: HTMLElement | null, isActive: boolean, i: number) => {
    const rot = isActive ? 0 : i < active.value ? props.tilt : -props.tilt;
    const shift = clampN(active.value - i, -1.5, 1.5) * props.parallax * mediaSize * 0.06;
    panel.style.flexGrow = isActive ? String(grow) : '1';
    panel.style.transform = vertical.value
      ? rot === 0 ? 'none' : `rotateX(${-rot}deg)`
      : rot === 0 ? 'none' : `rotateY(${rot}deg)`;
    if (media) {
      const gray = props.grayscale ? (isActive ? 0 : 1) : 0;
      media.style.transform = vertical.value
        ? `translate(-50%, -50%) translateY(${isActive ? 0 : shift}px)`
        : `translate(-50%, -50%) translateX(${isActive ? 0 : shift}px)`;
      media.style.setProperty('--ag-gray', String(gray));
      media.style.setProperty('--ag-dim', isActive ? '0' : '0.35');
    }
    if (props.showLabels && bar && text) {
      bar.style.opacity = isActive ? '1' : '0';
      text.style.opacity = isActive ? '1' : '0';
      text.style.transform = isActive ? 'none' : 'translateX(-14px)';
    }
  };
  const tlNext = gsap.timeline();
  panels.forEach((panel, i) => {
    if (!panel) return;
    const isActive = active.value === i;
    const media = mediaEls[i];
    const bar = barEls[i];
    const text = textEls[i];
    if (!useAnim) {
      setFinal(panel, media, bar, text, isActive, i);
      return;
    }
    // 动画帧走 GSAP（依赖已锁定 3.12.5 —— 3.15 在此 WebView
    // 对 flex-grow/CSS 变量/transform 的插值写入失效，3.12.5 实测正常）
    const rot = isActive ? 0 : i < active.value ? props.tilt : -props.tilt;
    const rotProp = vertical.value ? { rotateX: -rot } : { rotateY: rot };
    tlNext.to(panel, { flexGrow: isActive ? grow : 1, ...rotProp, duration: dur, ease }, 0);
    if (media) {
      const drift = clampN(active.value - i, -1.5, 1.5);
      const shift = drift * props.parallax * mediaSize * 0.06;
      const gray = props.grayscale ? (isActive ? 0 : 1) : 0;
      tlNext.to(
        media,
        {
          xPercent: -50,
          yPercent: -50,
          x: vertical.value ? 0 : isActive ? 0 : shift,
          y: vertical.value ? (isActive ? 0 : shift) : 0,
          '--ag-gray': gray,
          '--ag-dim': isActive ? 0 : 0.35,
          duration: dur,
          ease,
        },
        0,
      );
    }
    if (props.showLabels && bar && text) {
      if (isActive) {
        tlNext.to(
          [bar, text],
          { opacity: 1, x: 0, duration: dur, ease, stagger: setting.reduceMotion ? 0 : props.stagger },
          0,
        );
      } else {
        tlNext.to([bar, text], { opacity: 0, x: -14, duration: dur * 0.6, ease }, 0);
      }
    }
  });
  tl = tlNext;
}

function measure() {
  const el = rootEl.value;
  if (!el) return;
  const rect = el.getBoundingClientRect();
  const total = vertical.value ? rect.height : rect.width;
  const usable = Math.max(total - props.gap * (count.value - 1), 120);
  const size = Math.max(140, usable * clampN(props.expandRatio, 0.2, 0.9) * 1.22);
  // 尺寸未变时跳过：flexGrow 动画导致的面板内部变化会触发 ResizeObserver，
  // 若每次都重跑 applyLayout 会 kill 掉进行中的 tween 再重启，动画永远停在中间态。
  if (size === mediaSizeRef.value) return;
  mediaSizeRef.value = size;
  el.style.setProperty('--ag-media-size', `${size}px`);
  applyLayout(!firstRun);
}

let ro: ResizeObserver | null = null;

onMounted(() => {
  measure();
  ro = new ResizeObserver(measure);
  if (rootEl.value) ro.observe(rootEl.value);
});

onBeforeUnmount(() => {
  ro?.disconnect();
  tl?.kill();
});

watch(
  () => [
    active.value,
    props.items,
    props.expandRatio,
    props.duration,
    props.ease,
    props.parallax,
    props.tilt,
    props.grayscale,
    props.showLabels,
    props.stagger,
    vertical.value,
    setting.reduceMotion,
  ],
  () => {
    // flush: 'post' —— 等 v-for 面板渲染完成后再布局，
    // 否则 items 异步到达时 panelEls 仍为空、applyLayout 空转（flexGrow 停留在 CSS 默认 1）。
    // 面板为空时不动 firstRun：保留"首帧"标记给 onMounted 的 measure 走同步 setFinal，
    // 让首帧展开不依赖 rAF（页面在后台时 GSAP ticker 暂停，tween 不会 render）。
    if (!panelEls.length) return;
    applyLayout(!firstRun);
    firstRun = false;
  },
  { immediate: true, flush: 'post' },
);

function handleEnter(i: number) {
  if (props.trigger === 'hover') active.value = i;
}

function handleClick(i: number) {
  if (props.trigger === 'click' || i !== active.value) {
    active.value = i;
    return;
  }
  emit('open', props.items[i]);
}

function handleKeyDown(i: number, e: KeyboardEvent) {
  if (e.key === 'ArrowRight' || e.key === 'ArrowDown') {
    e.preventDefault();
    active.value = (i + 1) % count.value;
  } else if (e.key === 'ArrowLeft' || e.key === 'ArrowUp') {
    e.preventDefault();
    active.value = (i - 1 + count.value) % count.value;
  } else if (e.key === 'Enter' || e.key === ' ') {
    e.preventDefault();
    if (active.value === i) emit('open', props.items[i]);
    else active.value = i;
  }
}
</script>

<style scoped>
.ag {
  --ag-accent: #ff6f7d;
  --ag-overlay: #241117;
  --ag-text: #ffffff;
  --ag-gap: 8px;
  --ag-radius: 14px;
  --ag-media-size: 320px;
  display: flex;
  flex-direction: row;
  gap: var(--ag-gap);
  width: 100%;
  max-width: 100%;
  perspective: 1400px;
  perspective-origin: 50% 50%;
}
.ag--vertical {
  flex-direction: column;
}
.ag-panel {
  position: relative;
  flex: 1 1 0;
  min-width: 0;
  min-height: 0;
  overflow: hidden;
  border-radius: var(--ag-radius);
  cursor: pointer;
  display: block;
  text-decoration: none;
  outline: none;
  transform-style: preserve-3d;
  transform-origin: center center;
  background: #1a1115;
  box-shadow: var(--elev-2);
  /* flex-grow 由 JS 直接设置（此 WebView 对 flex-grow 的 GSAP 插值与 CSS transition
     均不生效：前者 inline 不更新、后者 computed 卡起点），因此不声明过渡；
     动效由 transform/滤镜/标签的 GSAP 动画承担 */
  will-change: flex-grow, transform;
  -webkit-tap-highlight-color: transparent;
}
.ag-panel:focus-visible {
  box-shadow:
    0 0 0 2px var(--ag-accent),
    var(--elev-2);
}
.ag-frame {
  position: absolute;
  inset: 0;
  overflow: hidden;
  border-radius: inherit;
}
.ag-media {
  --ag-gray: 1;
  --ag-dim: 0.35;
  position: absolute;
  top: 50%;
  left: 50%;
  width: var(--ag-media-size);
  height: 100%;
  filter: grayscale(var(--ag-gray));
  will-change: transform, filter;
}
.ag--vertical .ag-media {
  width: 100%;
  height: var(--ag-media-size);
}
.ag-media img {
  width: 100%;
  height: 100%;
  object-fit: cover;
  display: block;
  user-select: none;
  -webkit-user-drag: none;
}
.ag-overlay {
  position: absolute;
  inset: 0;
  pointer-events: none;
  background:
    linear-gradient(180deg, transparent 45%, color-mix(in srgb, var(--ag-overlay) 78%, transparent) 100%),
    color-mix(in srgb, var(--ag-overlay) calc(var(--ag-dim, 0.35) * 100%), transparent);
}
.ag-label {
  position: absolute;
  left: 20px;
  bottom: 20px;
  right: 20px;
  display: flex;
  align-items: center;
  gap: 12px;
  pointer-events: none;
  z-index: 2;
}
.ag-bar {
  flex: 0 0 auto;
  width: 3px;
  height: 26px;
  border-radius: 3px;
  background: var(--ag-accent);
  opacity: 0;
  box-shadow: 0 0 12px color-mix(in srgb, var(--ag-accent) 60%, transparent);
}
.ag-text {
  color: var(--ag-text);
  font-family: inherit;
  font-weight: 600;
  font-size: clamp(0.9rem, 1.3vw, 1.15rem);
  letter-spacing: 0.01em;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
  opacity: 0;
  text-shadow: 0 2px 14px rgba(0, 0, 0, 0.55);
}
/* 全局减弱动效：GSAP 动画已由 settingStore 收敛为瞬时（dur=0），
   此处去掉 will-change，避免常驻合成层 */
.reduce-motion .ag-panel,
.reduce-motion .ag-media {
  will-change: auto;
}
@media (max-width: 520px) {
  .ag {
    flex-direction: column;
    perspective: none;
    height: auto !important;
  }
  .ag-panel {
    min-height: 84px;
    transform: none !important;
  }
  .ag .ag-media {
    width: 100%;
    height: var(--ag-media-size);
  }
}
</style>
