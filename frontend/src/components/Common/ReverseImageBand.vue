<script setup lang="ts">
/**
 * ReverseImageBand —— 反向图带（鼠标-lin/finesse 系「图片视觉效果」）
 *
 * 两行图片带：上行 translateX 向左（1.0X），下行反向向右（0.3X），速度差刻意拉开；
 * 悬停时两行图片分别 +8° / -8° 倾斜，并暂停滚动让倾斜可被看清（pauseOnHover）。
 *
 * 动效纪律（finesse-ui §7 / 项目全局）：
 *  - 只动 transform / opacity；will-change 仅挂在动画元素上。
 *  - 无缝循环：每个 track 内放两份相同内容，translateX 0 → -50% 即回到起点。
 *  - 尊重 html.reduce-motion 与系统 prefers-reduced-motion：冻结滚动并取消倾斜。
 *  - 装饰性重复内容对读屏无意义，整体 aria-hidden。
 */
import { computed, ref } from 'vue';

interface Tile {
  src?: string;
  alt: string;
  style?: string; // 占位渐变（无图时）
}

const props = withDefaults(
  defineProps<{
    images?: string[];
    alt?: string;
    durationFast?: number; // 快行（1.0X）整圈秒数
    speedRatio?: number; // 慢行速度 = durationFast / speedRatio（默认 0.3 → 0.3X）
    gap?: number;
    tileSize?: number;
    rotateOnHover?: boolean;
    pauseOnHover?: boolean;
    label?: string;
  }>(),
  {
    images: () => [],
    alt: '我们的回忆',
    durationFast: 32,
    speedRatio: 0.3,
    gap: 16,
    tileSize: 128,
    rotateOnHover: true,
    pauseOnHover: true,
    label: '',
  },
);

// 占位渐变：玫瑰 / 奶油 / 可可 三系交替，保证无图时图带依然好看
const PALETTE = [
  'linear-gradient(135deg, #ff6f7d 0%, #ff8893 100%)',
  'linear-gradient(135deg, #ffe9ec 0%, #ffd0d6 100%)',
  'linear-gradient(135deg, #7A6462 0%, #b89a9e 100%)',
  'linear-gradient(135deg, #E8EEF2 0%, #cfd9e0 100%)',
  'linear-gradient(135deg, #ff5e72 0%, #D88593 100%)',
  'linear-gradient(135deg, #fbf7f5 0%, #ffe9ec 100%)',
];

const failed = ref<Set<string>>(new Set());

function onImgError(src: string) {
  failed.value.add(src);
}

const rowSource = computed<Tile[]>(() => {
  const out: Tile[] = [];
  if (props.images && props.images.length > 0) {
    // 至少铺满 8 格，保证图带视觉饱满（内容会被复制两份做无缝循环）
    const base = props.images.slice();
    while (out.length < 8) out.push(...base.map((src) => ({ src, alt: props.alt })));
  } else {
    for (let i = 0; i < 8; i += 1) {
      out.push({ alt: props.alt, style: PALETTE[i % PALETTE.length] });
    }
  }
  return out.slice(0, Math.max(8, out.length));
});

const slowDuration = computed(() => Math.round(props.durationFast / props.speedRatio));

const tileStyle = computed(() => ({
  width: `${props.tileSize}px`,
  height: `${props.tileSize}px`,
  marginRight: `${props.gap}px`,
}));
</script>

<template>
  <section class="rev-band" aria-hidden="true">
    <p v-if="label" class="rev-label">{{ label }}</p>

    <div class="rev-row">
      <div class="rev-track fast" :style="{ '--rev-dur': durationFast + 's' }">
        <div class="rev-seg">
          <figure
            v-for="(t, i) in rowSource"
            :key="'fa' + i"
            class="rev-item"
            :style="tileStyle"
          >
            <img
              v-if="t.src && !failed.has(t.src)"
              :src="t.src"
              :alt="t.alt"
              loading="lazy"
              @error="onImgError(t.src!)"
            />
            <span v-else class="rev-ph" :style="{ background: t.style }">
              <svg viewBox="0 0 24 24" class="rev-heart" aria-hidden="true">
                <path
                  d="M12 21s-7.5-4.6-10-9.2C.3 8.4 2 5 5.4 5c2 0 3.3 1.1 4.1 2.3.8-1.2 2.1-2.3 4.1-2.3 3.4 0 5.1 3.4 3.4 6.8C19.5 16.4 12 21 12 21z"
                />
              </svg>
            </span>
          </figure>
        </div>
        <div class="rev-seg" aria-hidden="true">
          <figure
            v-for="(t, i) in rowSource"
            :key="'fb' + i"
            class="rev-item"
            :style="tileStyle"
          >
            <img
              v-if="t.src && !failed.has(t.src)"
              :src="t.src"
              :alt="t.alt"
              loading="lazy"
              @error="onImgError(t.src!)"
            />
            <span v-else class="rev-ph" :style="{ background: t.style }">
              <svg viewBox="0 0 24 24" class="rev-heart" aria-hidden="true">
                <path
                  d="M12 21s-7.5-4.6-10-9.2C.3 8.4 2 5 5.4 5c2 0 3.3 1.1 4.1 2.3.8-1.2 2.1-2.3 4.1-2.3 3.4 0 5.1 3.4 3.4 6.8C19.5 16.4 12 21 12 21z"
                />
              </svg>
            </span>
          </figure>
        </div>
      </div>
    </div>

    <div class="rev-row">
      <div class="rev-track slow" :style="{ '--rev-dur': slowDuration + 's' }">
        <div class="rev-seg">
          <figure
            v-for="(t, i) in rowSource"
            :key="'sa' + i"
            class="rev-item"
            :style="tileStyle"
          >
            <img
              v-if="t.src && !failed.has(t.src)"
              :src="t.src"
              :alt="t.alt"
              loading="lazy"
              @error="onImgError(t.src!)"
            />
            <span v-else class="rev-ph" :style="{ background: t.style }">
              <svg viewBox="0 0 24 24" class="rev-heart" aria-hidden="true">
                <path
                  d="M12 21s-7.5-4.6-10-9.2C.3 8.4 2 5 5.4 5c2 0 3.3 1.1 4.1 2.3.8-1.2 2.1-2.3 4.1-2.3 3.4 0 5.1 3.4 3.4 6.8C19.5 16.4 12 21 12 21z"
                />
              </svg>
            </span>
          </figure>
        </div>
        <div class="rev-seg" aria-hidden="true">
          <figure
            v-for="(t, i) in rowSource"
            :key="'sb' + i"
            class="rev-item"
            :style="tileStyle"
          >
            <img
              v-if="t.src && !failed.has(t.src)"
              :src="t.src"
              :alt="t.alt"
              loading="lazy"
              @error="onImgError(t.src!)"
            />
            <span v-else class="rev-ph" :style="{ background: t.style }">
              <svg viewBox="0 0 24 24" class="rev-heart" aria-hidden="true">
                <path
                  d="M12 21s-7.5-4.6-10-9.2C.3 8.4 2 5 5.4 5c2 0 3.3 1.1 4.1 2.3.8-1.2 2.1-2.3 4.1-2.3 3.4 0 5.1 3.4 3.4 6.8C19.5 16.4 12 21 12 21z"
                />
              </svg>
            </span>
          </figure>
        </div>
      </div>
    </div>
  </section>
