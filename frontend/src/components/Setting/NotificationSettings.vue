<template>
  <section class="block love-card notify-block">
    <IndSectionTitle label="通知设置" :led="true" />
    <p class="sub-text">
      控制 TA 的动态如何提醒你。关闭推送不会丢失消息 —— 所有通知仍会保留在「消息」里。
    </p>

    <div v-if="loading" class="loading-hint">正在读取通知设置…</div>

    <template v-else>
      <!-- 总开关 -->
      <div class="row">
        <div class="row-text">
          <span class="row-title">推送通知</span>
          <span class="row-sub">TA 写日记、评论、完成愿望时，在锁屏提醒你</span>
        </div>
        <LoveToggle :model-value="pref.pushEnabled" aria-label="推送通知开关"
          @update:model-value="onToggle('push', $event)" />
      </div>

      <div class="row">
        <div class="row-text">
          <span class="row-title">邮件提醒</span>
          <span class="row-sub">纪念日等重要提醒同时发到邮箱</span>
        </div>
        <LoveToggle :model-value="pref.emailEnabled" aria-label="邮件提醒开关"
          @update:model-value="onToggle('email', $event)" />
      </div>

      <!-- 免打扰 -->
      <div class="row row-col">
        <div class="row-text">
          <span class="row-title">免打扰时段</span>
          <span class="row-sub">这段时间内不推送、不发邮件（消息仍会保留在「消息」里）</span>
        </div>
        <div class="quiet-row">
          <label class="time-field">
            <span class="time-label">开始</span>
            <input type="time" :value="startTimeStr" class="native-time" aria-label="免打扰开始时间"
              @change="onQuietChange('start', $event)" />
          </label>
          <span class="quiet-sep">至</span>
          <label class="time-field">
            <span class="time-label">结束</span>
            <input type="time" :value="endTimeStr" class="native-time" aria-label="免打扰结束时间"
              @change="onQuietChange('end', $event)" />
          </label>
          <NButton v-if="quietEnabled" quaternary size="small" @click="clearQuiet">关闭免打扰</NButton>
        </div>
        <p v-if="quietHint" class="theme-hint">{{ quietHint }}</p>
      </div>

      <!-- 按类型 -->
      <div class="row row-col">
        <div class="row-text">
          <span class="row-title">通知类型</span>
          <span class="row-sub">可以单独关闭某一类提醒</span>
        </div>
        <div class="type-chips">
          <button v-for="t in typeOptions" :key="t.value" type="button" class="type-chip"
            :class="{ off: pref.disabledTypes.includes(t.value) }" :aria-pressed="!pref.disabledTypes.includes(t.value)"
            @click="toggleType(t.value)">
            {{ t.label }}
          </button>
        </div>
      </div>

      <!-- 设备列表 -->
      <div v-if="devices.length" class="row row-col">
        <div class="row-text">
          <span class="row-title">正在接收通知的设备</span>
          <span class="row-sub">共 {{ devices.length }} 台</span>
        </div>
        <ul class="device-list">
          <li v-for="d in devices" :key="d.id" class="device-item">
            <span class="device-name">{{ d.deviceName || '未命名设备' }}</span>
            <span class="device-meta">{{ d.platform === 1 ? 'iOS' : 'Android' }}{{ d.appVersion ? ' · v' + d.appVersion : '' }}</span>
            <span v-if="!d.isActive" class="device-off">已失效</span>
          </li>
        </ul>
      </div>

      <p v-if="!isNativePlatform" class="theme-hint">
        当前在浏览器中访问：推送通知需要安装 App 后才生效，站内消息与邮件不受影响。
      </p>
    </template>
  </section>
</template>

<script setup lang="ts">
import { ref, computed, onMounted } from 'vue';
import { NButton } from 'naive-ui';
import IndSectionTitle from '@/components/industrial/IndSectionTitle.vue';
import LoveToggle from '@/components/Common/LoveToggle.vue';
import { getPref, updatePref, listDevices, type NotificationPref, type DeviceDto } from '@/api/notification';
import { isNative } from '@/utils/native';
import { feedback } from '@/utils/feedback';

