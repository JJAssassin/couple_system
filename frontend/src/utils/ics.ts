import type { AnniversaryDto } from '@/types';

/**
 * 纪念日 → RFC 5545 iCalendar 导出。
 * - 全部生成全天事件（DTSTART;VALUE=DATE），用户可直接导入系统日历或订阅。
 * - isYearly 的纪念日加 RRULE:FREQ=YEARLY 每年重复；否则单次事件。
 * - 行尾统一 CRLF，超 75 字节按 RFC 5545 折行，确保 iOS/Google Calendar 均可解析。
 */

function pad(n: number): string {
  return String(n).padStart(2, '0');
}

/** 取 YYYY-MM-DD 部分；非法日期返回 null */
function toIsoDate(raw: string): string | null {
  const s = (raw ?? '').slice(0, 10);
  if (!/^\d{4}-\d{2}-\d{2}$/.test(s)) return null;
  const d = new Date(`${s}T00:00:00`);
  return Number.isNaN(d.getTime()) ? null : s;
}

/** 当前时刻的 UTC 基本格式（DTSTAMP 用） */
function dtStampNow(): string {
  const d = new Date();
  return (
    `${d.getUTCFullYear()}${pad(d.getUTCMonth() + 1)}${pad(d.getUTCDate())}T` +
    `${pad(d.getUTCHours())}${pad(d.getUTCMinutes())}${pad(d.getUTCSeconds())}Z`
  );
}

/** 75 字节折叠（ASCII 场景下按字符折行即可，续行前置空格） */
function foldLine(line: string): string[] {
  if (line.length <= 75) return [line];
  const parts: string[] = [line.slice(0, 75)];
  for (let i = 75; i < line.length; i += 74) {
    parts.push(` ${line.slice(i, i + 74)}`);
  }
  return parts;
}

function escapeText(s: string): string {
  return s.replace(/\\/g, '\\\\').replace(/;/g, '\\;').replace(/,/g, '\\,').replace(/\r?\n/g, '\\n');
}

export function buildIcsCalendar(items: AnniversaryDto[], stamp = dtStampNow()): string {
  const lines: string[] = [
    'BEGIN:VCALENDAR',
    'VERSION:2.0',
    'PRODID:-//couple-love-system//Anniversary Export//CN',
    'CALSCALE:GREGORIAN',
    'X-WR-CALNAME:我们的纪念日',
  ];
  for (const it of items) {
    const date = toIsoDate(it.nextOccurrence || it.targetDate);
    if (!date) continue; // 非法日期直接跳过，不让一条脏数据毁掉整个文件
    const iso = date.replace(/-/g, '');
    lines.push('BEGIN:VEVENT');
    lines.push(`UID:anniversary-${it.id}@7182629.xyz`);
    lines.push(`DTSTAMP:${stamp}`);
    lines.push(`DTSTART;VALUE=DATE:${iso}`);
    lines.push(`DTEND;VALUE=DATE:${nextDay(iso)}`);
    lines.push(`SUMMARY:${escapeText(it.name)}`);
    if (it.isYearly) lines.push('RRULE:FREQ=YEARLY');
    const descParts: string[] = [];
    if (it.lunarDate) descParts.push(`农历：${it.lunarDate}`);
    if (it.remindDays > 0) descParts.push(`提前 ${it.remindDays} 天留意`);
    if (descParts.length) lines.push(`DESCRIPTION:${escapeText(descParts.join('；'))}`);
    lines.push('END:VEVENT');
  }
  lines.push('END:VCALENDAR');
  // RFC 5545 要求 CRLF
  return lines.flatMap(foldLine).join('\r\n') + '\r\n';
}

function nextDay(yyyymmdd: string): string {
  const d = new Date(
    Number(yyyymmdd.slice(0, 4)),
    Number(yyyymmdd.slice(4, 6)) - 1,
    Number(yyyymmdd.slice(6, 8)) + 1,
  );
  return `${d.getFullYear()}${pad(d.getMonth() + 1)}${pad(d.getDate())}`;
}

/** 触发浏览器下载（DOM 侧，测试不覆盖） */
export function downloadIcs(filename: string, content: string): void {
  const blob = new Blob([content], { type: 'text/calendar;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  a.click();
  URL.revokeObjectURL(url);
}
