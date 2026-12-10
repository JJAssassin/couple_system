/**
 * 腾讯地图接入模式解析（2.3 足迹模块）。
 *
 * 优先级：
 * 1. VITE_TMAP_SERVICE_HOST —— 推荐，自有 Nginx 服务器端代理，Key 不进前端；
 * 2. 页面已注入的真实 _TMapSecurityConfig.serviceHost —— WorkBuddy 预览运行时代理；
 * 3. VITE_TMAP_KEY —— 自申请 Key，前端可见，仅用于本地/内部验证；
 * 4. 都没有 —— 返回明确提示，由组件展示而不是白屏。
 */
export type TMapMode = 'proxy' | 'key' | 'unconfigured';

export interface TMapResolution {
  mode: TMapMode;
  serviceHost: string;
  key: string;
  message: string;
}

const WB_PLACEHOLDER_MARKERS = ['__WB_HTTP_PORT__', '__WB_TMAP_SECRET__'];
const OWN_KEY_PLACEHOLDER = '请在腾讯位置服务开放平台申请自己的 Key 并替换 VITE_TMAP_KEY';

function clean(value: unknown): string {
  return typeof value === 'string' ? value.trim() : '';
}

function isWorkBuddyPlaceholder(host: string): boolean {
  return WB_PLACEHOLDER_MARKERS.some((marker) => host.includes(marker));
}

function isUsableHost(host: string): boolean {
  if (!host || isWorkBuddyPlaceholder(host)) return false;
  return /^https?:\/\//i.test(host) || host.startsWith('/');
}

function isUsableKey(key: string): boolean {
  if (!key || key === OWN_KEY_PLACEHOLDER) return false;
  if (/[\u4e00-\u9fff]/.test(key)) return false; // 中文占位文案不是 Key
  return key.length >= 8;
}

export function resolveTMapConfig(input: {
  envServiceHost?: string;
  envKey?: string;
  pageServiceHost?: string;
}): TMapResolution {
  const envHost = clean(input.envServiceHost);
  const pageHost = clean(input.pageServiceHost);
  const envKey = clean(input.envKey);

  if (isUsableHost(envHost)) {
    return { mode: 'proxy', serviceHost: envHost, key: '', message: '' };
  }
  if (isUsableHost(pageHost)) {
    return { mode: 'proxy', serviceHost: pageHost, key: '', message: '' };
  }
  if (isUsableKey(envKey)) {
    return { mode: 'key', serviceHost: '', key: envKey, message: '' };
  }

  return {
    mode: 'unconfigured',
    serviceHost: '',
    key: '',
    message:
      '地图未配置：建议设置 VITE_TMAP_SERVICE_HOST（服务器端代理），或在 .env 设置 VITE_TMAP_KEY',
  };
}