</template>

<style scoped>
.rev-band {
  /* 玻璃浮层风格，与全站 love-card 同语汇 */
  background: var(--glass-surface, rgba(255, 255, 255, 0.72));
  -webkit-backdrop-filter: var(--glass-blur, blur(16px) saturate(180%));
  backdrop-filter: var(--glass-blur, blur(16px) saturate(180%));
  border: 1px solid var(--glass-border, rgba(255, 255, 255, 0.85));
  border-radius: var(--radius-xl, 20px);
  padding: 16px;
  box-shadow: var(--elev-2);
  overflow: hidden;
}

.rev-label {
  margin: 0 0 12px;
  font-family: var(--font-mono);
  font-size: 0.72rem;
  font-weight: 500;
  letter-spacing: 0.08em;
  text-transform: uppercase;
  color: var(--color-ink-3);
}

.rev-row {
  overflow: hidden;
  border-radius: var(--radius-lg, 16px);
}
.rev-row + .rev-row {
  margin-top: 16px;
}

.rev-track {
  display: flex;
  flex-wrap: nowrap;
  width: max-content;
  will-change: transform;
}
.rev-track.fast {
  animation: rev-left var(--rev-dur) linear infinite;
}
.rev-track.slow {
  animation: rev-right var(--rev-dur) linear infinite;
}

/* 段内横向排列；两段并排构成 -50% 无缝循环 */
.rev-seg {
  display: flex;
  flex-wrap: nowrap;
  flex: 0 0 auto;
}

/* 无缝循环：两份相同内容，位移 -50% 即回到起点 */
@keyframes rev-left {
  from { transform: translateX(0); }
  to { transform: translateX(-50%); }
}
@keyframes rev-right {
  from { transform: translateX(-50%); }
  to { transform: translateX(0); }
}

.rev-item {
  margin: 0;
  flex: 0 0 auto;
  border-radius: var(--radius-lg, 16px);
  overflow: hidden;
  box-shadow: var(--elev-1);
  border: 1px solid var(--glass-border, rgba(255, 255, 255, 0.85));
  transition: transform var(--dur-pop, 300ms) var(--ease-love, cubic-bezier(0.25, 0.1, 0.25, 1));
  will-change: transform;
}
.rev-item img,
.rev-ph {
  display: block;
  width: 100%;
  height: 100%;
  object-fit: cover;
}
.rev-ph {
  display: flex;
  align-items: center;
  justify-content: center;
}
.rev-heart {
  width: 38%;
  height: 38%;
  fill: rgba(255, 255, 255, 0.82);
  filter: drop-shadow(0 1px 2px rgba(122, 100, 98, 0.25));
}

/* 悬停：两行反向倾斜 ±8°（快行 +8 / 慢行 -8），并暂停滚动让倾斜可被看清 */
.rev-band:hover .rev-track.fast .rev-item { transform: rotate(8deg); }
.rev-band:hover .rev-track.slow .rev-item { transform: rotate(-8deg); }
.rev-band:hover .rev-track { animation-play-state: paused; }

/* 降级：应用内开关 或 系统偏好 设为 reduce 时，冻结滚动并取消倾斜 */
.reduce-motion .rev-track { animation: none !important; transform: none !important; }
.reduce-motion .rev-item { transition: none !important; }
.reduce-motion .rev-band:hover .rev-track.fast .rev-item,
.reduce-motion .rev-band:hover .rev-track.slow .rev-item { transform: none !important; }

@media (prefers-reduced-motion: reduce) {
  .rev-track { animation: none !important; transform: none !important; }
  .rev-item { transition: none !important; }
  .rev-band:hover .rev-track.fast .rev-item,
  .rev-band:hover .rev-track.slow .rev-item { transform: none !important; }
}
</style>
