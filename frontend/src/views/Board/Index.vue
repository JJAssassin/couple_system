<template>
  <PullRefresh @refresh="onRefresh">
    <div class="board-page" ref="container">
    <!-- 品牌条 -->
    <ModuleBrandBar icon="module_board" label="BOARD · 留言板" alt="留言板" status="已同步" class="block" />
    <p class="lead">公开墙 + 私密信箱，把想说的话都留下来</p>

    <!-- 统计瓷砖 -->
    <section class="block stats">
      <IndStatCard label="公开墙" :value="publicCount" sub="所有人可见" />
      <IndStatCard label="私密信箱" :value="privateCount" sub="仅你们可见" />
      <IndStatCard label="置顶" :value="pinnedCount" sub="常驻顶部" />
    </section>

    <!-- 标签页 -->
    <n-tabs v-model:value="activeTab" type="segment" class="tabs">
      <n-tab-pane name="public" tab="公开墙">
        <template #tab>
          <span>公开墙</span>
        </template>
      </n-tab-pane>
      <n-tab-pane name="private" tab="私密信箱">
        <template #tab>
          <span>私密信箱</span>
        </template>
      </n-tab-pane>
    </n-tabs>

    <!-- 留言编辑区 -->
    <div class="composer love-card">
      <n-input
        v-model:value="draft"
        type="textarea"
        :autosize="{ minRows: 2, maxRows: 5 }"
        placeholder="写点什么给对方吧～"
        aria-label="留言内容"
        @keydown.ctrl.enter="send"
      />
      <div class="composer-bar">
        <div class="colors">
          <button
            v-for="c in colorPresets"
            :key="c"
            class="swatch"
            :class="{ on: draftColor === c }"
            :style="{ background: c, '--c': c }"
            :aria-label="`颜色 ${c}`"
            @click="hapticForAction('tap'); draftColor = draftColor === c ? '' : c"
          />
          <button class="swatch none" :class="{ on: !draftColor }" aria-label="无颜色" @click="hapticForAction('tap'); draftColor = ''">无</button>
        </div>
        <div class="composer-actions">
          <ImageField v-model="draftImage" />
          <TypewriterButton
            :label="sending ? '发送中…' : (activeTab === 'public' ? '贴上墙' : '发送私信')"
            :disabled="!draft.trim() || sending"
            @click="send"
          />
        </div>
      </div>
    </div>

    <!-- 列表 -->
    <IndSkeleton v-if="loading" variant="list" :rows="6" />
    <IndEmpty
      v-else-if="!displayList.length"
      :title="activeTab === 'public' ? '公开墙还是空的' : '还没有私密消息'"
      :desc="activeTab === 'public' ? '留下第一条悄悄话，让 TA 一打开就看到你的心意～' : '给 TA 写一封私密消息吧～'"
    />
    <div v-else class="wall">
      <div
        v-for="m in displayList"
        :key="m.id"
        class="msg love-card"
        :class="{ mine: m.createUserId === meId, pinned: m.pinned, pop: poppingId === m.id }"
        :style="m.color ? { borderLeftColor: m.color } : {}"
      >
        <div class="msg-top">
          <span v-if="m.pinned" class="pin-tag"><Pin :size="13" :stroke-width="2.2" /> 置顶</span>
          <span v-if="m.createUserId === meId" class="mine-tag">我</span>
          <span class="author">{{ m.authorName || (m.createUserId === meId ? '我' : 'TA') }}</span>
          <span class="time sub-text">{{ fmt(m.createTime) }}<span v-if="relDays(m.createTime) > 1" class="board-rel"> · {{ relTime(m.createTime) }}</span></span>
        </div>
        <img v-if="m.imageUrl" :src="assetUrl(m.imageUrl)" class="msg-img" alt="配图" loading="lazy" />
        <p class="msg-body" :style="m.color ? { color: m.color } : {}">{{ m.content }}</p>

        <!-- 已产生的反应胶囊 -->
        <div v-if="reactionList(m).length" class="msg-reactions">
          <button
            v-for="r in reactionList(m)"
            :key="r.key"
            class="reaction-pill"
            :class="{ mine: r.mine, 'uvi-heartbeat': r.key === 'emoji_heart', bump: bumpKeyRef === m.id + ':' + r.key }"
            :aria-pressed="r.mine"
            :aria-label="`${r.count} 人反应，${r.mine ? '你已反应，点击取消' : '点击也反应'}`"
            @click="toggleReaction(m, r.key)"
          >
            <IpIcon :name="r.key" :size="16" />
            <span class="reaction-count">{{ r.count }}</span>
          </button>
        </div>

        <div class="msg-actions">
          <div class="react-wrap">
            <button
              class="msg-btn react-trigger"
              :class="{ on: reactingId === m.id }"
              :aria-expanded="reactingId === m.id"
              aria-label="添加反应"
              @click="hapticForAction('tap'); reactingId = reactingId === m.id ? null : m.id"
            >
              <IpIcon name="emoji_heart" :size="15" /> 反应
            </button>
            <div v-if="reactingId === m.id" class="reaction-picker" role="menu">
              <button
                v-for="r in REACTIONS"
                :key="r.key"
                class="reaction-opt"
                :class="{ active: hasReacted(m, r.key), 'uvi-heartbeat': r.key === 'emoji_heart' }"
                :aria-label="`反应：${r.label}`"
                @click="toggleReaction(m, r.key)"
              >
                <IpIcon :name="r.key" :size="20" />
              </button>
            </div>
          </div>
          <button class="msg-btn" @click="onPin(m)">{{ m.pinned ? '取消置顶' : '置顶' }}</button>
          <button v-if="m.createUserId === meId" class="msg-btn" @click="openEdit(m)">编辑</button>
          <n-popconfirm v-if="m.createUserId === meId" @positive-click="onDelete(m.id)">
            <template #trigger>
              <button class="msg-btn danger">删除</button>
            </template>
            确定删除这条留言吗？
          </n-popconfirm>
        </div>
      </div>
    </div>

    <IndPager
      v-if="messages.length"
      mode="more"
      :page="1"
      :page-size="20"
      :total="filteredList.length"
      :loading="loading"
      :has-more="hasMore"
      @load-more="loadMore"
    />

    <!-- 编辑 模态 -->
    <LoveSheet v-model="showEdit" title="编辑留言">
      <LoveTextarea v-model="editDraft" label="内容" placeholder="写下你的心里话" :rows="3" />
      <div class="edit-color-block">
        <span class="edit-color-label">颜色标记</span>
        <div class="colors edit-colors">
          <button
            v-for="c in colorPresets"
            :key="c"
            class="swatch"
            :class="{ on: editColor === c }"
            :style="{ background: c, '--c': c }"
            @click="hapticForAction('tap'); editColor = editColor === c ? '' : c"
          />
          <button class="swatch none" :class="{ on: !editColor }" @click="hapticForAction('tap'); editColor = ''">无</button>
        </div>
      </div>
      <template #footer>
        <LoveSaveBar :loading="sending" :success="saved" cancel-text="取消" save-text="保存" @cancel="showEdit = false" @save="submitEdit" />
      </template>
    </LoveSheet>
  </div>
  </PullRefresh>
