import api from '@/utils/request';
import type { ApiResult, LocationPrecision } from '@/types';

export interface LocationShareDto {
  ownerUserId: number;
  latitude?: number | null;
  longitude?: number | null;
  precision: LocationPrecision;
  startedAt: string;
  expiresAt: string;
  label?: string | null;
  isHeadingHome: boolean;
}

export interface LocationShareReq {
  minutes: number;
  latitude?: number;
  longitude?: number;
  precision: LocationPrecision;
  label?: string;
  isHeadingHome: boolean;
}

export async function getLocationShare(): Promise<LocationShareDto | null> {
  const { data } = await api.get<ApiResult<LocationShareDto | null>>('/locationshare');
  return data.data;
}

export async function startLocationShare(req: LocationShareReq): Promise<LocationShareDto> {
  const { data } = await api.post<ApiResult<LocationShareDto>>('/locationshare/start', req);
  return data.data;
}

export async function updateLocationShare(req: LocationShareReq): Promise<LocationShareDto> {
  const { data } = await api.put<ApiResult<LocationShareDto>>('/locationshare/update', req);
  return data.data;
}

export async function stopLocationShare(): Promise<void> {
  await api.post('/locationshare/stop');
}

/** 到达/离开提醒：由本机围栏判定后调用，只传地点名，不传坐标。 */
export async function notifyGeofence(kind: 'arrive' | 'leave', placeName?: string): Promise<void> {
  await api.post('/locationshare/event', { kind, placeName });
}
