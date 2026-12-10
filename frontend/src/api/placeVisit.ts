import api from '@/utils/request';
import type { ApiResult, PlaceVisitDto, PlaceVisitReq, PlaceVisitStatsDto } from '@/types';

/** 位置历史保留期：0 表示永久保留（不推荐）；默认 365 天，服务端按此值遮蔽旧坐标。 */
export async function listPlaceVisits(retentionDays = 365) {
  const { data } = await api.get('/placevisit/list', { params: { retentionDays } });
  return (data as ApiResult<PlaceVisitDto[]>).data;
}

export async function getPlaceVisitStats(retentionDays = 365) {
  const { data } = await api.get('/placevisit/stats', { params: { retentionDays } });
  return (data as ApiResult<PlaceVisitStatsDto>).data;
}

export async function createPlaceVisit(req: PlaceVisitReq) {
  const { data } = await api.post('/placevisit/create', req);
  return (data as ApiResult<PlaceVisitDto>).data;
}

export async function updatePlaceVisit(id: number, req: PlaceVisitReq) {
  const { data } = await api.put(`/placevisit/update/${id}`, req);
  return (data as ApiResult<PlaceVisitDto>).data;
}

export async function deletePlaceVisit(id: number) {
  const { data } = await api.delete('/placevisit/delete', { params: { id } });
  return (data as ApiResult<object>).data;
}

/** 一键清除位置历史：只清坐标/地名/城市，保留标题与备注。 */
export async function purgePlaceLocations() {
  const { data } = await api.post('/placevisit/purge');
  return (data as ApiResult<{ cleared: number }>).data;
}