</template>

<script setup lang="ts">
import { ref, computed, onMounted, onUnmounted, watch } from 'vue';
import { NButton, NPopconfirm, NTabs, NTabPane } from 'naive-ui';
import { LoveSheet, LoveTextarea, LoveSaveBar } from '@/components/loveform';
import { Pin } from 'lucide-vue-next';
import type { BoardMessageDto, BoardMessageReq } from '@/types';
import {
  listBoard, createBoard, updateBoard, deleteBoard, pinBoard, addReaction,
} from '@/api/board';
import { useNotifyStore } from '@/store/notifyStore';
import { useStaggerEnter } from '@/composables/useAnimation';
import { useRealtime, overlaySyncMap } from '@/composables/useRealtime';
import { useSyncSettle } from '@/composables/useSyncSettle';
import { useOptimistic } from '@/composables/useOptimistic';
import { useOfflineSyncRefresh } from '@/composables/useOfflineSyncRefresh';
import { useAuthStore } from '@/store/authStore';
import { assetUrl } from '@/config/server';
import { usePartnerStore } from '@/store/partnerStore';
import IndSkeleton from '@/components/industrial/IndSkeleton.vue';
import IndEmpty from '@/components/industrial/IndEmpty.vue';
import IndPager from '@/components/industrial/IndPager.vue';
import ModuleBrandBar from '@/components/ModuleBrandBar.vue';
import IndStatCard from '@/components/industrial/IndStatCard.vue';
import ImageField from '@/components/Common/ImageField.vue';
import TypewriterButton from '@/components/Common/TypewriterButton.vue';
import IpIcon from '@/components/Common/IpIcon.vue';
import { feedback } from '@/utils/feedback';
import PullRefresh from '@/components/Common/PullRefresh.vue';
import { hapticForAction } from '@/composables/useHaptic';

