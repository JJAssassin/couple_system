<template>
  <section class="memory-spotlight love-card block">
    <div class="ms-head">
      <span class="ms-eyebrow">MEMORY · 回忆生成</span>
      <span class="ms-badge">{{ story?.usedAi ? 'AI 整理' : '记录直述' }}</span>
    </div>
    <h2 class="ms-title">{{ story?.title ?? '一年前的今天' }}</h2>
    <p class="ms-body">{{ story?.narrative ?? (loading ? '正在翻找那一天的记录…' : '还没有可复述的回忆。') }}</p>
    <div v-if="story?.sources?.length" class="ms-sources">
      <span v-for="s in story.sources.slice(0, 4)" :key="s" class="ms-chip">{{ s }}</span>
    </div>
    <div v-if="story" class="ms-foot">
      建议推送时间 {{ String(story.suggestedSendHour).padStart(2, '0') }}:00 · 只使用已有记录，不编造事实
    </div>
  </section>
</template>

<script setup lang="ts">
import { onMounted, ref } from 'vue';
import { getOnThisDay, type MemoryStory } from '@/api/memory';

const story = ref<MemoryStory | null>(null);
const loading = ref(true);

onMounted(async () => {
  try {
    story.value = await getOnThisDay();
  } catch {
    story.value = null;
  } finally {
    loading.value = false;
  }
});
</script>

<style scoped>
.memory-spotlight { padding: var(--space-5); margin-bottom: var(--space-5); }
.ms-head { display: flex; align-items: center; justify-content: space-between; gap: var(--space-3); }
.ms-eyebrow { color: var(--color-ink-3); font-size: var(--text-2xs); letter-spacing: 0.08em; }
.ms-badge {
  padding: var(--space-1) var(--space-3);
  border-radius: var(--radius-pill);
  background: var(--color-rose-soft);
  color: var(--color-rose-text);
  font-size: var(--text-2xs);
}
.ms-title { margin-top: var(--space-3); color: var(--color-ink); font-size: var(--text-lg); }
.ms-body { margin-top: var(--space-2); color: var(--color-ink-2); font-size: var(--text-sm); line-height: 1.8; }
.ms-sources { display: flex; flex-wrap: wrap; gap: var(--space-2); margin-top: var(--space-3); }
.ms-chip {
  padding: var(--space-1) var(--space-3);
  border-radius: var(--radius-pill);
  background: var(--color-mist);
  color: var(--color-ink-2);
  font-size: var(--text-2xs);
}
.ms-foot { margin-top: var(--space-3); color: var(--color-ink-3); font-size: var(--text-2xs); }
</style>
