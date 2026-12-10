<template>
  <div class="love-loader" :style="{ '--main-size': size }" aria-hidden="true">
    <span v-for="i in 9" :key="i" class="text"><span>{{ word }}</span></span>
    <div class="line"></div>
  </div>
</template>

<script setup>
defineProps({
  word: { type: String, default: 'FOREVER' },
  size: { type: String, default: '3.2em' }
})
</script>

<style scoped>
.love-loader {
  --text-color: var(--color-rose, #ff6f7d);
  --shine-color: rgba(255, 111, 125, 0.35);
  --shadow-color: #f5c6cc;
  display: flex;
  justify-content: center;
  align-items: center;
  overflow: hidden;
  user-select: none;
  position: relative;
  font-weight: 900;
  text-transform: uppercase;
  color: var(--text-color);
  /* 原先这里用 em（相对 fontSize），但 CSS 内部又用 calc(var(--main-size)/N) 二次缩放，
     导致实际字号被缩小 10~20 倍 —— 截图里只剩一条红线、"FOREVER" 字几乎不可见。
     改为全程以 --main-size 为唯一尺寸源，容器与文字用同一把尺。 */
  font-size: var(--main-size, 3.2em);
  width: calc(var(--main-size, 3.2em) * 2.3);
  height: var(--main-size, 3.2em);
  filter: drop-shadow(0 0 0.05em var(--shine-color));
}
.love-loader .text {
  display: flex;
  align-items: center;
  justify-content: center;
  text-align: center;
  white-space: nowrap;
  overflow: hidden;
  position: absolute;
}
.love-loader .text:nth-child(1) { clip-path: polygon(0% 0%, 11.11% 0%, 11.11% 100%, 0% 100%); font-size: calc(var(--main-size, 3.2em) / 20); margin-left: -2.1em; opacity: 0.6; }
.love-loader .text:nth-child(2) { clip-path: polygon(11.11% 0%, 22.22% 0%, 22.22% 100%, 11.11% 100%); font-size: calc(var(--main-size, 3.2em) / 16); margin-left: -0.98em; opacity: 0.7; }
.love-loader .text:nth-child(3) { clip-path: polygon(22.22% 0%, 33.33% 0%, 33.33% 100%, 22.22% 100%); font-size: calc(var(--main-size, 3.2em) / 13); margin-left: -0.33em; opacity: 0.8; }
.love-loader .text:nth-child(4) { clip-path: polygon(33.33% 0%, 44.44% 0%, 44.44% 100%, 33.33% 100%); font-size: calc(var(--main-size, 3.2em) / 11); margin-left: -0.05em; opacity: 0.9; }
.love-loader .text:nth-child(5) { clip-path: polygon(44.44% 0%, 55.55% 0%, 55.55% 100%, 44.44% 100%); font-size: calc(var(--main-size, 3.2em) / 10); margin-left: 0em; opacity: 1; }
.love-loader .text:nth-child(6) { clip-path: polygon(55.55% 0%, 66.66% 0%, 66.66% 100%, 55.55% 100%); font-size: calc(var(--main-size, 3.2em) / 11); margin-left: 0.05em; opacity: 0.9; }
.love-loader .text:nth-child(7) { clip-path: polygon(66.66% 0%, 77.77% 0%, 77.77% 100%, 66.66% 100%); font-size: calc(var(--main-size, 3.2em) / 13); margin-left: 0.33em; opacity: 0.8; }
.love-loader .text:nth-child(8) { clip-path: polygon(77.77% 0%, 88.88% 0%, 88.88% 100%, 77.77% 100%); font-size: calc(var(--main-size, 3.2em) / 16); margin-left: 0.98em; opacity: 0.7; }
.love-loader .text:nth-child(9) { clip-path: polygon(88.88% 0%, 100% 0%, 100% 100%, 88.88% 100%); font-size: calc(var(--main-size, 3.2em) / 20); margin-left: 2.1em; opacity: 0.6; }
.love-loader .text span {
  font-family: 'Courier New', monospace;
  animation:
    scrolling 2s cubic-bezier(0.1, 0.6, 0.9, 0.4) infinite,
    shadow 2s cubic-bezier(0.1, 0.6, 0.9, 0.4) infinite;
}
.love-loader .text:nth-child(1) span { background: linear-gradient(to right, var(--text-color) 4%, var(--shadow-color) 7%); background-size: 200% auto; background-clip: text; color: transparent; }
.love-loader .text:nth-child(2) span { background: linear-gradient(to right, var(--text-color) 9%, var(--shadow-color) 13%); background-size: 200% auto; background-clip: text; color: transparent; }
.love-loader .text:nth-child(3) span { background: linear-gradient(to right, var(--text-color) 15%, var(--shadow-color) 18%); background-size: 200% auto; background-clip: text; color: transparent; }
.love-loader .text:nth-child(4) span { background: linear-gradient(to right, var(--text-color) 20%, var(--shadow-color) 23%); background-size: 200% auto; background-clip: text; color: transparent; }
.love-loader .text:nth-child(6) span { background: linear-gradient(to right, var(--shadow-color) 29%, var(--text-color) 32%); background-size: 200% auto; background-clip: text; color: transparent; }
.love-loader .text:nth-child(7) span { background: linear-gradient(to right, var(--shadow-color) 34%, var(--text-color) 37%); background-size: 200% auto; background-clip: text; color: transparent; }
.love-loader .text:nth-child(8) span { background: linear-gradient(to right, var(--shadow-color) 39%, var(--text-color) 42%); background-size: 200% auto; background-clip: text; color: transparent; }
.love-loader .text:nth-child(9) span { background: linear-gradient(to right, var(--shadow-color) 45%, var(--text-color) 48%); background-size: 200% auto; background-clip: text; color: transparent; }
.love-loader .line {
  position: relative;
  display: flex;
  align-items: center;
  justify-content: center;
  overflow: hidden;
  height: 0.05em;
  width: calc(var(--main-size, 3.2em) / 2);
  margin-top: 0.9em;
  border-radius: 0.05em;
}
.love-loader .line::before {
  content: "";
  position: absolute;
  height: 100%;
  width: 100%;
  background-color: var(--text-color);
  opacity: 0.3;
}
.love-loader .line::after {
  content: "";
  position: absolute;
  height: 100%;
  width: 100%;
  background-color: var(--text-color);
  border-radius: 0.05em;
  transform: translateX(-90%);
  animation: wobble 2s cubic-bezier(0.5, 0.8, 0.5, 0.2) infinite;
}
@keyframes wobble {
  0% { transform: translateX(-90%); }
  50% { transform: translateX(90%); }
  100% { transform: translateX(-90%); }
}
@keyframes scrolling {
  0% { transform: translateX(-100%); }
  100% { transform: translateX(100%); }
}
@keyframes shadow {
  0% { background-position: -98% 0; }
  100% { background-position: 102% 0; }
}
</style>
