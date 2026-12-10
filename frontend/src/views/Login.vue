<template>
  <div class="login-wrap">
    <!-- 极淡氛围光，呼应全站浪漫柔光语言 -->
    <div class="login-aurora" aria-hidden="true" />
    <FloatingHearts class="login-hearts" :count="10" />
    <div class="login-card">
      <div class="brand-mark"><Heart :size="40" fill="currentColor" :stroke-width="0" /></div>
      <LoveLoader class="login-loader" word="FOREVER" size="2.6em" />
      <h1>我们的小世界</h1>
      <p class="sub-text">登录，开启专属回忆</p>
      <form @submit.prevent="onSubmit">
        <label for="login-user">账号</label>
        <span class="uvi-input-draw">
          <input id="login-user" v-model="userName" placeholder="partner_a / partner_b" autocomplete="username" />
        </span>
        <label for="login-pass">密码</label>
        <span class="uvi-input-draw">
          <input id="login-pass" v-model="password" type="password" placeholder="默认 123456" autocomplete="current-password" />
        </span>
        <div class="login-submit-slot">
          <NeumorphGlowButton type="submit" block :disabled="loading">{{ loading ? '登录中…' : '登 录' }}</NeumorphGlowButton>
        </div>
      </form>
      <p class="hint">初始账号 partner_a / partner_b，密码 123456</p>
    </div>
  </div>
</template>
<script setup lang="ts">
import { ref } from 'vue';
import { useRouter } from 'vue-router';
import { Heart } from 'lucide-vue-next';
import { useAuthStore } from '@/store/authStore';
import { useNotifyStore } from '@/store/notifyStore';
import LoveLoader from '@/components/Common/LoveLoader.vue';
import NeumorphGlowButton from '@/components/Common/NeumorphGlowButton.vue';
import { feedback } from '@/utils/feedback';
import FloatingHearts from '@/components/Common/FloatingHearts.vue';

const router = useRouter();
const auth = useAuthStore();
const notify = useNotifyStore();

const userName = ref('partner_a');
const password = ref('123456');
const loading = ref(false);

async function onSubmit() {
  if (!userName.value || !password.value) {
    feedback.error('请输入账号和密码');
    return;
  }
  loading.value = true;
  try {
    await auth.login(userName.value, password.value);
    notify.success('登录成功');
    router.push('/home');
  } catch {
    // 错误已由 request 拦截器提示
  } finally {
    loading.value = false;
  }
}
</script>
<style scoped>
.login-wrap { position: relative; min-height: 100dvh; display: flex;
  background: linear-gradient(135deg, var(--color-cream), var(--color-mist));
  padding: calc(env(safe-area-inset-top) + 16px) 16px calc(env(safe-area-inset-bottom) + 16px);
  overflow-x: hidden; overflow-y: auto; -webkit-overflow-scrolling: touch; }
.login-aurora { position: absolute; inset: -20% -10% auto -10%; height: 60vh; pointer-events: none;
  background:
    radial-gradient(50% 100% at 28% 0%, color-mix(in srgb, var(--color-rose) 16%, transparent), transparent 70%),
    radial-gradient(46% 100% at 78% 12%, color-mix(in srgb, var(--color-cocoa) 12%, transparent), transparent 70%);
  filter: blur(18px); opacity: .9; }
.login-hearts { position: absolute; inset: 0; z-index: 0; pointer-events: none; }
.login-card {
  position: relative; z-index: 1; margin: auto; width: min(340px, 100%);
  background: var(--color-surface); border-radius: var(--radius-2xl); padding: 42px 28px 32px;
  /* 改走景深令牌：原来自带一套 64px 模糊的硬编码阴影，与全站 --elev-* 体系脱节 */
  box-shadow: var(--elev-4); text-align: center; border: 1px solid var(--color-border);
  animation: login-pop var(--dur-page) var(--ease-love) both;
}
@keyframes login-pop { from { opacity: 0; transform: translateY(14px) scale(.97); } to { opacity: 1; transform: none; } }
.login-loader { margin: 2px auto 4px; }
.reduce-motion .login-card { animation: none; }
.brand-mark {
  margin: 0 auto 12px; display: grid; place-items: center;
  color: var(--color-rose); filter: drop-shadow(0 6px 14px rgba(255, 111, 125, 0.35));
}
/* 登录页标题是全站第一眼：原 22px 与正文 15px 差距过小，提到 --text-2xl(28px) 建立存在感 */
h1 { color: var(--color-ink); font-size: var(--text-2xl); margin: 0 0 4px; letter-spacing: -0.02em; }
label { display: block; text-align: left; font-size: var(--text-sm); color: var(--color-ink-2); margin: 16px 0 6px; }
input { width: 100%; box-sizing: border-box; padding: 11px 12px; border: 1px solid var(--color-border);
  border-radius: var(--radius-md); font-size: var(--text-base); outline: none; background: var(--color-surface-2); color: var(--color-ink);
  box-shadow: 0 1px 2px rgba(0,0,0,0.04);
  transition: border-color var(--dur-micro) var(--ease-love), box-shadow var(--dur-micro) var(--ease-love), transform var(--dur-micro) var(--ease-love); }
input:hover:not(:focus) { border-color: var(--color-rose-soft); box-shadow: 0 6px 16px -8px rgba(255,111,125,0.35); }
input:focus { outline: none; border-color: var(--color-rose-vivid); box-shadow: 0 10px 22px -10px rgba(255,111,125,0.5); transform: translateY(-2px); }
.reduce-motion input { transition: none; }
.reduce-motion input:focus { transform: none; }
/* 覆盖 uvi-input-draw 包裹层自带的 2px 玫瑰边框 ::after（与 input 自身 focus 边框叠成双线），只保留悬浮单圈 */
.uvi-input-draw::after { display: none !important; }
/* 登录主操作改用 Uiverse 拟物流光按钮（NeumorphGlowButton），保留表单内间距 */
.login-submit-slot { margin-top: 24px; }
.hint { margin-top: 16px; font-size: var(--text-xs); color: var(--color-ink-3); }
</style>
