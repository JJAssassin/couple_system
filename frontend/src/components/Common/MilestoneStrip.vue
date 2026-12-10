<template>
  <section class="block">
    <IndSectionTitle label="恋爱里程碑" :led="true" />
    <div class="ms-strip">
      <div v-for="m in list" :key="m.days" class="ms" :class="{ reached: m.reached, peak: m.isPeak }" role="button" tabindex="0" :aria-label="m.title" @click="go" @keydown.enter.prevent="go" @keydown.space.prevent="go">
        <span class="ms-ico"><component :is="m.icon" :size="20" :stroke-width="1.8" /></span>
        <div class="ms-title">{{ m.title }}</div>
        <div class="ms-days">{{ m.days }} 天</div>
        <div v-if="m.reached" class="ms-tag">已达成 · {{ m.reachedDate }}</div>
        <template v-else>
          <div class="ms-bar"><i :style="{ '--bar-p': m.progress / 100 }"></i></div>
          <div class="ms-left">还差 {{ m.days - totalDays }} 天</div>
        </template>
      </div>
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed } from 'vue';
import { useRouter } from 'vue-router';
import { Heart, Star, Cake, Gem, Trophy, Sparkles, Leaf, Rainbow } from 'lucide-vue-next';
import IndSectionTitle from '@/components/industrial/IndSectionTitle.vue';

const props = defineProps<{ totalDays: number; loveStartTime?: string | null }>();
const router = useRouter();

const DEFS = [
  { days: 100, title: '百日之好', icon: Leaf },
  { days: 200, title: '二百日', icon: Sparkles },
  { days: 365, title: '一周年', icon: Cake },
  { days: 521, title: '我爱你', icon: Heart },
  { days: 730, title: '两周年', icon: Star },
  { days: 1000, title: '千日相伴', icon: Rainbow },
  { days: 1314, title: '一生一世', icon: Gem },
  { days: 1825, title: '五周年', icon: Trophy },
];

const list = computed(() => {
  const start = props.loveStartTime ? new Date(props.loveStartTime) : null;
  const startValid = start && !isNaN(start.getTime());
  const maxReached = Math.max(0, ...DEFS.map((d) => (props.totalDays >= d.days ? d.days : 0)));
  return DEFS.map((d) => {
    const reached = props.totalDays >= d.days;
    let reachedDate = '';
    if (reached && startValid) {
      const r = new Date(start!);
      r.setDate(r.getDate() + d.days);
      reachedDate = `${r.getMonth() + 1}月${r.getDate()}日`;
    }
    return {
      ...d,
      reached,
      reachedDate,
      progress: Math.min(100, Math.round((props.totalDays / d.days) * 100)),
      isPeak: reached && d.days === maxReached,
    };
  })
  // 主角卡置顶：最近达成的荣誉排第一个，其余按天数升序
  .sort((a, b) => (b.isPeak ? 1 : 0) - (a.isPeak ? 1 : 0) || a.days - b.days);
});

function go() {
  router.push('/anniversary');
}
</script>

<style scoped>
.ms-strip {
  display: flex;
  gap: 10px;
  overflow-x: auto;
  /* overflow-x:auto 会让 overflow-y 计算为 auto，悬停 translateY(-3px) 会被裁切；
     顶部留出空间让抬升动效完整显示（底部留白给横向滚动条） */
  padding: 8px 0 6px;
  scroll-snap-type: x mandatory;
}
.ms {
  flex: 0 0 134px;
  scroll-snap-align: start;
  cursor: pointer;
  background: var(--color-surface);
  border: 1px solid var(--color-border);
  border-radius: var(--radius-md);
  padding: 16px 12px;
  text-align: center;
  box-shadow: var(--elev-2);
  transition: transform var(--dur-pop) var(--spring-smooth), box-shadow var(--dur-pop) var(--spring-smooth), border-color var(--dur-pop) var(--spring-smooth);
}
html:not(.reduce-motion) .ms:hover {
  transform: translateY(-2px);
}
/* 已达成：只给一层很轻的玫瑰底 + 淡玫瑰描边。
   2026-12 调整：原先直接用满色 var(--color-rose) 描边，而一对情侣的里程碑**通常全部已达成**
   —— 实测 6 张卡整排都是粉框，与全站「暖灰描边 + 玫瑰仅作点缀」的卡片语言冲突，
   粉色从「强调」退化成「底噪」，真正该突出的主角卡（.ms.peak）反而淹没其中。
   现在已达成只做弱化提示，把满色描边留给唯一的 peak 卡。 */
.ms.reached {
  background: linear-gradient(160deg, var(--color-rose-soft), var(--color-surface) 72%);
  border-color: color-mix(in srgb, var(--color-rose) 32%, transparent);
}
/* 最近达成的节点升格为主角卡：同族更强视觉权重，解除整排同质。
   （注：此前 .ms.peak 整块被重复定义了两次 —— 后一份覆盖前一份且内容完全相同，属死代码，已合并。） */
.ms.peak {
  flex-basis: 158px;
  background: linear-gradient(170deg, var(--color-rose-soft), var(--color-surface) 72%);
  border: 1.5px solid var(--color-rose);
  box-shadow: 0 10px 26px -10px rgba(255, 111, 125, 0.5);
}
.ms.peak .ms-ico { color: var(--color-rose-text); }
.ms.peak .ms-days { color: var(--color-rose-text); }
.ms.peak .ms-tag { color: var(--color-rose-text); font-weight: 600; }
.ms-ico {
  color: var(--color-rose-text);
  display: inline-flex;
}
.ms-title {
  font-weight: 600;
  font-size: 13px;
  color: var(--color-ink);
  margin-top: 4px;
}
.ms-days {
  font-size: 12px;
  color: var(--color-ink-3);
  font-family: var(--font-mono);
}
.ms.reached .ms-days {
  color: var(--color-rose-text);
}
.ms-tag {
  font-size: 11px;
  color: var(--color-rose-text);
  margin-top: 8px;
}
.ms-bar {
  height: 6px;
  border-radius: 999px;
  background: var(--color-mist);
  margin-top: 8px;
  overflow: hidden;
}
.ms-bar i {
  display: block;
  height: 100%;
  width: 100%;
  border-radius: 999px;
  background: linear-gradient(90deg, var(--color-rose-vivid), var(--color-rose));
  transform-origin: left center;
  transform: scaleX(var(--bar-p, 0));
  transition: transform var(--dur-page) var(--ease-love);
}
.ms-left {
  font-size: 11px;
  color: var(--color-ink-3);
  margin-top: 6px;
}
</style>
