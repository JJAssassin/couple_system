import { describe, expect, it } from 'vitest';
import { resolveTMapConfig } from './tmapConfig';

const WB_HOST = 'http://127.0.0.1:__WB_HTTP_PORT__/_TMapService/_wbt/__WB_TMAP_SECRET__';
const PROXY_HOST = 'https://map.example.com/_TMapService';

describe('resolveTMapConfig', () => {
  it('自有代理地址优先于页面占位符', () => {
    const r = resolveTMapConfig({ envServiceHost: PROXY_HOST, pageServiceHost: WB_HOST });
    expect(r.mode).toBe('proxy');
    expect(r.serviceHost).toBe(PROXY_HOST);
    expect(r.key).toBe('');
  });

  it('页面已有真实代理时直接复用，不再要求 Key', () => {
    const r = resolveTMapConfig({ pageServiceHost: PROXY_HOST });
    expect(r.mode).toBe('proxy');
    expect(r.serviceHost).toBe(PROXY_HOST);
  });

  it('占位代理 + 自申请 Key 走 key 模式', () => {
    const r = resolveTMapConfig({ pageServiceHost: WB_HOST, envKey: 'ABCDEFG-HIJKLMN-OPQRSTU' });
    expect(r.mode).toBe('key');
    expect(r.key).toBe('ABCDEFG-HIJKLMN-OPQRSTU');
    expect(r.serviceHost).toBe('');
  });

  it('占位 Key 文案不会被误当成 Key', () => {
    const r = resolveTMapConfig({
      pageServiceHost: WB_HOST,
      envKey: '请在腾讯位置服务开放平台申请自己的 Key 并替换 VITE_TMAP_KEY',
    });
    expect(r.mode).toBe('unconfigured');
    expect(r.message).toContain('VITE_TMAP_SERVICE_HOST');
  });

  it('两者都没配置时给出可操作提示', () => {
    const r = resolveTMapConfig({});
    expect(r.mode).toBe('unconfigured');
    expect(r.message).toContain('VITE_TMAP_SERVICE_HOST');
    expect(r.message).toContain('VITE_TMAP_KEY');
  });

  it('同源相对路径代理也合法', () => {
    const r = resolveTMapConfig({ envServiceHost: '/_TMapService' });
    expect(r.mode).toBe('proxy');
    expect(r.serviceHost).toBe('/_TMapService');
  });
});
