<template>
  <IndSkeleton v-if="loading" variant="grid" :rows="6" :columns="3" />
  <div v-else class="footprint-page" ref="container">
    <!-- 品牌条 -->
    <ModuleBrandBar icon="module_footprint" label="FOOTPRINT · 足迹" alt="足迹" status="记录中" class="block" />

    <!-- 2.3：计数足迹 / 地点足迹切换。地点足迹默认城市级粗化，隐私说明在面板内。 -->
    <div class="view-switch">
      <button type="button" :class="{ active: view === 'happy' }" @click="view = 'happy'">小确幸计数</button>
      <button type="button" :class="{ active: view === 'place' }" @click="view = 'place'">地点足迹</button>
    </div>

    <PlaceVisitPanel v-if="view === 'place'" />
    <template v-else>
    <!-- 统计瓷砖 -->
    <section class="block stats">
      <IndStatCard label="足迹总数" :value="fpStats.total" sub="种小确幸" />
      <IndStatCard label="已达成目标" :value="fpStats.reached" :sub="`${fpStats.total ? Math.round((fpStats.reached / fpStats.total) * 100) : 0}% 达成率`" />
      <IndStatCard label="累计记录" :value="fpStats.records" sub="次 +1" />
    </section>

    <section class="block head-row">
      <IndSectionTitle label="我们的小确幸" :led="true" />
      <NeumorphGlowButton v-press-bounce @click="openAdd">＋ 新增足迹</NeumorphGlowButton>
    </section>

    <section class="block">
      <div v-if="items.length" class="fp-grid">
        <TiltCard
          v-for="f in items"
          :key="f.id"
          class="fp-card-wrap"
        >
          <div
            class="fp-card"
          role="button"
          tabindex="0"
          :aria-label="`记录一次：${f.title}`"
          :class="{ pop: poppingId === f.id, removing: removingId === f.id, reached: f.targetCount != null && f.count >= f.targetCount }"
          @click="onIncrement(f)"
          @keydown.enter="onIncrement(f)"
          @keydown.space.prevent="onIncrement(f)"
        >
          <div class="fp-actions">
            <button class="edit-float" @click.stop @keydown.stop title="修改" aria-label="修改"><Pencil :size="14" /></button>
            <n-popconfirm
              positive-text="删除"
              negative-text="取消"
              @positive-click="onDelete(f)"
            >
              <template #trigger>
                <button class="del-float" @click.stop @keydown.stop title="删除" aria-label="删除"><X :size="16" /></button>
              </template>
              确定删除「{{ f.title }}」吗？计数记录会一并清除。
            </n-popconfirm>
          </div>
          <div class="fp-emoji">
            <IpIcon v-if="iconFor(f.emoji)" :name="iconFor(f.emoji)!" :size="46" :alt="f.title" />
            <span v-else>{{ f.emoji }}</span>
          </div>
          <div class="fp-title">{{ f.title }}</div>
          <div v-if="f.description" class="fp-desc">{{ f.description }}</div>
          <div class="fp-count">{{ f.count }}</div>
          <div class="fp-label">次</div>
          <div v-if="f.targetCount != null" class="fp-progress">
            <div class="fp-bar"><span :style="{ '--bar-p': progPct(f) / 100 }" :class="{ done: f.count >= f.targetCount }" /></div>
            <div class="fp-target" :class="{ done: f.count >= f.targetCount }">
              {{ f.count }} / {{ f.targetCount }} <template v-if="f.count >= f.targetCount">已达成</template>
              <template v-else>目标</template>
            </div>
          </div>
          <div class="fp-time" v-if="f.lastIncrementTime" :title="fmt(f.lastIncrementTime)">最近 · {{ relTime(f.lastIncrementTime) }}</div>
          <div class="fp-time" v-else>还没记录过</div>
        </div>
        </TiltCard>
      </div>
      <IndEmpty v-else title="还没有足迹" desc="点「新增足迹」，把抱抱、亲亲、一起看过的电影都变成可 +1 的小确幸吧" />
    </section>

    <!-- 新增 / 编辑弹窗 -->
    <LoveSheet v-model="showForm" :title="editingId == null ? '新增足迹' : '修改足迹'">
      <LoveInput
        v-model="form.title"
        label="名称"
        placeholder="例如：抱抱 / 亲亲 / 一起看的电影"
        :maxlength="30"
        :counter="true"
        :invalid="titleInvalid"
      />
      <div class="lf-field">
        <span class="lf-label">图标 Emoji</span>
        <div class="emoji-section">
          <span class="emoji-section-title">精选插画</span>
          <div class="emoji-pick emoji-pick-art">
            <button
              v-for="e in ILLUSTRATED_EMOJIS"
              :key="e.unicode"
              class="emoji-chip art"
              :class="{ on: form.emoji === e.unicode }"
              :title="e.label"
              @click="form.emoji = e.unicode"
            ><IpIcon :name="e.icon" :size="26" :alt="e.label" /></button>
          </div>
        </div>
        <div class="emoji-section">
          <span class="emoji-section-title">更多 Emoji</span>
          <div class="emoji-pick">
            <button
              v-for="e in EXTRA_EMOJIS"
              :key="e"
              class="emoji-chip"
              :class="{ on: form.emoji === e }"
              @click="form.emoji = e"
            >{{ e }}</button>
            <input v-model="form.emoji" placeholder="✨" maxlength="4" class="emoji-input" />
          </div>
        </div>
      </div>
      <LoveInput
        v-model="form.targetCount"
        label="目标次数（可选）"
        type="number"
        inputmode="numeric"
        placeholder="留空表示不设目标"
      />
      <LoveTextarea
        v-model="form.description"
        label="说明（可选）"
        placeholder="比如：这个月要一起看 10 部电影"
        :maxlength="200"
        :counter="true"
      />
      <template #footer>
        <LoveSaveBar
          :loading="submitting"
          :success="saved"
          cancel-text="取消"
          :save-text="editingId == null ? '创建' : '保存'"
          @cancel="showForm = false"
          @save="submit"
        />
      </template>
    </LoveSheet>
    </template>
  </div>