const auth = useAuthStore();
const notify = useNotifyStore();
const { mutate } = useOptimistic(load);
const partner = usePartnerStore();
const meId = computed(() => auth.profile?.id ?? 0);
const partnerId = computed(() => partner.status?.partner?.id ?? null);

const loading = ref(true);
const sending = ref(false);
const saved = ref(false);
const container = ref<HTMLElement>();
const messages = ref<BoardMessageDto[]>([]);
const activeTab = ref<'public' | 'private'>('public');
const poppingId = ref<number | null>(null);

// 反应表情：8 个可选表情，名称与 src/assets/icons/ip/emoji_*.png 一一对应
const REACTIONS = [
  { key: 'emoji_heart', label: '比心' },
  { key: 'emoji_kiss', label: '亲亲' },
  { key: 'emoji_hug', label: '抱抱' },
  { key: 'emoji_laugh', label: '笑哭' },
  { key: 'emoji_star', label: '星星' },
  { key: 'emoji_surprised', label: '惊讶' },
  { key: 'emoji_cry', label: '哭哭' },
  { key: 'emoji_angry', label: '生气' },
];
// 当前展开表情选择器的留言 id（null=全部收起）
const reactingId = ref<number | null>(null);

// 反应计数变化时的短暂“弹一下”动画：记录刚切换的「留言id:表情key」，CSS 播放一次 bump，360ms 后清除
const bumpKeyRef = ref<string | null>(null);
function triggerBump(id: number, key: string) {
  const k = `${id}:${key}`;
  bumpKeyRef.value = k;
  later(() => { if (bumpKeyRef.value === k) bumpKeyRef.value = null; }, 360);
}

// 统一管理延迟回调（保存后关弹窗 / 删除动画后再移除），卸载时一次性清理，避免过期定时器
const pendingTimers = new Set<number>();
function later(fn: () => void, ms: number) {
  const id = window.setTimeout(() => { pendingTimers.delete(id); fn(); }, ms);
  pendingTimers.add(id);
}

const draft = ref('');
const draftColor = ref('');
const draftImage = ref<string | undefined>(undefined);
const colorPresets = ['#ff6f7d', '#ff9a76', '#7c83fd', '#43c6ac', '#f6c453', '#c77dff'];

const showEdit = ref(false);
const editId = ref<number>(0);
const editDraft = ref('');
const editColor = ref('');

const displayCount = ref(20);
const filteredList = computed(() => messages.value.filter(m => {
  if (activeTab.value === 'public') return !m.isPrivate;
  return m.isPrivate && (m.receiverUserId === meId.value || m.createUserId === meId.value);
}));
const displayList = computed(() => filteredList.value.slice(0, displayCount.value));
// 分页基于「当前标签页过滤后」的数量，而非全量 messages，避免切到条数少的标签仍显示「加载更多」
const hasMore = computed(() => displayCount.value < filteredList.value.length);
function loadMore() { displayCount.value += 20; }
// 切换标签时重置分页游标，两个标签各自从第一页开始
watch(activeTab, () => { displayCount.value = 20; });

