<template>
  <div
    class="glass-bar"
    :class="{ 'glass-bar--floating': floating, 'glass-bar--hidden': floating && hidden }"
    role="toolbar"
    aria-label="快捷操作"
    @mouseenter="pin = true"
    @mouseleave="pin = false; armHide()"
  >
    <button
      v-for="(it, i) in items"
      :key="it.label"
      class="gb-btn"
      :class="'gb-btn--' + (i + 1)"
      type="button"
      :aria-label="it.label"
      :title="it.label"
      @click="go(it.route)"
    >
      <component :is="it.icon" :size="21" :stroke-width="2" />
    </button>
  </div>
</template>

<script setup>
import { ref, onMounted, onUnmounted } from 'vue'
import { useRouter } from 'vue-router'
import { BookOpen, Star, CheckSquare, Heart, MessageCircle } from 'lucide-vue-next'

const router = useRouter()
const props = defineProps({ floating: { type: Boolean, default: false } })
const items = [
  { icon: BookOpen, label: '写日记', route: '/diary' },
  { icon: Star, label: '许个愿', route: '/wish' },
  { icon: CheckSquare, label: '加待办', route: '/todo' },
  { icon: Heart, label: '纪念日', route: '/anniversary' },
  { icon: MessageCircle, label: '留言墙', route: '/board' },
]
function go(route) {
  router.push(route)
}

// 半隐藏：滚动时浮现，停止 1.5s 后淡出；悬停保持
const hidden = ref(true)
const pin = ref(false)
let timer = null
function armHide() {
  if (timer) clearTimeout(timer)
  timer = setTimeout(() => {
    if (!pin.value) hidden.value = true
  }, 1500)
}
function onScroll() {
  hidden.value = false
  if (timer) clearTimeout(timer)
  timer = setTimeout(() => {
    if (!pin.value) hidden.value = true
  }, 1500)
}
onMounted(() => {
  if (!props.floating) return
  // 内容区独立滚动容器：捕获阶段监听任意元素的 scroll
  window.addEventListener('scroll', onScroll, { passive: true, capture: true })
  window.addEventListener('touchmove', onScroll, { passive: true, capture: true })
})
onUnmounted(() => {
  if (timer) clearTimeout(timer)
  window.removeEventListener('scroll', onScroll, { capture: true })
  window.removeEventListener('touchmove', onScroll, { capture: true })
})
</script>

<style scoped>
.glass-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 4px;
  width: min(400px, 100%);
  margin: 0 auto;
  padding: 8px 12px;
  border-radius: 999px;
  background: var(--glass-surface, rgba(255, 255, 255, 0.72));
  -webkit-backdrop-filter: blur(14px) saturate(180%);
  backdrop-filter: blur(14px) saturate(180%);
  box-shadow: 0 8px 24px -12px rgba(122, 100, 98, 0.35), 0 0 0 1px rgba(255, 255, 255, 0.6) inset;
  transition: box-shadow 0.3s ease, background 0.3s ease;
}
.glass-bar:hover {
  box-shadow: 0 12px 32px -12px rgba(122, 100, 98, 0.45), 0 0 0 1px rgba(255, 255, 255, 0.7) inset;
  background: rgba(255, 255, 255, 0.85);
}
.glass-bar--floating {
  position: fixed;
  left: 50%;
  bottom: 28px;
  z-index: 40;
  width: min(360px, calc(100vw - 160px));
  padding: 6px 10px;
  box-shadow: 0 12px 32px -14px rgba(122, 100, 98, 0.45), 0 0 0 1px rgba(255, 255, 255, 0.65) inset;
  transform: translateX(-50%) translateY(0);
  opacity: 1;
  transition: transform 0.45s cubic-bezier(0.22, 1, 0.36, 1), opacity 0.4s ease, box-shadow 0.3s ease, background 0.3s ease;
}
.glass-bar--floating.glass-bar--hidden {
  transform: translateX(-50%) translateY(calc(100% + 32px));
  opacity: 0;
  pointer-events: none;
}
.gb-btn {
  display: grid;
  place-items: center;
  width: 44px;
  height: 44px;
  border: none;
  border-radius: 50%;
  background: transparent;
  color: var(--color-rose, #ff6f7d);
  cursor: pointer;
  transition: transform 0.25s ease, color 0.25s ease, background 0.25s ease, box-shadow 0.25s ease;
}
.gb-btn:hover {
  color: var(--color-rose-vivid, #ff5e72);
  background: rgba(255, 111, 125, 0.1);
}
/* 每个按钮不同动效（Uiverse 素材同款） */
.gb-btn--1:hover { transform: scale(1.15); }
.gb-btn--2:hover { transform: rotate(12deg); }
.gb-btn--3:hover { transform: translateY(-3px); box-shadow: 0 8px 16px -6px rgba(255, 111, 125, 0.45); }
.gb-btn--4:hover { transform: scale(1.12) rotate(-6deg); }
.gb-btn--5:hover { transform: rotate(180deg); }
</style>
