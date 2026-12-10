import api from '@/utils/request';
import type { ApiResult } from '@/types';

/** 推送平台：1=APNs(iOS) / 2=FCM(Android)。与后端 PushPlatform 枚举一致。 */
export type PushPlatform = 1 | 2;

export interface RegisterDeviceReq {
  platform: PushPlatform;
  token: string;
  deviceId: string;
  deviceName?: string;
  appVersion?: string;
}

export interface DeviceDto {
  id: number;
  platform: PushPlatform;
  deviceName?: string;
  appVersion?: string;
  lastActiveTime: string;
  isActive: boolean;
}

export interface NotificationPref {
  pushEnabled: boolean;
  emailEnabled: boolean;
  /** 免打扰开始（本地分钟数 0-1439）；null=未启用 */
  quietStartMinute: number | null;
  quietEndMinute: number | null;
  /** 时区偏移（分钟，东八区=480） */
  timezoneOffsetMinutes: number;
  /** 已关闭的通知类型（MessageType 数值） */
  disabledTypes: number[];
}

export interface UpdateNotificationPrefReq {
  pushEnabled?: boolean;
  emailEnabled?: boolean;
  /** 传 -1 表示清除免打扰 */
  quietStartMinute?: number;
  quietEndMinute?: number;
  timezoneOffsetMinutes?: number;
  disabledTypes?: number[];
}

/** 注册（或更新）当前设备的推送令牌。App 每次启动都应调用：令牌可能因系统升级而轮换。 */
export async function registerDevice(req: RegisterDeviceReq) {
  const { data } = await api.post('/notification/device', req);
  return (data as ApiResult<boolean>).data;
}

/** 注销设备（退出登录 / 关闭推送时调用）。 */
export async function unregisterDevice(deviceId: string) {
  const { data } = await api.delete(`/notification/device/${encodeURIComponent(deviceId)}`);
  return (data as ApiResult<boolean>).data;
}

/** 当前用户的设备列表（设置页「哪些设备在接收通知」）。 */
export async function listDevices() {
  const { data } = await api.get('/notification/devices');
  return (data as ApiResult<DeviceDto[]>).data;
}

/** 读取通知偏好（无记录时后端返回默认值）。 */
export async function getPref() {
  const { data } = await api.get('/notification/pref');
  return (data as ApiResult<NotificationPref>).data;
}

/** 更新通知偏好（仅传需要修改的字段）。 */
export async function updatePref(req: UpdateNotificationPrefReq) {
  const { data } = await api.put('/notification/pref', req);
  return (data as ApiResult<NotificationPref>).data;
}
