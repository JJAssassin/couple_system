/**
 * 海报专用调色板 —— 海报/分享卡色值的**唯一真值出口**。
 *
 * 为什么需要单独一层：
 *   海报是「导出成图」的独立画布。它有两个和 App 内 UI 不同的约束：
 *   ① 不受暗色模式影响（导出图必须恒定，否则分享出去一半深一半浅）；
 *   ② 需要「暖纸」质感（分享卡是印在纸上的观感，不是屏幕上的玻璃）。
 *   历史上 6 个海报组件各自硬编码了 ~100 种色值，走出了三套互相脱节的
 *   中性色系（暖棕橙 / 深炭紫 / 灰玫瑰棕），与品牌色（玫瑰 #ff6f7d /
 *   奶油 #F9F6F4 / 可可 #7A6462）脱钩 —— 分享出去的卡片与 App 内像两个产品。
 *
 * 本模块把中性阶梯按 **可可 #7A6462 的色相**在明度轴上重排，强调色直接取
 * 品牌玫瑰族，从而在保持「暖纸」观感的前提下把三套色系收敛成一套。
 *
 * 注入方式（两种导出机制都要覆盖）：
 *   - 走 html2canvas 的 5 个组件：把 `posterVars` 绑到 **被克隆的那个元素** 上
 *     （html2canvas 只克隆目标子树，祖先上的自定义属性会丢失 —— 已实测证实
 *     祖先变量导出为 #000000），弹窗外壳与卡片根各绑一份。
 *   - 走 Canvas 2D 的 AnniversaryPoster：直接 `import { POSTER }` 使用。
 *
 * 另由 `installPosterVars()` 在应用启动时把同一份值注入 `:root` 作为兜底路径。
 */

/** 海报色板。键名即 CSS 变量名（camelCase → `--po-kebab`）。 */
export const POSTER = {
  // ── 面（纸 / 卡 / 砂 / 线）────────────────────────────
  /** 纸底：暖米白。源于品牌奶油 #F9F6F4，微提暖以贴合「纸」的观感 */
  paper: '#FBF7F4',
  /** 卡面：纯白块（照片墙 / 数据卡） */
  paperPure: '#FFFFFF',
  /** 砂面：次级底（关闭按钮 / 标签 / 药丸） */
  sand: '#F0E7DC',
  /** 砂面 hover */
  sandDeep: '#E7DCCD',
  /** 发丝分隔线 */
  line: '#EADFD8',
  /** 浅点线 / 底纹理 */
  lineSoft: '#F4EBE5',

  // ── 墨（暖可可阶梯）──────────────────────────────────
  /** 主墨：可可按同色相压深（对比纸底 ≈12:1） */
  ink: '#3A2E30',
  /** 次墨（标题辅助 / 图注，≈6.3:1） */
  ink2: '#6B575A',
  /** 弱墨（元信息 / 日期，≈3.5:1，仅用于非正文小字） */
  ink3: '#94807F',
  /** 遮罩：弹窗背后的压暗层 */
  scrim: 'rgba(58,46,48,0.55)',

  // ── 品牌玫瑰（强调）──────────────────────────────────
  /** 品牌主玫瑰 */
  rose: '#FF6F7D',
  /** 鲜活玫瑰（渐变收尾 / 大色块） */
  roseVivid: '#FF5E72',
  /** 玫瑰 hover（渐变亮端 / 高光） */
  roseHover: '#FF8893',
  /** 玫瑰深（装饰 / 次要强调） */
  roseDeep: '#D88593',
  /** 玫瑰软（标签底 / 淡填充） */
  roseSoft: '#FFE9EC',
  /** 玫瑰墨：品牌玫瑰压深至可读档（≈4.8:1），替代历史上的橙 #e2583e 作强调数字 */
  roseInk: '#C0414F',
  /** 玫瑰虚线框 */
  roseEdge: '#F8B4A6',

  // ── 辅 ───────────────────────────────────────────────
  /** 品牌可可（次级装饰 / 图注） */
  cocoa: '#7A6462',

  // ── 正向 / 负向（财务收支等语义色）────────────────────
  /** 正向 / 收入：源于品牌收入绿 #5BB98C，压深至纸上 AA 正文（≈4.7:1） */
  income: '#12804A',
  /** 负向 / 支出：源于品牌逾期红 #E0394F，压深至纸上 AA 正文（≈4.7:1） */
  expense: '#CC3548',
} as const;

export type PosterToken = keyof typeof POSTER;

/** camelCase → `--po-kebab-case` */
function toVarName(key: string): string {
  return '--po-' + key.replace(/[A-Z]/g, (c) => '-' + c.toLowerCase());
}

/**
 * 供海报组件 `<div :style="posterVars">` 绑定。
 * 必须绑在 **html2canvas 所克隆的那个元素** 上（或其内部），祖先会被丢弃。
 */
export const posterVars: Record<string, string> = Object.fromEntries(
  Object.entries(POSTER).map(([k, v]) => [toVarName(k), v])
);

/**
 * 把海报色板注入 `:root`，作为变量注入的兜底路径
 * （实测 html2canvas 能读取 `:root` 上的自定义属性）。
 * 在 `main.ts` 启动时调用一次即可。
 */
export function installPosterVars(target: HTMLElement = document.documentElement): void {
  for (const [name, value] of Object.entries(posterVars)) {
    target.style.setProperty(name, value);
  }
}

/** 便于单测与脚本核对：全部变量名（含 `--po-` 前缀） */
export const POSTER_VAR_NAMES: readonly string[] = Object.keys(posterVars);
