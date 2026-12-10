/**
 * 导航数据单一来源（Single Source of Truth）
 * =====================================================================
 * 2026-12 收敛：此前「路由 → 中文标题」存在**两份互不相干的映射**：
 *   · `Sidebar.vue` 的导航项数组（决定侧栏显示什么）
 *   · `AppShell.vue` 的 `TITLE_MAP`（决定面包屑显示什么）
 * 两处各自维护，改一处忘另一处就会静默失配。真实事故：面包屑曾因路由名大小写
 * 与 TITLE_MAP 的键对不上，导致「当前页」标题**长期恒为空**而无人发现
 * （移动端 CSS 把它 display:none 了，所以桌面端以外完全看不出来）。
 *
 * 现在侧栏与面包屑都从这里派生，改一处即全站生效。
 */
import type { Component } from 'vue';
import {
  Home, History, BookOpen, Star, ListChecks, MessageCircle, Sparkles, Image, CloudFog,
  Wallet, Coffee, Footprints, CalendarHeart, BarChart3, Settings, Mail,
} from 'lucide-vue-next';

export interface NavItem {
  /** 路由 path（以 `/` 开头） */
  to: string;
  /** 中文标题：侧栏文字与面包屑「当前页」共用 */
  label: string;
  icon: Component;
}

export interface NavGroup {
  key: string;
  /** 分组标题（仅展开态显示；首页组无标题） */
  label: string;
  first?: boolean;
  items: NavItem[];
}

/**
 * 导航分组：按「内容性质」而非字母序归类。
 * 首页组 `first: true` → 不渲染组标题（它的上方就是品牌区）。
 */
export const NAV_GROUPS: NavGroup[] = [
  {
    key: 'home', label: '主页', first: true,
    items: [{ to: '/home', label: '首页', icon: Home }],
  },
  {
    key: 'record', label: '记录',
    items: [
      { to: '/timeline', label: '时间轴', icon: History },
      { to: '/diary', label: '日记', icon: BookOpen },
      { to: '/wish', label: '愿望', icon: Star },
      { to: '/todo', label: '待办', icon: ListChecks },
      { to: '/album', label: '相册', icon: Image },
      { to: '/footprint', label: '足迹', icon: Footprints },
    ],
  },
  {
    key: 'interact', label: '互动',
    items: [
      { to: '/board', label: '留言板', icon: MessageCircle },
      { to: '/message', label: '消息', icon: Mail },
      { to: '/quiz', label: '默契问答', icon: Sparkles },
      { to: '/conflict', label: '矛盾', icon: CloudFog },
      { to: '/dateplan', label: '约会', icon: Coffee },
    ],
  },
  {
    key: 'ledger', label: '账本与纪念',
    items: [
      { to: '/account', label: '记账', icon: Wallet },
      { to: '/anniversary', label: '纪念日', icon: CalendarHeart },
      { to: '/stats', label: '我们的一年', icon: BarChart3 },
      { to: '/setting', label: '设置', icon: Settings },
    ],
  },
];

/** 全部导航项（扁平化），顺序即侧栏自上而下的顺序。 */
export const NAV_ITEMS: NavItem[] = NAV_GROUPS.flatMap((g) => g.items);

/**
 * 路由 path → 中文标题。
 * 键是 **path**（小写、带前导斜杠），不是 route.name ——
 * route.name 是 PascalCase（Home / DatePlan），与 path（/home / /dateplan）不是一回事，
 * 混用正是此前面包屑长期失配的根因。
 */
export const ROUTE_TITLES: Record<string, string> = Object.fromEntries(
  NAV_ITEMS.map((i) => [i.to, i.label]),
);

/** 由 path 解析中文标题；未知路由返回空串（面包屑退化为只显示根节点）。 */
export function titleForPath(path: string): string {
  return ROUTE_TITLES[path] ?? '';
}
