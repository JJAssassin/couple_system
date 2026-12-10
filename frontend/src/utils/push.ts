/**
 * 推送注册服务（阶段一 2.1）。
 *
 * 设计要点：
 *   · **Web 端优雅降级**：浏览器没有 APNs/FCM，直接返回 false，不报错、不阻塞。
 *     通知体系的价值在移动端，Web 端用户仍可通过站内消息与邮件收到提醒。
 *   · **能力按需动态导入**：`@capacitor/push-notifications` 仅在原生环境下 import，
 *     避免 Web 包体无谓增大，也避免插件缺失时构建失败。
 *   · **令牌轮换兜底**：除首次注册外，同时监听 `registration`（令牌变化）与
 *     `registrationError`；App 每次启动都会重新注册一次，覆盖重装/系统升级导致的令牌失效。
 *   · **点击深链**：推送到达后点击通知会走 `pushNotificationActionPerformed`，
 *     由调用方注入的 onDeepLink 处理，实现「点击直达对应内容」。
 */
import { registerDevice, unregisterDevice, type PushPlatform } from '@/api/notification';
import { isNative, getPlatform, resolvePlugin } from '@/utils/native';

/**
 * `@capacitor/push-notifications` 的最小结构化声明。
 *
 * 为什么手写而不直接依赖插件类型：推送插件装在独立的 `mobile/` 工程里，
 * 前端主工程不安装它。若直接 import 插件类型，未装插件时 `vue-tsc` 会报
 * TS2307（Cannot find module），拖垮整条 CI 类型门禁。
 * 这里只声明实际用到的 4 个 API 表面，插件缺失时运行期由 try/catch 优雅降级。
 */
interface PushNotificationAction {
  notification?: { data?: Record<string, string> };
}
interface PushNotificationsPlugin {
  checkPermissions(): Promise<{ receive: 'granted' | 'denied' | 'prompt' }>;
  requestPermissions(): Promise<{ receive: 'granted' | 'denied' | 'prompt' }>;
  register(): Promise<void>;
  addListener(
    event: 'registration' | 'registrationError' | 'pushNotificationActionPerformed',
    handler: (arg: never) => void,
  ): Promise<void>;
  removeAllListeners(): Promise<void>;
}

interface PushRegistration {
  /** 平台：1=APNs / 2=FCM */
  platform: PushPlatform;
  token: string;
  deviceId: string;
  deviceName?: string;
  appVersion?: string;
}

/** 本地存储键：设备稳定标识（卸载重装后会变，因此它只用于「同一次安装内去重」）。 */
const DEVICE_ID_KEY = 'cl_device_id';

