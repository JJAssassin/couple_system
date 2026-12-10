<template>
  <div class="love-success">
    <div class="ls-icon"><CheckCircle :size="22" /></div>
    <div class="ls-body">
      <div class="ls-title">{{ title }}</div>
      <div v-if="desc" class="ls-desc">{{ desc }}</div>
    </div>
  </div>
</template>

<script setup>
import { CheckCircle } from 'lucide-vue-next'
defineProps({ title: { type: String, required: true }, desc: { type: String, default: '' } })
</script>

<style scoped>
.love-success {
  display: flex;
  align-items: flex-start;
  gap: 10px;
  padding: 2px 0;
}
.ls-icon {
  flex: 0 0 auto;
  color: var(--color-rose, #ff6f7d);
  margin-top: 1px;
}
.ls-title {
  font-weight: 700;
  font-size: 14px;
  color: var(--color-rose-deep, #d94a56);
}
.ls-desc {
  margin-top: 4px;
  font-size: 13px;
  color: var(--color-ink-2, #8a767b);
  line-height: 1.45;
}
</style>
