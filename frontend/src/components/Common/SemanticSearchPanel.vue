<template>
  <section class="search-panel love-card block">
    <div class="sp-head">
      <span class="sp-eyebrow">SEARCH · 自然语言回忆</span>
      <span class="sp-badge">仅搜你们的记录</span>
    </div>
    <div class="sp-form">
      <input v-model="query" type="search" placeholder="例如：我们第一次看海是什么时候" @keydown.enter="search" />
      <NeumorphGlowButton type="button" :disabled="loading || !query.trim()" @click="search">
        {{ loading ? '查找中…' : '找一找' }}
      </NeumorphGlowButton>
    </div>
    <div v-if="hits.length" class="sp-hits">
      <article v-for="hit in hits" :key="`${hit.module}-${hit.id}`" class="sp-hit">
        <div class="sp-hit-top">
          <span class="sp-module">{{ moduleLabel[hit.module] ?? hit.module }}</span>
          <span class="sp-title">{{ hit.title }}</span>
        </div>
        <p class="sp-snippet">{{ hit.snippet }}</p>
      </article>
    </div>
    <p v-else-if="searched" class="sp-empty">没有找到相关记录。试试更短的关键词，或先去记一笔。</p>
    <p class="sp-foot">私密内容不会出现在搜索结果里；默认不调用外部 Embedding 服务。</p>
    <p v-if="error" class="sp-error" role="alert">{{ error }}</p>
  </section>
</template>

<script setup lang="ts">
import { ref } from 'vue';
import NeumorphGlowButton from '@/components/Common/NeumorphGlowButton.vue';
import { semanticSearch, type SearchHit } from '@/api/semanticSearch';

const query = ref('');
const hits = ref<SearchHit[]>([]);
const loading = ref(false);
const searched = ref(false);
const error = ref('');

const moduleLabel: Record<string, string> = {
  diary: '日记', wish: '愿望', board: '留言', placevisit: '足迹',
};

async function search() {
  if (!query.value.trim()) return;
  loading.value = true;
  error.value = '';
  try {
    hits.value = await semanticSearch(query.value.trim());
    searched.value = true;
  } catch {
    error.value = '搜索失败，请稍后再试';
  } finally {
    loading.value = false;
  }
}
</script>

<style scoped>
.search-panel { padding: var(--space-5); margin-bottom: var(--space-5); }
.sp-head { display: flex; align-items: center; justify-content: space-between; gap: var(--space-3); }
.sp-eyebrow { color: var(--color-ink-3); font-size: var(--text-2xs); letter-spacing: 0.08em; }
.sp-badge {
  padding: var(--space-1) var(--space-3);
  border-radius: var(--radius-pill);
  background: var(--color-mist);
  color: var(--color-ink-2);
  font-size: var(--text-2xs);
}
.sp-form { display: flex; flex-wrap: wrap; align-items: center; gap: var(--space-3); margin-top: var(--space-4); }
.sp-form input {
  flex: 1;
  min-width: 14rem;
  padding: var(--space-3);
  border-radius: var(--radius-md);
  border: 1px solid var(--color-border);
  background: var(--color-surface);
  color: var(--color-ink);
  font-size: var(--text-sm);
}
.sp-hits { margin-top: var(--space-4); display: grid; gap: var(--space-3); }
.sp-hit { padding: var(--space-3); border-radius: var(--radius-md); background: var(--color-surface-glass); }
.sp-hit-top { display: flex; align-items: center; gap: var(--space-2); }
.sp-module {
  padding: var(--space-1) var(--space-2);
  border-radius: var(--radius-pill);
  background: var(--color-rose-soft);
  color: var(--color-rose-text);
  font-size: var(--text-2xs);
}
.sp-title { color: var(--color-ink); font-size: var(--text-sm); font-weight: 700; }
.sp-snippet { margin-top: var(--space-2); color: var(--color-ink-2); font-size: var(--text-xs); line-height: 1.7; }
.sp-empty, .sp-foot, .sp-error { margin-top: var(--space-3); color: var(--color-ink-3); font-size: var(--text-2xs); }
.sp-error { color: var(--color-rose-deep); }
</style>