/** 通知类型选项（数值与后端 MessageType 枚举一致）。 */
const typeOptions = [
  { value: 1, label: '纪念日提醒' },
  { value: 2, label: '日记互动' },
  { value: 3, label: '愿望完成' },
  { value: 4, label: '其他' },
];

const loading = ref(true);
const devices = ref<DeviceDto[]>([]);
const isNativePlatform = isNative();

const pref = ref<NotificationPref>({
  pushEnabled: true,
  emailEnabled: true,
  quietStartMinute: null,
  quietEndMinute: null,
  timezoneOffsetMinutes: -new Date().getTimezoneOffset(),
  disabledTypes: [],
});

const quietEnabled = computed(() => pref.value.quietStartMinute !== null && pref.value.quietEndMinute !== null);

/** 分钟数 → "HH:mm"（供原生 time input 显示）。 */
function toTimeStr(minute: number | null): string {
  if (minute === null) return '';
  const h = String(Math.floor(minute / 60)).padStart(2, '0');
  const m = String(minute % 60).padStart(2, '0');
  return `${h}:${m}`;
}

/** "HH:mm" → 分钟数；非法返回 null。 */
function toMinute(str: string): number | null {
  const match = /^(\d{1,2}):(\d{2})$/.exec(str || '');
  if (!match) return null;
  const h = Number(match[1]);
  const m = Number(match[2]);
  if (h > 23 || m > 59) return null;
  return h * 60 + m;
}

const startTimeStr = computed(() => toTimeStr(pref.value.quietStartMinute));
const endTimeStr = computed(() => toTimeStr(pref.value.quietEndMinute));

const quietHint = computed(() => {
  if (!quietEnabled.value) return '';
  const s = pref.value.quietStartMinute!;
  const e = pref.value.quietEndMinute!;
  if (s === e) return '开始与结束时间相同，免打扰不会生效';
  return s > e
    ? `已设置跨午夜免打扰：${toTimeStr(s)} – 次日 ${toTimeStr(e)}`
    : `已设置免打扰：${toTimeStr(s)} – ${toTimeStr(e)}`;
});

async function load() {
  loading.value = true;
  try {
    const [p, d] = await Promise.all([
      getPref(),
      // 设备列表失败不应阻塞偏好展示
      listDevices().catch(() => [] as DeviceDto[]),
    ]);
    pref.value = { ...p, disabledTypes: p.disabledTypes ?? [] };
    devices.value = d;
  } catch {
    feedback.error('读取通知设置失败');
  } finally {
    loading.value = false;
  }
}

/** 保存当前偏好（仅提交发生变化的维度，减少无谓请求）。 */
async function save(scope: string) {
  try {
    const updated = await updatePref({
      pushEnabled: pref.value.pushEnabled,
      emailEnabled: pref.value.emailEnabled,
      quietStartMinute: pref.value.quietStartMinute ?? -1,
      quietEndMinute: pref.value.quietEndMinute ?? -1,
      timezoneOffsetMinutes: pref.value.timezoneOffsetMinutes,
      disabledTypes: pref.value.disabledTypes,
    });
    pref.value = { ...updated, disabledTypes: updated.disabledTypes ?? [] };
    if (scope === 'quiet') feedback.saved('免打扰时段');
    else if (scope === 'type') feedback.saved('通知类型');
    else feedback.saved('通知设置');
  } catch {
    feedback.error('保存失败，请重试');
    await load(); // 回滚为服务端真实状态，避免界面与实际不一致
  }
}

/** 开关切换：先更新本地状态（乐观反馈），再提交；失败时 load() 回滚。 */
function onToggle(which: 'push' | 'email', value: boolean) {
  if (which === 'push') pref.value.pushEnabled = value;
  else pref.value.emailEnabled = value;
  save(which);
}

