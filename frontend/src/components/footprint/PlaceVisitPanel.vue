<template>
  <div class="place-panel">
    <!-- 隐私条：默认城市级 + 保留期可见，先告诉用户交出去的是什么 -->
    <section class="privacy-strip">
      <div class="privacy-title">📍 地点足迹 · 隐私优先</div>
      <div class="privacy-line">定位默认按「城市级」粗化后上传，原始坐标不会离开你的设备。</div>
      <div class="privacy-controls">
        <label>保留期
          <select v-model.number="retentionDays" @change="reload">
            <option :value="30">30 天</option>
            <option :value="90">90 天</option>
            <option :value="365">365 天（推荐）</option>
            <option :value="0">永久</option>
          </select>
        </label>
        <n-popconfirm positive-text="确认清除" negative-text="取消" @positive-click="purge">
          <template #trigger>
            <button class="ghost-btn danger" type="button">一键清除位置</button>
          </template>
          将清空所有足迹的坐标与地名，但保留标题和备注。此操作不可撤销。
        </n-popconfirm>
      </div>
    </section>

    <!-- 阶段二 3.3：会话级位置共享，默认关闭，与足迹隐私条同源说明 -->
    <LocationSharePanel />

    <section class="stats">
      <IndStatCard label="地点足迹" :value="stats.total" sub="处" />
      <IndStatCard label="到访城市" :value="stats.cities" sub="座" />
      <IndStatCard label="轨迹里程" :value="stats.distanceKm" sub="km（粗算）" />
    </section>

    <section class="head-row">
      <IndSectionTitle label="去过哪里" :led="true" />
      <div class="head-actions">
        <button class="ghost-btn" type="button" :class="{ on: geofence.enabled.value }" @click="toggleGeofence">
          {{ geofence.enabled.value ? '围栏提醒已开' : '开启围栏提醒' }}
        </button>
        <NeumorphGlowButton type="button" v-press-bounce @click="openAdd">＋ 定位打卡</NeumorphGlowButton>
      </div>
    </section>

    <div class="view-switch">
      <button type="button" :class="{ active: view === 'map' }" @click="view = 'map'">地图轨迹</button>
      <button type="button" :class="{ active: view === 'list' }" @click="view = 'list'">列表</button>
    </div>

    <PlaceMap v-if="view === 'map'" :visits="items" />

    <div v-else-if="items.length" class="visit-list">
      <article v-for="v in items" :key="v.id" class="visit-card love-card">
        <div class="visit-main">
          <div class="visit-title">{{ v.emoji || '📍' }} {{ v.title }}</div>
          <div v-if="v.placeName" class="visit-place">{{ v.placeName }}<span v-if="v.city"> · {{ v.city }}</span></div>
          <div class="visit-meta">
            {{ fmt(v.visitedAt) }} · 精度 {{ PRECISION_LABEL[v.precision] }}
            <template v-if="v.latitude != null && v.longitude != null"> · {{ v.latitude.toFixed(2) }}, {{ v.longitude.toFixed(2) }}</template>
            <template v-else> · 已清除坐标</template>
          </div>
          <div v-if="v.note" class="visit-note">{{ v.note }}</div>
        </div>
        <div class="visit-actions">
          <button type="button" class="mini-btn" @click="makeFence(v)">设围栏</button>
          <n-popconfirm positive-text="删除" negative-text="取消" @positive-click="remove(v)">
            <template #trigger><button type="button" class="mini-btn danger">删除</button></template>
            确定删除这条地点足迹吗？
          </n-popconfirm>
        </div>
      </article>
    </div>
    <IndEmpty v-else title="还没有地点足迹" desc="点「定位打卡」，记录你们一起去过的地方" />

    <div v-if="geofence.fences.value.length" class="fences">
      <div class="fences-title">已设围栏（仅存本机）</div>
      <div v-for="f in geofence.fences.value" :key="f.id" class="fence-chip">
        {{ f.name }} · {{ f.radiusM }}m
        <button type="button" @click="geofence.removeFence(f.id)">×</button>
      </div>
    </div>

    <LoveSheet v-model="showForm" title="定位打卡">
      <LoveInput v-model="form.title" label="名称" placeholder="例如：第一次一起看海" :maxlength="30" :counter="true" />
      <LoveInput v-model="form.placeName" label="地点名（可选）" placeholder="反地理编码失败时可手填" :maxlength="60" />
      <LoveInput v-model="form.city" label="城市（可选）" placeholder="例如：厦门" :maxlength="30" />
      <div class="precision-row">
        <label for="fp-precision">定位精度</label>
        <select id="fp-precision" v-model="form.precision">
          <option value="City">城市级（约 11km，推荐）</option>
          <option value="Coarse">粗略（约 111km）</option>
          <option value="Exact">精确（街道级，请谨慎）</option>
        </select>
      </div>
      <LoveTextarea v-model="form.note" label="备注" placeholder="那一天的故事…" :maxlength="300" />
      <div class="locate-line">
        <button type="button" class="ghost-btn" :disabled="locating" @click="locate">
          {{ locating ? '定位中…' : form.latitude == null ? '获取当前位置' : '重新定位' }}
        </button>
        <span v-if="form.latitude != null" class="coord">已粗化：{{ form.latitude.toFixed(2) }}, {{ form.longitude!.toFixed(2) }}</span>
        <span v-else class="coord muted">未获取坐标也可以手填一条回忆</span>
      </div>
      <template #footer>
        <LoveSaveBar :loading="submitting" save-text="保存" @cancel="showForm = false" @save="submit" />
      </template>
    </LoveSheet>
  </div>