</template>

<script setup lang="ts">
import { ref, computed, onMounted, onUnmounted } from 'vue';
import { NPopconfirm } from 'naive-ui';
import { Pencil, X } from 'lucide-vue-next';
import { LoveSheet, LoveInput, LoveTextarea, LoveSaveBar } from '@/components/loveform';
import type { FootprintDto } from '@/types';
import { listFootprints, createFootprint, deleteFootprint, incrementFootprint, updateFootprint } from '@/api/footprint';
import { useRealtime, overlaySyncMap } from '@/composables/useRealtime';
import { useStaggerEnter } from '@/composables/useAnimation';
import { useSyncSettle } from '@/composables/useSyncSettle';
import IndSectionTitle from '@/components/industrial/IndSectionTitle.vue';
import IndEmpty from '@/components/industrial/IndEmpty.vue';
import ModuleBrandBar from '@/components/ModuleBrandBar.vue';
import IndSkeleton from '@/components/industrial/IndSkeleton.vue';
import IndStatCard from '@/components/industrial/IndStatCard.vue';
import IpIcon from '@/components/Common/IpIcon.vue';
import TiltCard from '@/components/Common/TiltCard.vue';
import NeumorphGlowButton from '@/components/Common/NeumorphGlowButton.vue';
import PlaceVisitPanel from '@/components/footprint/PlaceVisitPanel.vue';
import { feedback } from '@/utils/feedback';
import { useOptimistic } from '@/composables/useOptimistic';

