/**
 * utils/ics 纪念日导出纯函数测试。
 * 契约：yearly 项带 RRULE:FREQ=YEARLY；非法日期跳过不毁文件；CRLF + 75 字节折行符合 RFC 5545。
 */
import { describe, it, expect } from 'vitest';
import { buildIcsCalendar } from './ics';
import type { AnniversaryDto } from '@/types';

const A = (id: number, extra: Partial<AnniversaryDto> = {}): AnniversaryDto => ({
  id,
  name: `纪念日${id}`,
  anniversaryType: 1,
  targetDate: '2021-05-20',
  remindDays: 3,
  daysLeft: 0,
  isYearly: true,
  nextOccurrence: '2027-05-20',
  lunarDate: null,
  createUserId: 1,
  createTime: '2026-09-01T06:00:00.000Z',
  ...extra,
});

describe('buildIcsCalendar', () => {
  it('生成合法 VCALENDAR 骨架，CRLF 行尾且以 END:VCALENDAR 收尾', () => {
    const ics = buildIcsCalendar([A(1)], '20260904T000000Z');
    expect(ics).toContain('BEGIN:VCALENDAR');
    expect(ics).toContain('VERSION:2.0');
    expect(ics).toContain('X-WR-CALNAME:我们的纪念日');
    expect(ics.endsWith('END:VCALENDAR\r\n')).toBe(true);
    expect(ics).not.toContain('\n '); // 假阴性防御：裸 LF 续行不算（折行必须带前导空格且行尾是 CRLF）
    ics.split('\r\n').forEach((line) => {
      if (line) expect(line.length).toBeLessThanOrEqual(75);
    });
  });

  it('yearly 事件带 RRULE:FREQ=YEARLY，非 yearly 为单次事件', () => {
    const ics = buildIcsCalendar([A(1), A(2, { isYearly: false })], '20260904T000000Z');
    const events = ics.split('BEGIN:VEVENT').slice(1);
    expect(events).toHaveLength(2);
    expect(events[0]).toContain('RRULE:FREQ=YEARLY');
    expect(events[1]).not.toContain('RRULE');
    // 优先用 nextOccurrence（下一次发生），而非 targetDate 原始年份
    expect(events[0]).toContain('DTSTART;VALUE=DATE:20270520');
    expect(events[0]).toContain('UID:anniversary-1@7182629.xyz');
  });

  it('非法/缺日期的条目被跳过，合法条目不受影响', () => {
    const ics = buildIcsCalendar([
      A(1),
      A(2, { targetDate: 'not-a-date', nextOccurrence: null }),
      A(3, { targetDate: '', nextOccurrence: null }),
    ], '20260904T000000Z');
    expect(ics).toContain('anniversary-1@');
    expect(ics).not.toContain('anniversary-2@');
    expect(ics).not.toContain('anniversary-3@');
    expect(ics.split('BEGIN:VEVENT')).toHaveLength(2); // 1 个事件 + 前缀段
  });

  it('文本特殊字符转义且农历/提醒写入 DESCRIPTION', () => {
    const ics = buildIcsCalendar([
      A(1, { name: '相识;纪念日,5·20', lunarDate: '四月十四' }),
    ], '20260904T000000Z');
    expect(ics).toContain('SUMMARY:相识\\;纪念日\\,5·20');
    expect(ics).toContain('DESCRIPTION:农历：四月十四；提前 3 天留意');
  });

  it('超长名称按 75 字节折行且行以空格续行', () => {
    const longName = '超长纪念日名称'.repeat(20); // 140 个全角字符
    const ics = buildIcsCalendar([A(1, { name: longName })], '20260904T000000Z');
    const lines = ics.split('\r\n');
    const idx = lines.findIndex((l) => l.startsWith('SUMMARY:'));
    expect(idx).toBeGreaterThan(-1);
    expect(lines[idx].length).toBeLessThanOrEqual(75);
    expect(lines[idx + 1].startsWith(' ')).toBe(true); // 续行以空格开头
  });
});
