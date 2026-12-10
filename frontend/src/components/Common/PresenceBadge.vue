<template>
  <div class="presence-badge" :class="`is-${state}`" role="status" :aria-label="label">
    <span class="dot" aria-hidden="true"></span>
    <span class="text">{{ label }}</span>
    <span v-if="typingIn" class="typing">{{ typingLabel }}</span>
  </div>
</template>

<script setup lang="ts">
import { computed } from 'vue';
import { useRealtime } from '@/composables/useRealtime';

const { partnerState, partnerTypingIn } = useRealtime();

const state = computed(() => partnerState.value);
const typingIn = computed(() => partnerTypingIn.value);

const label = computed(() => {
  switch (state.value) {
    case 'online': return 'TA 在线';
    case 'away': return 'TA 暂时离开';
    case 'busy': return 'TA 忙碌中';
    default: return 'TA 离线';
  }
});

const typingLabel = computed(() => {
  if (!typingIn.value) return '';
  const map: Record<string, string> = {
    diary: '正在写日记',
    board: '正在留言',
    message: '正在发消息',
    comment: '正在评论',
  };
  return map[typingIn.value] ?? '正在输入…';
});
</script>

<style scoped>
.presence-badge {
  display: inline-flex;
  align-items: center;
  gap: var(--space-2);
  padding: var(--space-1) var(--space-3);
  border-radius: var(--radius-pill);
  background: var(--color-surface-glass);
  border: 1px solid var(--color-border-subtle);
  color: var(--color-ink-2);
  font-size: var(--text-2xs);
  line-height: 1.2;
  white-space: nowrap;
}
.dot {
  width: 0.5rem;
  height: 0.5rem;
  border-radius: var(--radius-full);
  background: var(--color-ink-3);
  flex-shrink: 0;
}
.is-online .dot { background: var(--color-status-online); }
.is-away .dot { background: var(--color-status-warn); }
.is-busy .dot { background: var(--color-rose); }
.text { font-weight: 600; }
.typing {
  color: var(--color-rose-text);
  font-style: italic;
}
</style>
