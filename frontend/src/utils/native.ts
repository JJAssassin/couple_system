/**
 * 原生环境探测（阶段一 2.2）。
 *
 * `isNative` 复用 `@/config/server` 的既有实现（单一数据源，避免两处判断漂移）；
 * 本模块补充 `getPlatform`（区分 iOS/Android，推送令牌上报需要）与
 * `loadPlugin`（安全动态导入，供推送/定位/相机等能力统一降级）。
 *
 * 所有原生能力都应先过这里，保证 Web 端不会因插件缺失而报错或白屏。
 */
import { isNative as isNativeImpl } from '@/config/server';

/** Capacitor 全局对象的最小类型声明（避免为探测能力引入完整类型依赖）。 */
interface CapacitorGlobal {
  getPlatform?: () => string;
  /** Capacitor 运行时把已同步的原生插件注册到这里（键为插件名，如 PushNotifications）。 */
  Plugins?: Record<string, Record<string, (...args: never[]) => Promise<unknown>>>;
}

function capacitor(): CapacitorGlobal | undefined {
  if (typeof window === 'undefined') return undefined;
  return (window as unknown as { Capacitor?: CapacitorGlobal }).Capacitor;
}

/** 是否运行在 Capacitor 原生壳中（iOS / Android）。 */
export function isNative(): boolean {
  return isNativeImpl();
}

/** 当前平台：'ios' | 'android' | 'web'。 */
export function getPlatform(): 'ios' | 'android' | 'web' {
  try {
    const p = capacitor()?.getPlatform?.();
    if (p === 'ios' || p === 'android') return p;
    return 'web';
  } catch {
    return 'web';
  }
}

/**
 * 从 Capacitor 运行时注册中心取插件（优先），失败则回退到 JS 模块动态导入。
 *
 * 为什么需要优先走全局注册中心：
 * 本项目原生 App 是**在线模式**（WebView 加载公网 https://7182629.xyz 的 JS），
 * 网页 JS 与原生插件是分开交付的。若只靠 `import('@capacitor/push-notifications')`，
 * 公网 JS 里并没有这个模块（前端工程不装移动端插件）→ 在线模式的 App 永远收不到推送。
 * 而 Capacitor 会把 `npx cap sync` 同步过的插件注册到 `window.Capacitor.Plugins`，
 * 这条路径对「在线模式」与「本地打包模式」都成立。
 *
 * @param globalName 全局注册名，如 'PushNotifications'
 * @param moduleId 对应的 npm 模块 id（本地打包模式的回退路径）
 */
export async function resolvePlugin<T>(
  globalName: string,
  moduleId: string,
): Promise<T | null> {
  // 路径一：Capacitor 全局注册中心（在线模式的关键路径）
  try {
    const plugin = capacitor()?.Plugins?.[globalName];
    if (plugin) return plugin as unknown as T;
  } catch {
    // 继续走回退路径
  }

  // 路径二：本地打包时从 JS 模块导入
  try {
    const mod = (await import(/* @vite-ignore */ moduleId)) as Record<string, T>;
    return mod[globalName] ?? null;
  } catch {
    return null;
  }
}

/**
 * 安全地动态导入一个模块。
 * 模块未安装或导入失败时返回 null，由调用方决定降级行为。
 */
export async function loadPlugin<T>(loader: () => Promise<T>): Promise<T | null> {
  try {
    return await loader();
  } catch (err) {
    console.warn('[native] 插件加载失败（已降级）', err);
    return null;
  }
}