const { useModuleSync } = useRealtime();
const view = ref<'happy' | 'place'>('happy');
const loading = ref(true);
const items = ref<FootprintDto[]>([]);
const container = ref<HTMLElement>();
const showForm = ref(false);
const submitting = ref(false);
const saved = ref(false);
const titleInvalid = ref(false);
const poppingId = ref<number | null>(null);
const removingId = ref<number | null>(null);
const editingId = ref<number | null>(null);
const form = ref({ title: '', emoji: '✨', targetCount: '' as string, description: '' });
// 精选插画：与留言板 reaction 共用同一套 IpIcon 插画，让足迹图标也升级为精致插画（非纯 Unicode 字形）
const ILLUSTRATED_EMOJIS = [
  { unicode: '🤗', icon: 'emoji_hug', label: '抱抱' },
  { unicode: '💋', icon: 'emoji_kiss', label: '亲亲' },
  { unicode: '❤️', icon: 'emoji_heart', label: '比心' },
  { unicode: '😂', icon: 'emoji_laugh', label: '笑哭' },
  { unicode: '🌟', icon: 'emoji_star', label: '星星' },
  { unicode: '😮', icon: 'emoji_surprised', label: '惊讶' },
  { unicode: '😢', icon: 'emoji_cry', label: '哭哭' },
  { unicode: '😡', icon: 'emoji_angry', label: '生气' },
];
const EMOJI_TO_ICON: Record<string, string> = Object.fromEntries(ILLUSTRATED_EMOJIS.map((e) => [e.unicode, e.icon]));
const EXTRA_EMOJIS = ['✨', '💍', '🎬', '🍜', '☕', '🌙', '📷', '🌹', '🍿', '🎁', '🌈', '🔥'];
function iconFor(emoji: string): string | undefined {
  return EMOJI_TO_ICON[emoji];
}

// 统计瓷砖：足迹总数 / 已达成目标 / 累计记录次数
const fpStats = computed(() => {
  const list = items.value;
  const total = list.length;
  const reached = list.filter((f) => f.targetCount != null && f.count >= f.targetCount).length;
  const records = list.reduce((s, f) => s + (f.count || 0), 0);
  return { total, reached, records };
});

// 统一管理延迟回调（增量后弹跳复位 / 保存后收起表单），卸载时一次性清理，避免过期定时器在组件销毁后误触发
const pendingTimers = new Set<number>();
function later(fn: () => void, ms: number) {
  const id = window.setTimeout(() => { pendingTimers.delete(id); fn(); }, ms);
  pendingTimers.add(id);
}
onUnmounted(() => {
  pendingTimers.forEach((id) => clearTimeout(id));
  pendingTimers.clear();
});

function resetForm() {
  form.value = { title: '', emoji: '✨', targetCount: '', description: '' };
  editingId.value = null;
}

function openAdd() {
  resetForm();
  saved.value = false;
  titleInvalid.value = false;
  showForm.value = true;
}

function openEdit(f: FootprintDto) {
  editingId.value = f.id;
  form.value = {
    title: f.title,
    emoji: f.emoji,
    targetCount: f.targetCount != null ? String(f.targetCount) : '',
    description: f.description ?? '',
  };
  saved.value = false;
  titleInvalid.value = false;
  showForm.value = true;
}

function progPct(f: FootprintDto) {
  if (f.targetCount == null || f.targetCount <= 0) return 0;
  return Math.min(100, Math.round((f.count / f.targetCount) * 100));
}

async function load() {
  loading.value = true;
  try {
    items.value = await listFootprints();
  } catch { /* 拦截器已提示 */ }
  finally { loading.value = false; }
}

const { mutate } = useOptimistic(load);

