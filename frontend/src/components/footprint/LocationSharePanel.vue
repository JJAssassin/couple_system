<template>
  <section class="share-panel love-card">
    <div class="share-head">
      <div>
        <div class="share-title">一起回家 · 会话级位置共享</div>
        <div class="share-sub">默认关闭；开启后仅在你设定的时长内向 TA 显示城市级位置，随时可停。</div>
      </div>
      <span class="status" :class="{ on: !!session }">{{ session ? '共享中' : '未开启' }}</span>
    </div>

    <div v-if="session" class="running">
      <div class="meta">{{ PRECISION_LABEL[session.precision] }} · 剩余 {{ remaining }} 分钟</div>
      <div v-if="session.label" class="meta">{{ session.label }}</div>
      <div class="actions">
        <NeumorphGlowButton type="button" @click="stop">立即停止</NeumorphGlowButton>
        <NeumorphGlowButton type="button" @click="say('arrive')">我到了</NeumorphGlowButton>
        <NeumorphGlowButton type="button" @click="say('leave')">我出发了</NeumorphGlowButton>
      </div>
    </div>

    <div v-else class="setup">
      <label>时长
        <select v-model.number="minutes">
          <option :value="15">15 分钟</option>
          <option :value="30">30 分钟</option>
          <option :value="60">60 分钟</option>
          <option :value="120">120 分钟</option>
        </select>
      </label>
      <label>精度
        <select v-model="precision">
          <option value="City">城市级（推荐）</option>
          <option value="Coarse">粗略（约 111km）</option>
          <option value="Exact">精确（仅你主动选择时）</option>
        </select>
      </label>
      <label class="check"><input v-model="headingHome" type="checkbox" /> 开启「一起回家」状态</label>
      <NeumorphGlowButton type="button" :disabled="starting" @click="start">
        {{ starting ? '正在定位…' : '显式开启共享' }}
      </NeumorphGlowButton>
    </div>

    <p v-if="error" class="error" role="alert">{{ error }}</p>
    <p class="privacy-note">不会静默后台上报：关闭页面或到点后即不再上报位置。</p>
  </section>
</template>

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue';
import NeumorphGlowButton from '@/components/Common/NeumorphGlowButton.vue';
import {
  getLocationShare,
  notifyGeofence,
  startLocationShare,
  stopLocationShare,
  type LocationShareDto,
} from '@/api/locationShare';
import { getCurrentPosition, PRECISION_LABEL } from '@/utils/location';
import { useRealtime } from '@/composables/useRealtime';
import type { LocationPrecision } from '@/types';

const { onServerEvent } = useRealtime();

const session = ref<LocationShareDto | null>(null);
const minutes = ref(30);
const precision = ref<LocationPrecision>('City');
const headingHome = ref(false);
const starting = ref(false);
const error = ref('');

const remaining = computed(() => {
  if (!session.value) return 0;
  return Math.max(0, Math.ceil((new Date(session.value.expiresAt).getTime() - Date.now()) / 60000));
});

onMounted(async () => {
  try {
    session.value = await getLocationShare();
  } catch {
    session.value = null;
  }
  onServerEvent('LocationShare', (payload: { status?: string; dto?: LocationShareDto }) => {
    session.value = payload?.status === 'stopped' ? null : (payload?.dto ?? null);
  });
});

async function start() {
  starting.value = true;
  error.value = '';
  try {
    const pos = await getCurrentPosition(precision.value === 'Exact');
    session.value = await startLocationShare({
      minutes: minutes.value,
      latitude: pos.latitude,
      longitude: pos.longitude,
      precision: precision.value,
      isHeadingHome: headingHome.value,
    });
  } catch (err) {
    error.value = err instanceof Error ? err.message : '开启失败，请稍后再试';
  } finally {
    starting.value = false;
  }
}

async function stop() {
  await stopLocationShare();
  session.value = null;
}

async function say(kind: 'arrive' | 'leave') {
  error.value = '';
  try {
    await notifyGeofence(kind, session.value?.label ?? '约会地点');
  } catch {
    error.value = '提醒发送失败，但位置共享仍在继续';
  }
}
</script>

<style scoped>
.share-panel {
  padding: var(--space-5);
  margin-bottom: var(--space-5);
}
.share-head {
  display: flex;
  align-items: flex-start;
  justify-content: space-between;
  gap: var(--space-3);
}
.share-title { font-weight: 700; color: var(--color-ink); }
.share-sub { margin-top: var(--space-1); color: var(--color-ink-2); font-size: var(--text-xs); }
.status {
  padding: var(--space-1) var(--space-3);
  border-radius: var(--radius-pill);
  background: var(--color-mist);
  color: var(--color-ink-2);
  font-size: var(--text-2xs);
}
.status.on { background: var(--color-status-success); color: var(--color-on-primary); }
.setup,
.running { display: flex; flex-wrap: wrap; align-items: center; gap: var(--space-3); margin-top: var(--space-4); }
.setup label { color: var(--color-ink-2); font-size: var(--text-xs); }
.setup select {
  margin-left: var(--space-1);
  padding: var(--space-1) var(--space-2);
  border-radius: var(--radius-md);
  border: 1px solid var(--color-border);
  background: var(--color-surface);
  color: var(--color-ink);
}
.check { display: inline-flex; align-items: center; gap: var(--space-1); }
.actions { display: inline-flex; flex-wrap: wrap; gap: var(--space-2); }
.meta { color: var(--color-ink-2); font-size: var(--text-xs); }
.privacy-note { margin-top: var(--space-3); color: var(--color-ink-3); font-size: var(--text-2xs); }
.error { margin-top: var(--space-3); color: var(--color-rose-deep); font-size: var(--text-xs); }
</style>
