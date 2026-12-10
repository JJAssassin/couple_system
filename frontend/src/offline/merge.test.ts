import { describe, it, expect } from 'vitest';
import { mergeOfflineEntity } from './merge';

describe('mergeOfflineEntity', () => {
  it('本地未改字段取服务端新值', () => {
    const base = { title: 'A', content: 'old', moodScore: 5, updateTime: '2026-12-08T00:00:00Z' };
    const local = { ...base };
    const remote = { ...base, content: 'server', updateTime: '2026-12-08T00:01:00Z' };
    const { value, conflicts } = mergeOfflineEntity(base, local, remote);
    expect(value.content).toBe('server');
    expect(conflicts).toEqual([]);
  });

  it('服务端未改字段取本地新值', () => {
    const base = { title: 'A', content: 'old', moodScore: 5 };
    const local = { ...base, title: 'B' };
    const remote = { ...base };
    const { value, conflicts } = mergeOfflineEntity(base, local, remote);
    expect(value.title).toBe('B');
    expect(conflicts).toEqual([]);
  });

  it('双方同时改同一字段记为冲突并按较新时间戳取值', () => {
    const base = { title: 'A', moodScore: 5, updateTime: '2026-12-08T00:00:00Z' };
    const local = { ...base, title: 'mine', updateTime: '2026-12-08T00:03:00Z' };
    const remote = { ...base, title: 'theirs', updateTime: '2026-12-08T00:02:00Z' };
    const { value, conflicts } = mergeOfflineEntity(base, local, remote);
    expect(conflicts).toContain('title');
    expect(value.title).toBe('mine');
  });

  it('无 base 时以服务端为真值并列出双方差异字段', () => {
    const local = { title: 'mine', content: 'draft' };
    const remote = { title: 'theirs', content: 'draft' };
    const { value, conflicts } = mergeOfflineEntity(undefined, local, remote);
    expect(value.content).toBe('draft');
    expect(conflicts).toEqual(['title']);
  });
});