function fmt(s: string) {
  const d = new Date(s);
  return `${d.getMonth() + 1}/${d.getDate()} ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
}
// 相对时间（纯前端、零后端改动）：把"最近记录时间"从绝对 M/D HH:mm 升级为
// 今天/昨天/N 天前/几个月前/几年前，更贴合"回忆"语境；精确时间保留在 title 悬停提示。
function relTime(s: string) {
  const t = new Date(s).getTime();
  const diffDay = Math.floor((Date.now() - t) / 86_400_000);
  const d = new Date(s);
  const hm = `${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
  if (diffDay <= 0) return `今天 ${hm}`;
  if (diffDay === 1) return `昨天 ${hm}`;
  if (diffDay < 30) return `${diffDay} 天前`;
  if (diffDay < 365) return `${Math.floor(diffDay / 30)} 个月前`;
  return `${Math.floor(diffDay / 365)} 年前`;
}

async function onIncrement(f: FootprintDto) {
  poppingId.value = f.id;
  later(() => { poppingId.value = null; }, 420);
  const ok = await mutate({
    label: '更新足迹',
    apply: () => {
      const i = items.value.findIndex((x) => x.id === f.id);
      if (i >= 0) items.value[i] = { ...items.value[i], count: items.value[i].count + 1 };
    },
    api: () => incrementFootprint(f.id),
  });
  if (ok) await load(); // 拉一次服务端权威计数
}

async function onDelete(f: FootprintDto) {
  // 删除请求立即发出，与收缩动画并行；动画播完（0.32s）再本地移除，
  // 避免「先移除导致动画永不触发」；失败则取消移除，由 mutate 回滚到服务端真值。
  removingId.value = f.id;
  let cancelled = false;
  const ok = await mutate({
    label: '删除足迹',
    apply: () => {
      later(() => {
        if (cancelled) return;
        items.value = items.value.filter((x) => x.id !== f.id);
        removingId.value = null;
      }, 320);
    },
    api: () => deleteFootprint(f.id),
  });
  if (!ok) { cancelled = true; removingId.value = null; }
  else feedback.deleted('足迹');
}

async function submit() {
  if (!form.value.title.trim()) {
    titleInvalid.value = true;
    feedback.warn('给足迹起个名字吧～');
    return;
  }
  submitting.value = true;
  saved.value = false;
  const payload = {
    title: form.value.title.trim(),
    emoji: form.value.emoji || '✨',
    targetCount: form.value.targetCount ? Number(form.value.targetCount) : null,
    description: form.value.description.trim() || null,
  };
  const id = editingId.value;
  try {
    const ok = await mutate({
      label: id == null ? '添加足迹' : '保存足迹',
      apply: () => {
        if (id == null) {
          // 占位行：真实 id / createUserId 等由成功后 load() 校正
          items.value = [
            {
              id: -Date.now(), title: payload.title, emoji: payload.emoji, count: 0,
              createUserId: 0, createTime: new Date().toISOString(),
              targetCount: payload.targetCount, description: payload.description,
            } as FootprintDto,
            ...items.value,
          ];
        } else {
          const i = items.value.findIndex((x) => x.id === id);
          if (i >= 0) Object.assign(items.value[i], payload);
        }
      },
      api: () => (id == null ? createFootprint(payload) : updateFootprint(id, payload)),
    });
    if (ok) {
      saved.value = true;
      if (id == null) feedback.created('足迹');
      else feedback.updated('足迹');
      later(async () => { showForm.value = false; resetForm(); await load(); }, 680);
    }
  } finally { submitting.value = false; }
}

useStaggerEnter(container, '.block', { stagger: 0.1, y: 16 });

onMounted(async () => {
  await load();
  loading.value = false;
  useModuleSync('footprint', { items, getId: i => i.id, load, map: overlaySyncMap });
  // 伴侣新增小确幸时，足迹卡错落入场
  useSyncSettle('footprint', container, items, '.fp-card');
});
</script>

<style scoped>
.footprint-page { max-width: var(--container-read); margin: 0 auto; }
.view-switch { display: inline-flex; gap: 4px; align-self: flex-start; padding: 4px; border-radius: 999px; background: var(--color-surface-2); }
.view-switch button { border: 0; background: transparent; color: var(--color-ink-2); padding: 6px 14px; border-radius: 999px; cursor: pointer; font-size: var(--text-sm); }
.view-switch button.active { background: var(--color-surface); color: var(--color-rose-text); box-shadow: var(--shadow-card); }

.head-row { display: flex; align-items: center; justify-content: space-between; }

.block { margin: 24px 0; }
.stats { display: grid; grid-template-columns: repeat(3, 1fr); gap: 12px; }

.fp-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(140px, 1fr)); gap: 16px; }
.fp-card-wrap { display: block; transform-style: preserve-3d; }
.fp-card {
  position: relative; height: 100%; display: flex; flex-direction: column; align-items: center; justify-content: center;
  padding: 24px 16px 20px; cursor: pointer; text-align: center; border-radius: var(--radius-lg);
  background: var(--color-surface); border: 1px solid var(--color-border);
  box-shadow: var(--shadow-card);
  transition: transform var(--dur-pop) var(--ease-love), box-shadow var(--dur-pop) var(--ease-love);
  user-select: none;
}
html:not(.reduce-motion) .fp-card:hover { box-shadow: var(--elev-3); }
.fp-card:active { transform: scale(0.97); }
.fp-card:focus-visible { outline: 2px solid var(--color-rose); outline-offset: 2px; }
.fp-card.pop { animation: fpPop 0.42s var(--ease-love); }
@keyframes fpPop {
  0% { transform: scale(1); }
  35% { transform: scale(1.08); }
  100% { transform: scale(1); }
}
.fp-card.removing { animation: fpRemove 0.32s var(--ease-love) forwards; pointer-events: none; }
@keyframes fpRemove {
  0% { transform: scale(1); opacity: 1; }
  100% { transform: scale(0.86); opacity: 0; }
}
.reduce-motion .fp-card.pop { animation: none; }
.reduce-motion .fp-card.removing { animation: none; }
.fp-emoji {
  display: grid; place-items: center; width: 66px; height: 66px; margin: 0 auto 10px; border-radius: 50%;
  font-size: 32px; line-height: 1;
  background: linear-gradient(135deg, var(--color-rose-soft), rgba(255, 111, 125, 0.20));
  border: 1px solid var(--color-rose-soft);
  box-shadow: 0 6px 16px -6px rgba(255, 111, 125, 0.4), inset 0 1px 0 rgba(255, 255, 255, 0.6);
  transition: transform var(--dur-pop) var(--ease-love);
}
html:not(.reduce-motion) .fp-card:hover .fp-emoji { transform: scale(1.07) rotate(-3deg); }
.fp-emoji .ip-icon { filter: drop-shadow(0 2px 4px rgba(255, 111, 125, 0.35)); }
.fp-title { font-size: var(--text-base); font-weight: 600; color: var(--color-ink); margin-bottom: 10px; }
.fp-desc { font-size: var(--text-2xs); color: var(--color-ink-3); margin-bottom: 8px; line-height: 1.4; padding: 0 4px; }
.fp-count { font-size: 42px; font-weight: 800; color: var(--color-accent-text); line-height: 1; text-shadow: 0 0 16px rgba(255, 111, 125, 0.3); }
.fp-label { font-size: var(--text-xs); color: var(--color-ink-3); margin-top: 4px; }
.fp-time { font-size: var(--text-2xs); color: var(--color-ink-3); margin-top: 10px; font-family: var(--font-mono); }
.fp-progress { width: 100%; margin-top: 8px; }
.fp-bar { width: 100%; height: 6px; border-radius: 999px; background: var(--color-surface-2); overflow: hidden; border: 1px solid var(--color-border); }
.fp-bar span { display: block; height: 100%; width: 100%; border-radius: 999px; background: var(--color-ink-soft); transform-origin: left center; transform: scaleX(var(--bar-p, 0)); transition: transform var(--dur-pop) var(--ease-love); }
.fp-bar span.done { background: linear-gradient(90deg, var(--color-status-success-hi), var(--color-status-success)); }
.fp-target { font-size: var(--text-2xs); color: var(--color-ink-3); margin-top: 4px; font-family: var(--font-mono); }
.fp-target.done { color: var(--color-status-success); font-weight: 600; }
.fp-card.reached { border-color: color-mix(in srgb, var(--color-status-success-hi) 55%, transparent); box-shadow: 0 0 0 2px color-mix(in srgb, var(--color-status-success-hi) 45%, transparent), var(--shadow-card); }
.fp-actions {
  position: absolute; top: 6px; right: 7px; display: flex; gap: 2px; align-items: center;
}
.del-float {
  background: none; border: none;
  font-size: 16px; color: var(--color-ink-3); cursor: pointer; line-height: 1; padding: 2px 5px;
  border-radius: 8px; transition: color var(--dur-micro);
}
.edit-float {
  background: none; border: none;
  font-size: var(--text-base); color: var(--color-ink-3); cursor: pointer; line-height: 1; padding: 3px 5px 1px;
  border-radius: 8px; transition: color var(--dur-micro);
}
.del-float:hover, .edit-float:hover { color: var(--color-accent-text); }
.del-float:active, .edit-float:active { transform: scale(0.88); }

