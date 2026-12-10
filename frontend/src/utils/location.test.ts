import { describe, expect, it } from 'vitest';
import { obscureCoordinates, haversineKm, PRECISION_LABEL } from './location';

describe('定位隐私工具', () => {
  it('默认城市级粗化到 0.1 度网格，与后端同算法', () => {
    expect(obscureCoordinates(30.256789, 120.153456, 'City')).toEqual({ latitude: 30.25, longitude: 120.15 });
  });

  it('粗略级吸附到 1 度网格，精确级只截 6 位小数', () => {
    expect(obscureCoordinates(30.256789, 120.153456, 'Coarse')).toEqual({ latitude: 30.5, longitude: 120.5 });
    expect(obscureCoordinates(30.256789, 120.153456, 'Exact')).toEqual({ latitude: 30.256789, longitude: 120.153456 });
  });

  it('越界坐标夹取/环绕，避免提交非法经纬度', () => {
    expect(obscureCoordinates(120, 200, 'Exact')).toEqual({ latitude: 90, longitude: -160 });
  });

  it('里程计算量级合理', () => {
    const km = haversineKm(30.25, 120.15, 30.26, 120.16);
    expect(km).toBeGreaterThan(1);
    expect(km).toBeLessThan(2);
  });

  it('精度文案明确提示粗略程度', () => {
    expect(PRECISION_LABEL.City).toContain('11km');
    expect(PRECISION_LABEL.Coarse).toContain('111km');
  });
});