// 统计瓷砖
const publicCount = computed(() => messages.value.filter(m => !m.isPrivate).length);
const privateCount = computed(() => messages.value.filter(m => m.isPrivate).length);
const pinnedCount = computed(() => messages.value.filter(m => m.pinned).length);

// 反应：把留言的 reactions 字典整理成「有数量」的列表，并标记当前用户是否已点
function reactionList(m: BoardMessageDto) {
  const r = m.reactions ?? {};
  return Object.entries(r)
    .filter(([, users]) => (users?.length ?? 0) > 0)
    .map(([key, users]) => ({ key, count: users.length, mine: users.includes(meId.value) }))
    .sort((a, b) => b.count - a.count);
}
function hasReacted(m: BoardMessageDto, key: string) {
  return (m.reactions?.[key] ?? []).includes(meId.value);
}
// 本地镜像服务端 toggle 语义：已点则移除自己，未点则加上自己
function applyReactionToggle(m: BoardMessageDto, key: string) {
  const idx = messages.value.findIndex(x => x.id === m.id);
  if (idx < 0) return;
  const cur = messages.value[idx];
  const reactions: Record<string, number[]> = { ...(cur.reactions ?? {}) };
  const users = [...(reactions[key] ?? [])];
  const pos = users.indexOf(meId.value);
  if (pos >= 0) users.splice(pos, 1);
  else users.push(meId.value);
  reactions[key] = users;
  messages.value[idx] = { ...cur, reactions };
}
// 切换某条留言的某个表情：先乐观 toggle 本地，api 成功后采纳服务端权威 reactions；失败自动回滚
async function toggleReaction(m: BoardMessageDto, key: string) {
  reactingId.value = null;
  triggerBump(m.id, key);
  hapticForAction('tap');
  await mutate({
    label: '反应',
    apply: () => applyReactionToggle(m, key),
    api: async () => {
      const res = await addReaction({ id: m.id, emojiKey: key });
      const idx = messages.value.findIndex(x => x.id === m.id);
      if (idx >= 0) messages.value[idx] = { ...messages.value[idx], reactions: res.reactions };
    },
  });
}