</template>

<script setup lang="ts">
import { ref, onMounted } from 'vue';
import { NPopconfirm } from 'naive-ui';
import IndStatCard from '@/components/industrial/IndStatCard.vue';
import IndSectionTitle from '@/components/industrial/IndSectionTitle.vue';
import NeumorphGlowButton from '@/components/Common/NeumorphGlowButton.vue';
import IndEmpty from '@/components/industrial/IndEmpty.vue';
import { LoveSheet, LoveInput, LoveTextarea, LoveSaveBar } from '@/components/loveform';
import PlaceMap from '@/components/footprint/PlaceMap.vue';
import LocationSharePanel from '@/components/footprint/LocationSharePanel.vue';
import {
  listPlaceVisits, getPlaceVisitStats, createPlaceVisit,
  deletePlaceVisit, purgePlaceLocations,
} from '@/api/placeVisit';
import type { PlaceVisitDto, PlaceVisitStatsDto, LocationPrecision } from '@/types';
import { useModuleSync, overlaySyncMap } from '@/composables/useRealtime';
import { getCurrentPosition, obscureCoordinates, PRECISION_LABEL } from '@/utils/location';
import { useGeofence } from '@/composables/useGeofence';
import { feedback } from '@/utils/feedback';

const items = ref<PlaceVisitDto[]>([]);
const stats = ref<PlaceVisitStatsDto>({ total: 0, cities: 0, distanceKm: 0, withCoordinates: 0 });
const retentionDays = ref(365);
const view = ref<'map' | 'list'>('map');
const showForm = ref(false);
const submitting = ref(false);
const locating = ref(false);
const geofence = useGeofence();

const form = ref({
  title: '',
  placeName: '',
  city: '',
  note: '',
  precision: 'City' as LocationPrecision,
  latitude: null as number | null,
  longitude: null as number | null,
  accuracyM: null as number | null,
});

function fmt(iso: string) {
  const d = new Date(iso);
  return Number.isNaN(+d) ? '' : `${d.getFullYear()}/${d.getMonth() + 1}/${d.getDate()}`;
}

async function reload() {
  const [list, s] = await Promise.all([
    listPlaceVisits(retentionDays.value),
    getPlaceVisitStats(retentionDays.value),
  ]);
  items.value = list;
  stats.value = s;
}

function openAdd() {
  form.value = {
    title: '', placeName: '', city: '', note: '', precision: 'City',
    latitude: null, longitude: null, accuracyM: null,
  };
  showForm.value = true;
}

async function locate() {
  locating.value = true;
  try {
    const pos = await getCurrentPosition(form.value.precision === 'Exact');
    const coarse = obscureCoordinates(pos.latitude, pos.longitude, form.value.precision);
    form.value.latitude = coarse.latitude;
    form.value.longitude = coarse.longitude;
    form.value.accuracyM = pos.accuracyM;
    feedback.info('已获取位置，并按所选精度粗化');
  } catch (err) {
    feedback.warn(err instanceof Error ? err.message : '定位失败');
  } finally {
    locating.value = false;
  }
}

async function submit() {
  if (!form.value.title.trim()) return;
  submitting.value = true;
  try {
    // 前端粗化第一道，后端还会再粗化一次；双重保证用户选择的精度被尊重。
    let latitude = form.value.latitude;
    let longitude = form.value.longitude;
    if (latitude != null && longitude != null) {
      const coarse = obscureCoordinates(latitude, longitude, form.value.precision);
      latitude = coarse.latitude;
      longitude = coarse.longitude;
    }
    await createPlaceVisit({
      title: form.value.title.trim(),
      placeName: form.value.placeName.trim() || null,
      city: form.value.city.trim() || null,
      note: form.value.note.trim() || null,
      precision: form.value.precision,
      latitude, longitude,
      accuracyM: form.value.accuracyM ?? undefined,
    });
    feedback.created('地点足迹');
    showForm.value = false;
    await reload();
  } catch (err) {
    feedback.warn(err instanceof Error ? err.message : '保存失败');
  } finally {
    submitting.value = false;
  }
}

