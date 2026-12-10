<template>
  <section class="assist-panel">
    <div class="assist-head">
      <span class="assist-title">沟通辅助 · 只给描述性建议</span>
      <span class="assist-badge">{{ assist?.crisisDetected ? '安全优先' : assist?.usedAi ? 'AI 草稿' : '模板草稿' }}</span>
    </div>

    <NeumorphGlowButton type="button" :disabled="loading" @click="load">
      {{ loading ? '正在整理…' : '生成沟通草稿' }}
    </NeumorphGlowButton>

    <template v-if="assist">
      <p class="assist-text" :class="{ crisis: assist.crisisDetected }">{{ assist.suggestion }}</p>
      <template v-if="!assist.crisisDetected && assist.ruleDraft">
        <div class="draft">
          <div class="draft-label">相处约定草稿（需你确认）</div>
          <p>{{ assist.ruleDraft }}</p>
        </div>
        <NeumorphGlowButton type="button" @click="accept">采纳为相处约定</NeumorphGlowButton>
      </template>
      <p class="disclaimer">不评判谁对谁错、不替代专业心理咨询；如涉及伤害或控制，请优先求助专业渠道。</p>
    </template>
    <p v-if="error" class="error" role="alert">{{ error }}</p>
  </section>
</template>

<script setup lang="ts">
import { ref } from 'vue';
import NeumorphGlowButton from '@/components/Common/NeumorphGlowButton.vue';
import { acceptConflictRuleDraft, getConflictAssist, type ConflictAssist } from '@/api/conflictAssist';

const props = defineProps<{ conflictId: number }>();
const emit = defineEmits<{ (e: 'accepted'): void }>();

const assist = ref<ConflictAssist | null>(null);
const loading = ref(false);
const error = ref('');

async function load() {
  loading.value = true;
  error.value = '';
  try {
    assist.value = await getConflictAssist(props.conflictId);
  } catch {
    error.value = '生成失败，请稍后再试';
  } finally {
    loading.value = false;
  }
}

async function accept() {
  if (!assist.value?.ruleDraft) return;
  try {
    await acceptConflictRuleDraft(props.conflictId, assist.value.ruleDraft);
    emit('accepted');
  } catch {
    error.value = '保存失败，请稍后再试';
  }
}
</script>

<style scoped>
.assist-panel { margin-top: var(--space-5); padding-top: var(--space-4); border-top: 1px solid var(--color-border-subtle); }
.assist-head { display: flex; align-items: center; justify-content: space-between; gap: var(--space-3); margin-bottom: var(--space-3); }
.assist-title { color: var(--color-ink); font-size: var(--text-sm); font-weight: 700; }
.assist-badge {
  padding: var(--space-1) var(--space-3);
  border-radius: var(--radius-pill);
  background: var(--color-mist);
  color: var(--color-ink-2);
  font-size: var(--text-2xs);
}
.assist-text { margin-top: var(--space-3); color: var(--color-ink-2); font-size: var(--text-sm); line-height: 1.8; }
.assist-text.crisis { color: var(--color-rose-deep); }
.draft { margin-top: var(--space-3); padding: var(--space-3); border-radius: var(--radius-md); background: var(--color-rose-tint); }
.draft-label { color: var(--color-rose-text); font-size: var(--text-2xs); }
.draft p { margin-top: var(--space-2); color: var(--color-ink); font-size: var(--text-sm); line-height: 1.7; }
.disclaimer { margin-top: var(--space-3); color: var(--color-ink-3); font-size: var(--text-2xs); }
.error { margin-top: var(--space-2); color: var(--color-rose-deep); font-size: var(--text-xs); }
</style>