function onQuietChange(which: 'start' | 'end', e: Event) {
  const minute = toMinute((e.target as HTMLInputElement).value);
  if (which === 'start') pref.value.quietStartMinute = minute;
  else pref.value.quietEndMinute = minute;

  // 起止必须成对：只填一端时暂不提交，等两端都填好
  if (pref.value.quietStartMinute !== null && pref.value.quietEndMinute !== null) {
    save('quiet');
  }
}

function clearQuiet() {
  pref.value.quietStartMinute = null;
  pref.value.quietEndMinute = null;
  save('quiet');
}

function toggleType(value: number) {
  const list = pref.value.disabledTypes;
  const idx = list.indexOf(value);
  if (idx >= 0) list.splice(idx, 1);
  else list.push(value);
  save('type');
}

onMounted(load);
</script>

<style scoped>
.notify-block { display: flex; flex-direction: column; gap: 4px; }
.loading-hint { font-size: var(--text-sm); color: var(--color-ink-3); padding: 8px 0; }

.row {
  display: flex; align-items: center; justify-content: space-between; gap: 16px;
  padding: 14px 0; border-top: 1px solid var(--color-border);
}
.row:first-of-type { border-top: none; }
.row-col { flex-direction: column; align-items: stretch; gap: 10px; }
.row-text { display: flex; flex-direction: column; gap: 3px; min-width: 0; }
.row-title { font-size: var(--text-base); font-weight: 500; color: var(--color-ink); }
.row-sub { font-size: var(--text-xs); color: var(--color-ink-3); line-height: 1.5; }

.quiet-row { display: flex; align-items: center; flex-wrap: wrap; gap: 10px; }
.time-field { display: inline-flex; align-items: center; gap: 6px; }
.time-label { font-size: var(--text-xs); color: var(--color-ink-2); }
.native-time {
  padding: 7px 10px; border: 1px solid var(--color-border); border-radius: var(--radius-sm);
  background: var(--color-surface-2); color: var(--color-ink); font-size: var(--text-sm);
  font-family: inherit;
}
.native-time:focus-visible { outline: 2px solid var(--color-rose); outline-offset: 1px; }
.quiet-sep { font-size: var(--text-xs); color: var(--color-ink-3); }

.type-chips { display: flex; flex-wrap: wrap; gap: 8px; }
.type-chip {
  padding: 7px 14px; border-radius: 999px; cursor: pointer;
  border: 1px solid var(--color-border); background: var(--color-surface);
  color: var(--color-ink-2); font-size: var(--text-sm);
  transition: background-color var(--dur-micro) var(--ease-love),
              border-color var(--dur-micro) var(--ease-love),
              color var(--dur-micro) var(--ease-love);
}
.type-chip:hover { border-color: color-mix(in srgb, var(--color-rose) 40%, var(--color-border)); }
.type-chip:focus-visible { outline: 2px solid var(--color-rose); outline-offset: 2px; }
/* 关闭态：降低视觉重量 + 删除线，不靠颜色单独表达状态（无障碍） */
.type-chip.off {
  background: var(--color-surface-2); color: var(--color-ink-3);
  text-decoration: line-through; border-style: dashed;
}

.device-list { list-style: none; margin: 0; padding: 0; display: flex; flex-direction: column; gap: 6px; }
.device-item {
  display: flex; align-items: center; gap: 10px; flex-wrap: wrap;
  padding: 9px 12px; border-radius: var(--radius-sm);
  background: var(--color-surface-2); font-size: var(--text-sm);
}
.device-name { color: var(--color-ink); font-weight: 500; }
.device-meta { color: var(--color-ink-3); font-size: var(--text-xs); }
.device-off { margin-left: auto; color: var(--color-ink-3); font-size: var(--text-xs); }

@media (max-width: 767px) {
  .row { padding: 12px 0; }
}
</style>