async function remove(v: PlaceVisitDto) {
  try {
    await deletePlaceVisit(v.id);
    items.value = items.value.filter((x) => x.id !== v.id);
    await reload();
  } catch (err) {
    feedback.warn(err instanceof Error ? err.message : '删除失败');
  }
}

async function purge() {
  try {
    const { cleared } = await purgePlaceLocations();
    feedback.info(`已清除 ${cleared} 条位置信息`);
    await reload();
  } catch (err) {
    feedback.warn(err instanceof Error ? err.message : '清除失败');
  }
}

async function toggleGeofence() {
  geofence.enabled.value = !geofence.enabled.value;
  feedback.info(geofence.enabled.value
    ? '围栏已开启：后台定位会增加耗电，仅在本机提醒'
    : '围栏已关闭');
}

function makeFence(v: PlaceVisitDto) {
  if (v.latitude == null || v.longitude == null) {
    feedback.warn('这条足迹没有坐标，无法设围栏');
    return;
  }
  geofence.addFence({
    id: `fence-${v.id}`,
    name: v.placeName || v.title,
    latitude: v.latitude,
    longitude: v.longitude,
    radiusM: 500,
  });
  feedback.info('围栏已保存到本机');
}

onMounted(async () => {
  await reload();
  // placevisit 广播：伴侣新增/清除足迹后双方地图同步。
  useModuleSync('placevisit', { items, getId: (v) => v.id, load: reload, map: overlaySyncMap });
});
</script>

<style scoped>
.place-panel { display: flex; flex-direction: column; gap: 12px; }
.privacy-strip {
  padding: 14px 16px; border-radius: calc(var(--radius-md) + 4px); border: 1px solid var(--color-border);
  background: color-mix(in srgb, var(--color-rose-soft) 40%, var(--color-surface));
}
.privacy-title { font-weight: 600; color: var(--color-ink); margin-bottom: 4px; }
.privacy-line { color: var(--color-ink-2); font-size: var(--text-sm); }
.privacy-controls { display: flex; flex-wrap: wrap; gap: 12px; align-items: center; margin-top: 10px; }
.privacy-controls label { color: var(--color-ink-2); font-size: var(--text-sm); }
select, .ghost-btn {
  border: 1px solid var(--color-border); background: var(--color-surface); color: var(--color-ink);
  border-radius: var(--radius-pill); padding: 6px 12px; cursor: pointer; font-size: var(--text-sm);
}
.ghost-btn.on { border-color: var(--color-rose); color: var(--color-rose-text); background: var(--color-rose-soft); }
.ghost-btn.danger, .mini-btn.danger { color: #b42318; }
.stats { display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px; }
.head-row { display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
.head-actions { display: flex; gap: 8px; }
.view-switch { display: inline-flex; gap: 4px; align-self: flex-start; padding: 4px; border-radius: var(--radius-pill); background: var(--color-surface-2); }
.view-switch button { border: 0; background: transparent; color: var(--color-ink-2); padding: 6px 14px; border-radius: var(--radius-pill); cursor: pointer; }
.view-switch button.active { background: var(--color-surface); color: var(--color-rose-text); box-shadow: var(--shadow-card); }
.visit-list { display: grid; gap: 10px; }
.visit-card { display: flex; justify-content: space-between; gap: 12px; padding: 14px; border-radius: calc(var(--radius-md) + 4px); }
.visit-title { font-weight: 600; color: var(--color-ink); }
.visit-place { color: var(--color-ink-2); margin-top: 2px; }
.visit-meta { color: var(--color-ink-3); font-size: var(--text-xs); margin-top: 6px; }
.visit-note { color: var(--color-ink-2); margin-top: 6px; }
.visit-actions { display: flex; flex-direction: column; gap: 6px; }
.mini-btn { border: 1px solid var(--color-border); background: var(--color-surface); color: var(--color-ink-2); border-radius: calc(var(--radius-md) - 2px); padding: 4px 10px; cursor: pointer; font-size: var(--text-xs); }
.fences { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
.fences-title { color: var(--color-ink-3); font-size: var(--text-xs); }
.fence-chip { display: inline-flex; gap: 6px; align-items: center; padding: 4px 10px; border-radius: var(--radius-pill); background: var(--color-surface-2); color: var(--color-ink-2); font-size: var(--text-xs); }
.fence-chip button { border: 0; background: transparent; cursor: pointer; color: var(--color-ink-3); }
.precision-row { display: flex; flex-direction: column; gap: 6px; margin: 10px 0; color: var(--color-ink-2); font-size: var(--text-sm); }
.precision-row select { border-radius: var(--radius-md); padding: 10px; }
.locate-line { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; margin: 8px 0; }
.coord { color: var(--color-ink-2); font-size: var(--text-xs); }
.coord.muted { color: var(--color-ink-3); }
@media (max-width: 600px) { .stats { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
</style>
