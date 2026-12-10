<template>
  <div class="place-map-wrap">
    <div ref="mapEl" class="place-map" />
    <div v-if="message" class="map-hint">{{ message }}</div>
    <div v-else-if="points.length === 0" class="map-hint">还没有带坐标的足迹，先去打一个卡吧 📍</div>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch } from 'vue';
import type { PlaceVisitDto } from '@/types';
import { haversineKm } from '@/utils/location';
import { resolveTMapConfig } from '@/utils/tmapConfig';

const props = defineProps<{ visits: PlaceVisitDto[] }>();

interface MapPoint { lat: number; lng: number; title: string; id: string }

/** 按时间排序后做简单距离聚类（<500m 合并），避免密集打卡把地图糊成一团。 */
const points = computed<MapPoint[]>(() => {
  const sorted = [...props.visits]
    .filter((v) => typeof v.latitude === 'number' && typeof v.longitude === 'number')
    .sort((a, b) => +new Date(a.visitedAt) - +new Date(b.visitedAt));
  const merged: MapPoint[] = [];
  for (const v of sorted) {
    const lat = v.latitude!;
    const lng = v.longitude!;
    const near = merged.find((p) => haversineKm(p.lat, p.lng, lat, lng) < 0.5);
    if (near) continue;
    merged.push({ id: String(v.id), lat, lng, title: v.placeName || v.title || '足迹' });
  }
  return merged;
});

const mapEl = ref<HTMLElement>();
const message = ref('');
let map: { destroy(): void } | null = null;
let sdkPromise: Promise<void> | null = null;

// 腾讯地图 GL JS：优先走服务器端代理（前端零 Key）；WorkBuddy 预览由运行时替换占位符；
// 仅在显式配置 VITE_TMAP_KEY 时才退化为前端 Key 模式。绝不把可用 Key 硬编码进源码。

type TMapCtor = new (el: HTMLElement, opts: Record<string, unknown>) => {
  destroy(): void;
};

interface TMapGlobal {
  Map: TMapCtor;
  LatLng: new (lat: number, lng: number) => unknown;
  MarkerStyle: new (opts: Record<string, unknown>) => unknown;
  MultiMarker: new (opts: Record<string, unknown>) => unknown;
  PolylineStyle: new (opts: Record<string, unknown>) => unknown;
  MultiPolyline: new (opts: Record<string, unknown>) => unknown;
}

function loadSdk(): Promise<void> {
  if (sdkPromise) return sdkPromise;
  sdkPromise = new Promise<void>((resolve, reject) => {
    const w = window as unknown as {
      TMap?: TMapGlobal;
      _TMapSecurityConfig?: { serviceHost?: string };
    };
    if (w.TMap) { resolve(); return; }

    const config = resolveTMapConfig({
      envServiceHost: import.meta.env.VITE_TMAP_SERVICE_HOST as string | undefined,
      envKey: import.meta.env.VITE_TMAP_KEY as string | undefined,
      pageServiceHost: w._TMapSecurityConfig?.serviceHost,
    });

    if (config.mode === 'unconfigured') {
      reject(new Error(config.message));
      return;
    }
    if (config.mode === 'proxy') {
      w._TMapSecurityConfig = { ...(w._TMapSecurityConfig ?? {}), serviceHost: config.serviceHost };
    } else {
      delete w._TMapSecurityConfig;
    }

    const script = document.createElement('script');
    const keyParam = config.mode === 'key' ? `&key=${encodeURIComponent(config.key)}` : '';
    script.src = `https://map.qq.com/api/gljs?v=1.exp&libraries=service${keyParam}`;
    script.async = true;
    script.onload = () => resolve();
    script.onerror = () => reject(new Error('腾讯地图 SDK 加载失败'));
    document.head.appendChild(script);
  }).catch((err: unknown): never => {
    sdkPromise = null;
    throw err;
  });
  return sdkPromise;
}

const PIN_SVG = 'data:image/svg+xml,' + encodeURIComponent(
  '<svg xmlns="http://www.w3.org/2000/svg" width="26" height="34" viewBox="0 0 26 34">' +
  '<path d="M13 1a11 11 0 0 0-11 11c0 8 11 21 11 21s11-13 11-21A11 11 0 0 0 13 1z" fill="#ff6f7d" stroke="#fff" stroke-width="2"/>' +
  '<circle cx="13" cy="12" r="4" fill="#fff"/></svg>',
);

async function render() {
  const el = mapEl.value;
  if (!el) return;
  try { await loadSdk(); } catch (err) { message.value = err instanceof Error ? err.message : '地图加载失败'; return; }
  const TMap = (window as unknown as { TMap?: TMapGlobal }).TMap;
  if (!TMap) { message.value = '地图 SDK 未就绪'; return; }

  map?.destroy();
  map = null;
  const first = points.value[0];
  map = new TMap.Map(el, {
    zoom: 12,
    center: new TMap.LatLng(first?.lat ?? 39.984104, first?.lng ?? 116.307503),
  });
  if (!first) return;

  // 图层类带 Multi 前缀，样式类不带；官方 GL JS 命名规则。
  new TMap.MultiMarker({
    map,
    styles: { pin: new TMap.MarkerStyle({ width: 26, height: 34, src: PIN_SVG, anchor: { x: 13, y: 34 } }) },
    geometries: points.value.map((p) => ({
      id: p.id, styleId: 'pin', position: new TMap.LatLng(p.lat, p.lng), properties: { title: p.title },
    })),
  });
  if (points.value.length > 1) {
    new TMap.MultiPolyline({
      map,
      styles: {
        track: new TMap.PolylineStyle({ color: '#ff6f7d', width: 4, borderWidth: 1, borderColor: '#ffffff', lineCap: 'round' }),
      },
      geometries: [{
        id: 'track',
        styleId: 'track',
        paths: points.value.map((p) => new TMap.LatLng(p.lat, p.lng)),
      }],
    });
  }
}

onMounted(() => { void render(); });
watch(points, () => { void render(); });
onUnmounted(() => { map?.destroy(); map = null; });
</script>

<style scoped>
.place-map-wrap { position: relative; }
/* 容器必须有固定高度，否则 flex 布局下腾讯地图不渲染。 */
.place-map { width: 100%; height: 360px; border-radius: var(--radius-lg); overflow: hidden; background: var(--color-surface-2); }
.map-hint {
  position: absolute; inset: 0; display: grid; place-items: center; padding: 24px;
  text-align: center; color: var(--color-ink-2); font-size: var(--text-sm);
  background: var(--color-surface-2); border-radius: var(--radius-lg); border: 1px dashed var(--color-border);
}
</style>
