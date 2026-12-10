<template>
  <button class="wave-btn" @click="$emit('click')">
    <span>{{ label }}</span>
  </button>
</template>

<script setup>
defineProps({ label: { type: String, default: '' } })
defineEmits(['click'])
</script>

<style scoped>
.wave-btn {
  position: relative;
  width: 200px;
  height: 64px;
  padding: 0;
  border: none;
  cursor: pointer;
  background: transparent;
  -webkit-mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 200 110'%3E%3Cpath d='M100,100 C70,75 20,55 20,35 C20,18 38,10 55,10 C72,10 90,25 100,42 C110,25 128,10 145,10 C162,10 180,18 180,35 C180,55 130,75 100,100 Z' fill='black'/%3E%3C/svg%3E") no-repeat 50% 50%;
  mask: url("data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 200 110'%3E%3Cpath d='M100,100 C70,75 20,55 20,35 C20,18 38,10 55,10 C72,10 90,25 100,42 C110,25 128,10 145,10 C162,10 180,18 180,35 C180,55 130,75 100,100 Z' fill='black'/%3E%3C/svg%3E") no-repeat 50% 50%;
  -webkit-mask-size: 100% 100%;
  mask-size: 100% 100%;
  overflow: hidden;
  transform: translateY(4px);
}
.wave-btn span {
  position: absolute;
  width: 100%;
  font-size: 14px;
  font-weight: 600;
  letter-spacing: 2px;
  left: 50%;
  top: 50%;
  text-align: center;
  transform: translate(-50%, -50%);
  color: var(--color-rose, #ff6f7d);
  transition: color 0.8s ease;
  z-index: 2;
}
.wave-btn::before {
  content: '';
  position: absolute;
  width: 0;
  height: 100%;
  background: var(--color-rose, #ff6f7d);
  left: 50%;
  top: 50%;
  transform: translate(-50%, -50%);
  transition: width 0.8s ease;
  z-index: 1;
}
.wave-btn::after {
  content: '';
  position: absolute;
  left: 0;
  right: 0;
  bottom: 0;
  box-shadow: 0 0 0 0 rgba(255, 111, 125, 0);
  transition: box-shadow 1.2s ease;
  z-index: 0;
}
.wave-btn:hover::before { width: 100%; }
.wave-btn:hover span { color: #fff; }
.wave-btn:hover::after {
  box-shadow: 0 -10px 40px 8px rgba(255, 111, 125, 0.4);
}
</style>