function fmt(s: string) {
  const d = new Date(s);
  return `${d.getMonth() + 1}/${d.getDate()} ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
}
// 留言相对时间：fmt 已含时分，故仅对 >1 天的旧留言附「N天前」辅助提示（relDays 守卫避免 today/yesterday 冗余）
function relTime(s: string): string {
  const d = new Date(s);
  const now = new Date();
  const diff = now.getTime() - d.getTime();
  const day = 86400000;
  if (diff < 0) return '未来';
  if (diff < day && now.getDate() === d.getDate())
    return `今天 ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
  if (diff < 2 * day) return `昨天 ${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;
  if (diff < 30 * day) return `${Math.floor(diff / day)} 天前`;
  if (diff < 365 * day) return `${Math.floor(diff / (30 * day))} 个月前`;
  return `${Math.floor(diff / (365 * day))} 年前`;
}
function relDays(s: string): number {
  return (Date.now() - new Date(s).getTime()) / 86400000;
}

async function send() {
  const content = draft.value.trim();
  if (!content) return;
  if (activeTab.value === 'private' && !partnerId.value) {
    feedback.warn('请先绑定伴侣再发送私密消息');
    return;
  }
  const isPrivate = activeTab.value === 'private';
  const req: BoardMessageReq = {
    content,
    color: draftColor.value || undefined,
    imageUrl: draftImage.value,
    isPrivate,
    receiverUserId: isPrivate ? partnerId.value! : undefined,
  };
  // 乐观占位：临时负 id 立即上墙，ok 后 load() 换回真实 id
  const optimistic: BoardMessageDto = {
    id: -Date.now(),
    content,
    color: draftColor.value || null,
    imageUrl: draftImage.value ?? null,
    isPrivate,
    receiverUserId: isPrivate ? partnerId.value : null,
    createUserId: meId.value,
    createTime: new Date().toISOString(),
    pinned: false,
    isUnlocked: true,
    authorName: '我',
    reactions: {},
  };
  sending.value = true;
  const ok = await mutate({
    label: '发送留言',
    apply: () => { messages.value = [optimistic, ...messages.value]; },
    api: () => createBoard(req),
  });
  sending.value = false;
  if (ok) {
    hapticForAction('success');
    feedback.created('留言');
    draft.value = '';
    draftColor.value = '';
    draftImage.value = undefined;
    await load();
  }
}

function openEdit(m: BoardMessageDto) {
  editId.value = m.id;
  editDraft.value = m.content;
  editColor.value = m.color ?? '';
  saved.value = false;
  showEdit.value = true;
}
async function submitEdit() {
  if (!editDraft.value.trim()) { feedback.warn('留言内容不能为空'); return; }
  const id = editId.value;
  const content = editDraft.value.trim();
  const color = editColor.value || undefined;
  sending.value = true;
  saved.value = false;
  const ok = await mutate({
    label: '保存留言',
    apply: () => {
      const idx = messages.value.findIndex(m => m.id === id);
      if (idx >= 0) messages.value[idx] = { ...messages.value[idx], content, color: color ?? null };
    },
    api: () => updateBoard(id, { content, color }),
  });
  sending.value = false;
  if (ok) {
    feedback.updated('留言');
    saved.value = true;
    later(async () => {
      showEdit.value = false;
      await load();
    }, 680);
  }
}

async function onPin(m: BoardMessageDto) {
  const willPin = !m.pinned;
  const ok = await mutate({
    label: willPin ? '置顶' : '取消置顶',
    apply: () => {
      const idx = messages.value.findIndex(x => x.id === m.id);
      if (idx >= 0) messages.value[idx] = { ...messages.value[idx], pinned: willPin };
    },
    api: () => pinBoard({ id: m.id }),
  });
  if (ok) {
    notify.success(willPin ? '已置顶' : '已取消置顶');
    await load();
  }
}
async function onDelete(id: number) {
  const ok = await mutate({
    label: '删除留言',
    apply: () => {
      // 先标记 pop 动画，等 0.3s 动画播完再从本地移除；修复原「先移除导致动画永不触发」
      poppingId.value = id;
      later(() => {
        messages.value = messages.value.filter(m => m.id !== id);
        poppingId.value = null;
      }, 300);
    },
    api: () => deleteBoard(id),
  });
  if (ok) feedback.deleted('留言');
}

async function load() {
  loading.value = true;
  try {
    const p = await listBoard({ page: 1, pageSize: 300 });
    messages.value = p.items;
  } finally { loading.value = false; }
}
useOfflineSyncRefresh('board', load);

/** 下拉刷新：done 由 PullRefresh 传入，必须调用以收起指示器 */
async function onRefresh(done?: () => void) {
  try {
    await load();
  } finally {
    done?.();
  }
}

// 点击空白处收起表情选择器
function onDocClick(e: MouseEvent) {
  if (reactingId.value == null) return;
  const el = e.target as HTMLElement | null;
  if (el && el.closest('.react-wrap')) return;
  reactingId.value = null;
}

useStaggerEnter(container, '.block', { stagger: 0.1, y: 16 });
useStaggerEnter(container, '.msg', { stagger: 0.05, y: 12 });
const { useModuleSync } = useRealtime();
onMounted(async () => {
  await load();
  useModuleSync('board', { items: messages, getId: (i) => i.id, load, map: overlaySyncMap });
  // 伴侣发来新留言时，消息卡错落入场（避开编辑区 composer）
  useSyncSettle('board', container, messages, '.msg');
  document.addEventListener('click', onDocClick);
});
onUnmounted(() => {
  pendingTimers.forEach((id) => clearTimeout(id));
  pendingTimers.clear();
  document.removeEventListener('click', onDocClick);
});
</script>

<style scoped>
/* 品牌条外边距复原：历史值（旧代码里视图内 .brand 声明晚于 .block，margin-bottom 8px 胜出） */
.brand.block { margin-top: 24px; margin-bottom: 8px; }
.board-page { max-width: var(--container-read); margin: 0 auto; }
.block { margin: 24px 0; }

/* 品牌条 */

.board-rel { color: var(--color-rose); opacity: 0.85; }
.lead { margin: 0 0 16px; font-size: var(--text-sm); color: var(--color-ink-3); }

/* 统计瓷砖 */
.stats { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }

.tabs { margin-bottom: 16px; }

.composer { padding: 16px; margin-bottom: 16px; }
.composer-bar { display: flex; align-items: center; justify-content: space-between; gap: 12px; margin-top: 12px; }
.composer-actions { display: flex; align-items: center; gap: 10px; }
.colors { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
.swatch {
  width: 22px; height: 22px; border-radius: 50%; cursor: pointer; border: 2px solid transparent;
  box-shadow: 0 0 0 1px var(--color-border); transition: transform var(--dur-micro) var(--ease-love);
}
.swatch.on { border-color: var(--color-ink); transform: scale(1.12); }
/* 选色光晕扩散：使用当前色作为 --c，选中瞬间光晕由内向外扩散 */
.swatch:not(.none).on {
  animation: swatch-spread var(--fx-dur-pop, 320ms) var(--fx-ease-out, ease);
  box-shadow: 0 0 0 3px var(--c), 0 0 14px 3px color-mix(in srgb, var(--c) 45%, transparent);
}
@keyframes swatch-spread {
  0%   { box-shadow: 0 0 0 0 var(--c), 0 0 0 0 transparent; }
  60%  { box-shadow: 0 0 0 4px var(--c), 0 0 22px 7px color-mix(in srgb, var(--c) 60%, transparent); }
  100% { box-shadow: 0 0 0 3px var(--c), 0 0 14px 3px color-mix(in srgb, var(--c) 45%, transparent); }
}
.swatch.none { background: var(--color-surface-2); color: var(--color-ink-3); font-size: var(--text-2xs); display: grid; place-items: center; }

.wall { display: flex; flex-direction: column; gap: 12px; }
.msg {
  padding: 16px 16px;
  transition: transform var(--dur-pop) var(--ease-love), box-shadow var(--dur-pop) var(--ease-love); overflow: hidden;
}
/* 票根：左右半圆缺口 */
.msg::before, .msg::after {
  content: ""; position: absolute; top: 50%; transform: translateY(-50%);
  width: 16px; height: 16px; border-radius: 50%;
  background: var(--color-rose-soft); z-index: 2;
}
.msg::before { left: -8px; }
.msg::after { right: -8px; }
/* 语义升级：不再用左边色条区分归属，mine 改为浅可可底色（finesse side-stripe 审计） */
.msg.mine { background: color-mix(in srgb, var(--color-cocoa) 6%, var(--color-surface)); }
.msg.pinned { background: color-mix(in srgb, var(--color-rose-soft) 40%, var(--color-surface)); }
html:not(.reduce-motion) .msg:hover { transform: translateY(-3px); box-shadow: var(--elev-3); }
.msg.pop { animation: msgPop 0.3s var(--ease-love); }
@keyframes msgPop { 0% { opacity: 1; } 50% { opacity: 0.25; } 100% { opacity: 1; } }
.msg-top { display: flex; align-items: center; gap: 8px; }
.pin-tag { display: inline-flex; align-items: center; gap: 3px; font-size: var(--text-2xs); color: var(--color-rose-text); background: var(--color-rose-soft); padding: 2px 8px; border-radius: 999px; }
.mine-tag { display: inline-flex; align-items: center; font-size: var(--text-2xs); font-weight: 700; color: var(--color-on-primary); background: var(--color-cocoa); padding: 2px 7px; border-radius: 999px; }
.author { font-weight: 600; color: var(--color-ink); font-size: var(--text-sm); }
.time { margin-left: auto; font-size: var(--text-2xs); font-family: var(--font-mono); }
.msg-body { margin: 8px 0 0; white-space: pre-wrap; line-height: 1.6; color: var(--color-ink); }
.msg-img { width: 100%; border-radius: 12px; object-fit: cover; max-height: 260px; margin-top: 8px; }

/* 已产生的反应胶囊 */
.msg-reactions { display: flex; flex-wrap: wrap; gap: 6px; margin-top: 10px; }
.reaction-pill {
  display: inline-flex; align-items: center; gap: 4px; cursor: pointer;
  border: 1px solid var(--color-border); padding: 3px 8px 3px 6px; border-radius: 999px;
  font-size: var(--text-xs); background: var(--color-surface-2); color: var(--color-ink-2);
  transition: background-color var(--dur-micro) var(--ease-love), border-color var(--dur-micro) var(--ease-love), color var(--dur-micro) var(--ease-love), transform var(--dur-micro) var(--ease-love), box-shadow var(--dur-micro) var(--ease-love);
}
.reaction-pill:hover { border-color: var(--color-rose-soft); background: var(--color-rose-soft); }
.reaction-pill.mine { background: var(--color-rose-soft); border-color: var(--color-rose-text); color: var(--color-rose-text); }
.reaction-pill .reaction-count { font-variant-numeric: tabular-nums; font-weight: 600; }
/* 我的反应：更明显的描边光环，区别于他人的中立胶囊 */
.reaction-pill.mine { box-shadow: 0 0 0 2px var(--color-rose-soft); }
/* 计数变化弹一下：点击反应时数字+胶囊轻微放大回落 */
.reaction-pill.bump { animation: reaction-bump 0.36s var(--ease-love); }
@keyframes reaction-bump {
  0% { transform: scale(1); }
  35% { transform: scale(1.22); }
  100% { transform: scale(1); }
}
html.reduce-motion .reaction-pill.bump { animation: none; }

.msg-actions { display: flex; flex-wrap: wrap; gap: 8px; margin-top: 10px; }
.react-wrap { position: relative; display: inline-flex; }
.msg-btn {
  display: inline-flex; align-items: center; gap: 5px; cursor: pointer;
  border: 1px solid var(--color-border); padding: 6px 12px; border-radius: var(--radius-md);
  font-size: var(--text-sm); background: var(--color-surface-2); color: var(--color-ink-2);
  box-shadow: 0 1px 2px rgba(31, 41, 55, 0.04);
  transition: background-color var(--dur-micro) var(--ease-love), border-color var(--dur-micro) var(--ease-love), color var(--dur-micro) var(--ease-love), transform var(--dur-micro) var(--ease-love), box-shadow var(--dur-micro) var(--ease-love);
}
.msg-btn:active { transform: scale(0.98); }
.msg-btn:hover { color: var(--color-rose-text); border-color: var(--color-rose-soft); background: var(--color-rose-soft); }
.msg-btn.danger { color: var(--color-rose-text); }
.msg-btn.react-trigger.on { color: var(--color-rose-text); border-color: var(--color-rose-soft); background: var(--color-rose-soft); }

/* 表情选择器弹层 */
.reaction-picker {
  position: absolute; top: calc(100% + 6px); left: 0; z-index: 20;
  display: flex; gap: 2px; padding: 6px;
  background: var(--color-surface); border: 1px solid var(--color-border);
  border-radius: var(--radius-md); box-shadow: var(--elev-3);
}
.reaction-opt {
  display: grid; place-items: center; width: 32px; height: 32px; cursor: pointer;
  border: none; background: transparent; border-radius: var(--radius-sm);
  transition: transform var(--dur-micro) var(--ease-love), background var(--dur-micro) var(--ease-love);
}
html:not(.reduce-motion) .reaction-opt:hover { transform: scale(1.18); background: var(--color-surface-2); }
.reaction-opt.active { background: var(--color-rose-soft); }

.edit-color-block { display: flex; flex-direction: column; gap: 8px; }
.edit-color-label { font-size: var(--text-sm); font-weight: 500; color: var(--color-ink-2); padding-left: 2px; }

@media (max-width: 767px) {
  .composer-bar { flex-direction: column; align-items: stretch; }
  .stats { grid-template-columns: minmax(0, 1fr); }
}
</style>