.emoji-pick { display: flex; flex-wrap: wrap; gap: 8px; align-items: center; }
.emoji-chip {
  width: 40px; height: 40px; font-size: 20px; border-radius: var(--radius-md); cursor: pointer;
  border: 1px solid var(--color-border); background: var(--color-surface-2); color: var(--color-ink);
  box-shadow: 0 1px 2px rgba(31, 41, 55, 0.04);
  transition: background-color var(--dur-micro) var(--ease-love), border-color var(--dur-micro) var(--ease-love), color var(--dur-micro) var(--ease-love), transform var(--dur-micro) var(--ease-love), box-shadow var(--dur-micro) var(--ease-love);
}
.emoji-chip:hover { border-color: var(--color-rose-soft); background: var(--color-rose-soft); }
.emoji-chip.on { border-color: var(--color-rose); color: var(--color-rose-text); background: var(--color-rose-soft); }
.emoji-input {
  width: 84px; height: 40px; padding: 0 10px; font-size: 16px; text-align: center;
  border: 1px solid var(--color-border); border-radius: var(--radius-md);
  background: var(--color-surface-2); color: var(--color-ink);
  transition: border-color var(--dur-micro) var(--ease-love), box-shadow var(--dur-micro) var(--ease-love);
}
.emoji-input:focus { outline: none; border-color: var(--color-rose); box-shadow: 0 0 0 3px var(--color-rose-soft); }

.emoji-section { margin-bottom: 16px; }
.emoji-section:last-child { margin-bottom: 0; }
.emoji-section-title {
  display: block; font-size: var(--text-xs); font-weight: 600; color: var(--color-ink-3);
  margin-bottom: 8px; letter-spacing: 0.02em;
}
.emoji-pick-art { gap: 10px; }
.emoji-chip.art {
  display: grid; place-items: center; padding: 0; background: var(--color-surface-2);
  transition: background-color var(--dur-micro) var(--ease-love), border-color var(--dur-micro) var(--ease-love), color var(--dur-micro) var(--ease-love), transform var(--dur-micro) var(--ease-love), box-shadow var(--dur-micro) var(--ease-love);
}
html:not(.reduce-motion) .emoji-chip.art:hover { border-color: var(--color-rose-soft); background: var(--color-rose-soft); transform: translateY(-1px); }
.emoji-chip.art.on {
  border-color: var(--color-rose); background: var(--color-rose-soft);
  box-shadow: 0 0 0 3px var(--color-rose-soft), 0 6px 14px -6px rgba(255, 111, 125, 0.5);
}

@media (max-width: 767px) {
  .stats { grid-template-columns: 1fr; }
}
</style>
