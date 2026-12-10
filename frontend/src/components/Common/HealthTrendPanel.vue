<template>
  <section class="health-panel love-card block">
    <div class="hp-head">
      <span class="hp-eyebrow">HEALTH · 关系趋势</span>
      <span class="hp-badge">不打分 · 不比较</span>
    </div>
    <h2 class="hp-title">最近六个月的记录</h2>
    <p class="hp-summary">{{ health?.trendText ?? '正在整理记录…' }}</p>
    <div v-if="health" class="hp-chart" role="img" aria-label="每月互动次数趋势">
      <div v-for="m in health.months" :key="m.label" class="hp-col" :title="`${m.label}：${m.interactions} 次互动`">
        <div class="hp-bar" :style="{ height: `${barHeight(m.interactions)}%` }"></div>
        <span class="hp-label">{{ m.label.slice(5) }}月</span>
      </div>
    </div>
    <div v-if="health" class="hp-foot">
      共 {{ health.totalInteractions }} 次互动 · {{ health.twoWayMonths }} 个月双方都有记录 · 只描述趋势，不代表关系好坏
    </div>
  </section>
</template>

<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { getRelationshipHealth, type RelationshipHealth } from '@/api/relationshipHealth';

const health = ref<RelationshipHealth | null>(null);

onMounted(async () => {
  try {
    health.value = await getRelationshipHealth(6);
  } catch {
    health.value = null;
  }
});

function barHeight(value: number): number {
  if (!health.value) return 0;
  const max = Math.max(1, ...health.value.months.map((m) => m.interactions));
  return Math.max(4, Math.round((value / max) * 100));
}
</script>

<style scoped>
.health-panel { padding: var(--space-5); margin-bottom: var(--space-5); }
.hp-head { display: flex; align-items: center; justify-content: space-between; gap: var(--space-3); }
.hp-eyebrow { color: var(--color-ink-3); font-size: var(--text-2xs); letter-spacing: 0.08em; }
.hp-badge {
  padding: var(--space-1) var(--space-3);
  border-radius: var(--radius-pill);
  background: var(--color-mist);
  color: var(--color-ink-2);
  font-size: var(--text-2xs);
}
.hp-title { margin-top: var(--space-3); color: var(--color-ink); font-size: var(--text-lg); }
.hp-summary { margin-top: var(--space-2); color: var(--color-ink-2); font-size: var(--text-sm); }
.hp-chart {
  display: flex;
  align-items: flex-end;
  gap: var(--space-3);
  height: 9rem;
  margin-top: var(--space-4);
}
.hp-col { flex: 1; display: flex; flex-direction: column; align-items: center; justify-content: flex-end; height: 100%; gap: var(--space-2); }
.hp-bar {
  width: 100%;
  max-width: 2.5rem;
  min-height: 0.25rem;
  border-radius: var(--radius-md);
  background: var(--color-rose-soft);
  border-top: 2px solid var(--color-rose);
}
.hp-label { color: var(--color-ink-3); font-size: var(--text-2xs); }
.hp-foot { margin-top: var(--space-3); color: var(--color-ink-3); font-size: var(--text-2xs); }
</style>