/** 生成（或读取）设备稳定标识。导出供测试验证其稳定性语义。 */
export function resolveDeviceId(): string {
  try {
    const cached = localStorage.getItem(DEVICE_ID_KEY);
    if (cached) return cached;
    const id = typeof crypto !== 'undefined' && crypto.randomUUID
      ? crypto.randomUUID()
      : `dev-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
    localStorage.setItem(DEVICE_ID_KEY, id);
    return id;
  } catch {
    // 隐私模式下 localStorage 可能不可用：退化为会话内标识，仍可完成注册
    return `dev-ephemeral-${Date.now()}`;
  }
}

/** 读取 App 版本号（仅原生端可取，Web 端留空）。 */
async function resolveAppVersion(): Promise<string | undefined> {
  try {
    const App = await resolvePlugin<{ getInfo(): Promise<{ version: string }> }>('App', '@capacitor/app');
    if (!App) return undefined;
    const info = await App.getInfo();
    return info.version;
  } catch {
    return undefined;
  }
}

/** 设备名（用于设置页展示「哪些设备在接收通知」）。 */
function resolveDeviceName(): string {
  const ua = typeof navigator !== 'undefined' ? navigator.userAgent : '';
  if (/iPhone|iPad|iPod/i.test(ua)) return 'iPhone / iPad';
  if (/Android/i.test(ua)) return 'Android 设备';
  return '浏览器';
}

let listenersBound = false;

/**
 * 动态加载推送插件。
 *
 * 插件装在独立的 `mobile/` 工程，前端主工程**不安装**它 —— 因此这里用变量拼接模块名，
 * 让 `vue-tsc` 不在编译期静态解析该模块（否则报 TS2307 拖垮 CI 类型门禁），
 * 也让 vite 不把它打进 Web 产物。未安装时由调用方的 try/catch 优雅降级。
 */
const PUSH_MODULE = '@capacitor/push-notifications';
async function loadPushPlugin(): Promise<PushNotificationsPlugin | null> {
  // 优先从 Capacitor 运行时注册中心取 —— 原生 App 在线模式下公网 JS 里没有该 npm 模块，
  // 但原生壳已通过 cap sync 注入插件，只有这条路径能取到。
  return resolvePlugin<PushNotificationsPlugin>('PushNotifications', PUSH_MODULE);
}

/**
 * 初始化推送：请求权限 → 注册 → 上报令牌到后端。
 * @param onDeepLink 点击通知后的深链回调（应使用 router.push）
 * @returns 是否成功注册（Web 端恒为 false）
 */
export async function initPush(onDeepLink?: (path: string) => void): Promise<boolean> {
  if (!isNative()) return false;

  try {
    const PushNotifications = await loadPushPlugin();
    if (!PushNotifications) return false;   // 插件不可用：优雅降级

    // 权限：已授权则跳过提示，避免每次启动都弹窗打扰
    let perm = await PushNotifications.checkPermissions();
    if (perm.receive === 'prompt') {
      perm = await PushNotifications.requestPermissions();
    }
    if (perm.receive !== 'granted') return false;

    // 令牌轮换 / 首次注册：统一走上报
    PushNotifications.addListener('registration', ((t: { value: string }) => {
      void reportToken(t.value);
    }) as (arg: never) => void);

    PushNotifications.addListener('registrationError', ((err: unknown) => {
      console.warn('[push] 注册失败', err);
    }) as (arg: never) => void);

    // 点击通知：取出深链交给路由
    PushNotifications.addListener('pushNotificationActionPerformed', ((action: PushNotificationAction) => {
      const link = action.notification?.data?.deepLink;
      if (link && onDeepLink) onDeepLink(link);
    }) as (arg: never) => void);

    // 监听器只需绑定一次（多次调用 initPush 不应重复注册）
    if (!listenersBound) {
      listenersBound = true;
      await PushNotifications.register();
    }

    return true;
  } catch (err) {
    // 插件未安装 / 平台不支持：静默降级，不影响应用主流程
    console.warn('[push] 初始化失败（已降级为站内消息 + 邮件）', err);
    return false;
  }
}

/** 把平台令牌上报给后端（幂等：后端按 UserId+DeviceId 唯一索引覆盖）。 */
async function reportToken(token: string): Promise<void> {
  if (!token) return;
  try {
    const platform: PushPlatform = getPlatform() === 'ios' ? 1 : 2;
    const registration: PushRegistration = {
      platform,
      token,
      deviceId: resolveDeviceId(),
      deviceName: resolveDeviceName(),
      appVersion: await resolveAppVersion(),
    };
    await registerDevice(registration);
  } catch (err) {
    // 上报失败不应中断 App 启动；下次启动会重试
    console.warn('[push] 令牌上报失败', err);
  }
}

/** 注销当前设备（退出登录 / 用户关闭推送时调用）。 */
export async function teardownPush(): Promise<void> {
  if (!isNative()) return;
  try {
    const PushNotifications = await loadPushPlugin();
    if (!PushNotifications) return;   // 插件不可用：优雅降级
    await PushNotifications.removeAllListeners();
    listenersBound = false;
    await unregisterDevice(resolveDeviceId());
  } catch (err) {
    console.warn('[push] 注销失败', err);
  }
}
