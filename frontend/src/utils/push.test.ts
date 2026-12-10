import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest';

/**
 * 推送服务测试（阶段一 2.1）。
 *
 * 重点验证三个「出错后用户直接有感」的行为：
 *   1. Web 端必须优雅降级（不报错、不阻塞、恒返回 false）
 *   2. 设备标识稳定（重复调用不产生新 ID，否则后端令牌表会无限膨胀）
 *   3. 插件缺失/抛错时不得中断 App 启动
 */

const hoisted = vi.hoisted(() => ({
  registerDevice: vi.fn(),
  unregisterDevice: vi.fn(),
  isNative: vi.fn(),
  getPlatform: vi.fn(),
  resolvePlugin: vi.fn(),
}));

vi.mock('@/api/notification', () => ({
  registerDevice: hoisted.registerDevice,
  unregisterDevice: hoisted.unregisterDevice,
}));

vi.mock('@/utils/native', () => ({
  isNative: hoisted.isNative,
  getPlatform: hoisted.getPlatform,
  resolvePlugin: hoisted.resolvePlugin,
}));

import { initPush, teardownPush } from '@/utils/push';

describe('推送服务', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    localStorage.clear();
    hoisted.isNative.mockReturnValue(false);
    hoisted.getPlatform.mockReturnValue('web');
    // 插件默认不可用：模拟 Web 端 / 插件未同步的环境
    hoisted.resolvePlugin.mockResolvedValue(null);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('Web 端直接返回 false，不触碰任何网络接口', async () => {
    const result = await initPush();

    expect(result).toBe(false);
    // Web 端绝不应向后端注册令牌
    expect(hoisted.registerDevice).not.toHaveBeenCalled();
  });

  it('Web 端注销同样是空操作', async () => {
    await teardownPush();
    expect(hoisted.unregisterDevice).not.toHaveBeenCalled();
  });

  it('原生端插件缺失时优雅降级（不抛异常）', async () => {
    hoisted.isNative.mockReturnValue(true);
    hoisted.getPlatform.mockReturnValue('ios');

    // 插件未安装：loadPushPlugin 内的 import 会抛错，必须被 initPush 吞掉
    await expect(initPush()).resolves.toBe(false);
    expect(hoisted.registerDevice).not.toHaveBeenCalled();
  });

  it('原生端通过 Capacitor 全局注册中心取得插件（在线模式关键路径）', async () => {
    // 原生 App 是**在线模式**：公网 JS 里没有 @capacitor/push-notifications 模块，
    // 只有 window.Capacitor.Plugins 能取到已同步的原生插件。这条路径若断，真机永远收不到推送。
    const pushPlugin = {
      checkPermissions: vi.fn().mockResolvedValue({ receive: 'granted' }),
      requestPermissions: vi.fn(),
      register: vi.fn().mockResolvedValue(undefined),
      addListener: vi.fn().mockResolvedValue(undefined),
      removeAllListeners: vi.fn(),
    };

    hoisted.isNative.mockReturnValue(true);
    hoisted.getPlatform.mockReturnValue('ios');
    hoisted.resolvePlugin.mockImplementation((globalName: string) =>
      Promise.resolve(globalName === 'PushNotifications' ? pushPlugin : null));

    const result = await initPush();

    expect(result).toBe(true);
    // 验证确实是通过全局注册名取的（而非 JS 模块路径）
    expect(hoisted.resolvePlugin).toHaveBeenCalledWith('PushNotifications', '@capacitor/push-notifications');
    expect(pushPlugin.register).toHaveBeenCalledTimes(1);
    expect(pushPlugin.addListener).toHaveBeenCalledTimes(3); // registration / error / 点击
  });

  it('原生端插件未同步时优雅降级（不抛异常）', async () => {
    hoisted.isNative.mockReturnValue(true);
    hoisted.getPlatform.mockReturnValue('ios');
    hoisted.resolvePlugin.mockResolvedValue(null);

    await expect(initPush()).resolves.toBe(false);
    expect(hoisted.registerDevice).not.toHaveBeenCalled();
  });

  it('设备标识在同一浏览器内保持稳定', async () => {
    // 设备 ID 必须稳定：否则每次启动都产生新设备，后端令牌表会无限膨胀。
    // 设备 ID 由 reportToken 在收到平台令牌时才生成，而插件缺失时走不到那一步 ——
    // 这里直接验证其「一经生成即复用」的存储语义（与插件是否安装无关）。
    const { resolveDeviceId } = await import('@/utils/push');

    const first = resolveDeviceId();
    const second = resolveDeviceId();

    expect(first).toBeTruthy();
    expect(second).toBe(first);
    // 已持久化，后续启动复用同一值
    expect(localStorage.getItem('cl_device_id')).toBe(first);
  });

  it('localStorage 不可用时仍能生成设备标识（隐私模式兜底）', async () => {
    const { resolveDeviceId } = await import('@/utils/push');
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('SecurityError');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('SecurityError');
    });

    // 不应抛错 —— 退化为会话内临时标识，仍可完成注册
    expect(() => resolveDeviceId()).not.toThrow();
    expect(resolveDeviceId()).toMatch(/^dev-ephemeral-/);
  });
});
