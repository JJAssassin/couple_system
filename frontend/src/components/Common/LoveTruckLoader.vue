<template>
  <div class="truck-loader" role="status" aria-label="加载中">
    <div class="truck-wrapper">
      <!-- 卡车车身 -->
      <div class="truck-body">
        <svg viewBox="0 0 130 64" fill="none" xmlns="http://www.w3.org/2000/svg">
          <!-- 货箱 -->
          <rect x="16" y="4" width="74" height="42" rx="6" fill="#ff8b96" />
          <rect x="24" y="10" width="58" height="30" rx="3" fill="#ffa3ac" opacity="0.55" />
          <!-- 货箱上的爱心（装的都是回忆） -->
          <path
            d="M53 12c-2.2-3.4-8-2-8 2.2 0 3.2 4 5.4 8 7.6 4-2.2 8-4.4 8-7.6 0-4.2-5.8-5.6-8-2.2z"
            fill="#fff"
            opacity="0.92"
          />
          <!-- 车头 -->
          <path d="M94 18h26a5 5 0 0 1 5 5v15a5 5 0 0 1-5 5h-26z" fill="#ff6f7d" />
          <!-- 车窗 -->
          <rect x="98" y="22" width="17" height="12" rx="3" fill="#fff" opacity="0.9" />
          <!-- 车灯 -->
          <rect x="118" y="30" width="6" height="4" rx="1" fill="#ffd9a0" />
          <!-- 底盘 -->
          <rect x="14" y="44" width="106" height="7" rx="3" fill="#d94a56" />
        </svg>
      </div>
      <!-- 轮胎 -->
      <div class="truck-tires">
        <svg viewBox="0 0 24 24" fill="none" xmlns="http://www.w3.org/2000/svg">
          <circle cx="12" cy="12" r="9" fill="#4a3a3d" />
          <circle cx="12" cy="12" r="4" fill="#ffb7be" />
        </svg>
        <svg viewBox="0 0 24 24" fill="none" xmlns="http://www.w3.org/2000/svg">
          <circle cx="12" cy="12" r="9" fill="#4a3a3d" />
          <circle cx="12" cy="12" r="4" fill="#ffb7be" />
        </svg>
      </div>
      <!-- 道路 -->
      <div class="road"></div>
      <!-- 路灯 -->
      <div class="lamp-post">
        <svg viewBox="0 0 20 90" fill="none" xmlns="http://www.w3.org/2000/svg">
          <rect x="8" y="10" width="4" height="78" rx="2" fill="#ff6f7d" opacity="0.85" />
          <circle cx="10" cy="6" r="5" fill="#ffd9a0" />
        </svg>
      </div>
    </div>
    <p v-if="tip" class="truck-tip">{{ tip }}</p>
  </div>
</template>

<script setup>
defineProps({ tip: { type: String, default: '' } })
</script>

<style scoped>
.truck-loader {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 10px;
}
.truck-wrapper {
  width: 200px;
  height: 100px;
  display: flex;
  flex-direction: column;
  position: relative;
  align-items: center;
  justify-content: flex-end;
  overflow-x: hidden;
}
/* 卡车车身：上下颠簸 */
.truck-body {
  width: 130px;
  height: fit-content;
  margin-bottom: 6px;
  animation: motion 1s linear infinite;
}
@keyframes motion {
  0% { transform: translateY(0px); }
  50% { transform: translateY(3px); }
  100% { transform: translateY(0px); }
}
.truck-tires {
  width: 130px;
  height: fit-content;
  display: flex;
  align-items: center;
  justify-content: space-between;
  padding: 0 10px 0 15px;
  position: absolute;
  bottom: 0;
}
.truck-tires svg {
  width: 24px;
}
.road {
  width: 100%;
  height: 1.5px;
  background-color: #e8b9bf;
  position: relative;
  bottom: 0;
  align-self: flex-end;
  border-radius: 3px;
}
.road::before {
  content: "";
  position: absolute;
  width: 20px;
  height: 100%;
  background-color: #e8b9bf;
  right: -50%;
  border-radius: 3px;
  animation: roadAnimation 1.4s linear infinite;
  border-left: 10px solid rgba(255, 255, 255, 0.9);
}
.road::after {
  content: "";
  position: absolute;
  width: 10px;
  height: 100%;
  background-color: #e8b9bf;
  right: -65%;
  border-radius: 3px;
  animation: roadAnimation 1.4s linear infinite;
  border-left: 4px solid rgba(255, 255, 255, 0.9);
}
.lamp-post {
  position: absolute;
  bottom: 0;
  right: -90%;
  height: 90px;
  animation: roadAnimation 1.4s linear infinite;
}
@keyframes roadAnimation {
  0% { transform: translateX(0px); }
  100% { transform: translateX(-350px); }
}
.truck-tip {
  font-size: 13px;
  color: var(--color-ink-2, #8a767b);
  letter-spacing: 0.02em;
}
</style>
