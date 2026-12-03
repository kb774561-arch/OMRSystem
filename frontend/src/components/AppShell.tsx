import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Link, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { BarChart3, Bell, BookOpenCheck, Building2, CalendarDays, ChevronsLeft, ChevronsRight, ClipboardCheck, ClipboardList, FileSpreadsheet, GraduationCap, History, KeyRound, Layers, LayoutDashboard, Library, ListChecks, LogOut, Menu, Moon, Printer, ScanLine, Settings, ShieldCheck, Sun, Trophy, UserCircle2, Users, type LucideIcon } from 'lucide-react';
import { api } from '../lib/api';
import { useSession } from '../lib/session';
import { cx, fmtTime } from '../lib/format';

interface Item { to: string; label: string; icon: LucideIcon; perms: string[] }
const M = ['masters.view', 'masters.manage'];
const MENU: { group: string; items: Item[] }[] = [
  { group: '', items: [{ to: '/', label: 'Dashboard', icon: LayoutDashboard, perms: ['dashboard.view'] }, { to: '/my-results', label: 'My results', icon: Trophy, perms: ['self.results'] }, { to: '/profile', label: 'My profile', icon: UserCircle2, perms: ['self.results'] }] },
  { group: 'Examination', items: [
    { to: '/questions', label: 'Question bank', icon: Library, perms: ['questions.view'] }, { to: '/exams', label: 'Examinations', icon: ClipboardList, perms: ['exams.view'] }, { to: '/calendar', label: 'Exam calendar', icon: CalendarDays, perms: ['exams.view'] }, { to: '/omr-templates', label: 'OMR designer', icon: ListChecks, perms: ['omr.templates'] }] },
  { group: 'Scanning', items: [{ to: '/scanning', label: 'Scanning centre', icon: ScanLine, perms: ['scan.view'] }, { to: '/scanning/sheets', label: 'Scanned sheets', icon: FileSpreadsheet, perms: ['scan.view'] }, { to: '/scanning/approvals', label: 'Correction approvals', icon: ClipboardCheck, perms: ['scan.approve'] }, { to: '/masters/scanners', label: 'Scanners', icon: Printer, perms: ['scan.config'] }] },
  { group: 'Results', items: [{ to: '/results', label: 'Results', icon: BookOpenCheck, perms: ['results.view'] }, { to: '/analytics', label: 'Analytics', icon: BarChart3, perms: ['analytics.view'] }] },
  { group: 'People', items: [{ to: '/masters/students', label: 'Students', icon: GraduationCap, perms: ['students.view', 'students.manage'] }, { to: '/masters/teachers', label: 'Teachers', icon: Users, perms: ['teachers.view', 'teachers.manage'] }] },
  { group: 'Academic masters', items: [
    ...([['academic-years', 'Academic years'], ['classes', 'Classes'], ['divisions', 'Divisions'], ['batches', 'Batches'], ['subjects', 'Subjects'], ['chapters', 'Chapters'], ['topics', 'Topics'], ['exam-types', 'Exam types'], ['exam-patterns', 'Exam patterns']] as const).map(([p, label]) => ({ to: `/masters/${p}`, label, icon: p.startsWith('exam') ? Layers : Building2, perms: M.slice(1).concat(p.startsWith('exam') ? ['patterns.manage'] : []) }))] },
  { group: 'Administration', items: [{ to: '/admin/users', label: 'Users', icon: KeyRound, perms: ['users.manage'] }, { to: '/admin/roles', label: 'Roles & permissions', icon: ShieldCheck, perms: ['roles.manage'] }, { to: '/admin/permissions', label: 'Permission list', icon: ShieldCheck, perms: ['roles.manage'] }, { to: '/admin/audit', label: 'Audit log', icon: History, perms: ['audit.view'] }, { to: '/admin/settings', label: 'Settings', icon: Settings, perms: ['settings.manage'] }] },
];

function Sidebar({ collapsed, onNavigate }: { collapsed: boolean; onNavigate?: () => void }) {
  const { can } = useSession();
  return (
    <div className="flex h-full flex-col bg-[#0c2f4e] text-slate-200 dark:bg-[#0a1826]">
      <Link to="/" className={cx('flex h-14 shrink-0 items-center gap-3 border-b border-white/10 px-4', collapsed && 'justify-center px-0')}><img src="/branding/logo.png" alt="" className="size-9 rounded-lg bg-white p-0.5" />{!collapsed && <span className="leading-tight"><span className="block text-sm font-semibold text-white">BM Patel Smart OMR</span><span className="block text-[11px] text-sky-200/80">Science Department</span></span>}</Link>
      <nav aria-label="Main menu" className="scroll-thin flex-1 space-y-4 overflow-y-auto px-3 py-4">
        {MENU.map(({ group, items }) => {
          const shown = items.filter((i) => can(...i.perms));
          return shown.length === 0 ? null : (
            <div key={group} className="space-y-0.5">
              {group && (collapsed ? <div className="mx-2 border-t border-white/10" /> : <p className="px-3 pb-1 text-[10px] font-semibold tracking-widest text-sky-200/60 uppercase">{group}</p>)}
              {shown.map(({ to, label, icon: Icon }) => <NavLink key={to} to={to} end={to === '/' || to === '/scanning'} onClick={onNavigate} title={collapsed ? label : undefined} className={({ isActive }) => cx('relative flex items-center gap-3 rounded-lg px-3 py-2 text-sm font-medium transition', isActive ? 'bg-white/15 text-white before:absolute before:top-2 before:bottom-2 before:left-0 before:w-1 before:rounded-r before:bg-brand-400' : 'hover:bg-white/5 hover:text-white', collapsed && 'justify-center px-0')}><Icon className="size-[18px] shrink-0" aria-hidden /><span className={cx('truncate', collapsed && 'sr-only')}>{label}</span></NavLink>)}
            </div>
          );
        })}
      </nav>
    </div>
  );
}
function Pop({ label, button, children }: { label: string; button: ReactNode; children: (close: () => void) => ReactNode }) {
  const [open, setOpen] = useState(false);
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!open) return;
    const down = (e: MouseEvent) => { if (!ref.current?.contains(e.target as Node)) setOpen(false); };
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') setOpen(false); };
    document.addEventListener('mousedown', down); document.addEventListener('keydown', key);
    return () => { document.removeEventListener('mousedown', down); document.removeEventListener('keydown', key); };
  }, [open]);
  return <div ref={ref} className="relative"><button type="button" aria-label={label} aria-haspopup="true" aria-expanded={open} onClick={() => setOpen(!open)} className="flex items-center rounded-lg hover:bg-soft">{button}</button>{open && <div className="absolute top-full right-0 z-40 mt-2 animate-pop rounded-xl border border-line bg-surface shadow-xl">{children(() => setOpen(false))}</div>}</div>;
}
interface Note { id: string; title: string; message: string; link?: string; createdAt: string; readAt?: string }
function Notifications() {
  const qc = useQueryClient();
  const nav = useNavigate();
  const { data } = useQuery({ queryKey: ['notifications'], queryFn: () => api.get<{ unread: number; items: Note[] }>('/notifications'), refetchInterval: 45_000 });
  const read = async () => { await api.post('/notifications/read'); await qc.invalidateQueries({ queryKey: ['notifications'] }); };
  return (
    <Pop label={`Notifications, ${data?.unread ?? 0} unread`} button={<span className="relative p-2"><Bell className="size-5 text-muted" />{!!data?.unread && <span className="num absolute -top-0.5 -right-0.5 grid h-4 min-w-4 place-items-center rounded-full bg-accent px-1 text-[10px] font-bold text-white">{data.unread}</span>}</span>}>
      {(close) => (
        <div className="w-80">
          <div className="flex items-center justify-between border-b border-line px-4 py-2.5"><p className="text-sm font-semibold">Notifications</p>{!!data?.unread && <button type="button" onClick={read} className="text-xs text-link hover:underline">Mark all read</button>}</div>
          <ul className="scroll-thin max-h-96 overflow-y-auto">{data?.items.length ? data.items.map((n) => <li key={n.id}><button type="button" onClick={() => { close(); if (n.link) nav(n.link); }} className={cx('block w-full border-b border-line/60 px-4 py-2.5 text-left hover:bg-soft', !n.readAt && 'bg-tint/60')}><p className="text-sm font-medium">{n.title}</p><p className="text-xs text-muted">{n.message}</p><p className="mt-0.5 text-[11px] text-muted">{fmtTime(n.createdAt)}</p></button></li>) : <li className="px-4 py-8 text-center text-sm text-muted">No notifications</li>}</ul>
        </div>
      )}
    </Pop>
  );
}
export function AppShell() {
  const { me, signOut, dark, toggleDark } = useSession();
  const [collapsed, setCollapsed] = useState(localStorage.getItem('bmp.side') === '1');
  const [mobile, setMobile] = useState(false);
  const { pathname } = useLocation();
  const main = useRef<HTMLElement>(null);
  useEffect(() => { main.current?.scrollTo(0, 0); }, [pathname]);
  return (
    <div className="flex h-full">
      <a href="#main" className="sr-only focus:not-sr-only focus:fixed focus:z-50 focus:m-2 focus:rounded focus:bg-surface focus:px-3 focus:py-2">Skip to content</a>
      <aside className={cx('hidden shrink-0 transition-[width] duration-200 lg:block', collapsed ? 'w-16' : 'w-60')}><Sidebar collapsed={collapsed} /></aside>
      {mobile && <div className="fixed inset-0 z-50 lg:hidden"><div className="absolute inset-0 bg-slate-950/50" onClick={() => setMobile(false)} /><div className="absolute inset-y-0 left-0 w-64"><Sidebar collapsed={false} onNavigate={() => setMobile(false)} /></div></div>}
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex h-14 shrink-0 items-center gap-2 border-b border-line bg-surface px-4">
          <button type="button" aria-label="Open menu" onClick={() => setMobile(true)} className="rounded-lg p-2 text-muted hover:bg-soft lg:hidden"><Menu className="size-5" /></button>
          <button type="button" aria-label={collapsed ? 'Expand menu' : 'Collapse menu'} onClick={() => { localStorage.setItem('bmp.side', collapsed ? '0' : '1'); setCollapsed(!collapsed); }} className="hidden rounded-lg p-2 text-muted hover:bg-soft lg:block">{collapsed ? <ChevronsRight className="size-5" /> : <ChevronsLeft className="size-5" />}</button>
          <p className="hidden truncate text-sm text-muted sm:block">Shree B.M. Patel School</p>
          <div className="ml-auto flex items-center gap-1">
            <button type="button" onClick={toggleDark} aria-label={dark ? 'Use light mode' : 'Use dark mode'} className="rounded-lg p-2 text-muted hover:bg-soft">{dark ? <Sun className="size-5" /> : <Moon className="size-5" />}</button>
            <Notifications />
            <Pop label="My account" button={<span className="flex items-center gap-2 p-1.5 pr-2"><span className="grid size-8 place-items-center rounded-full bg-brand-600 text-xs font-bold text-white">{me!.fullName.split(' ').map((w) => w[0]).slice(0, 2).join('')}</span><span className="hidden text-left leading-tight md:block"><span className="block text-sm font-medium">{me!.fullName}</span><span className="block text-[11px] text-muted">{me!.roleName}</span></span></span>}>
              {() => <div className="w-52 p-1.5"><Link to="/change-password" className="flex items-center gap-2 rounded-lg px-3 py-2 text-sm hover:bg-soft"><KeyRound className="size-4" />Change password</Link><button type="button" onClick={signOut} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-sm hover:bg-soft"><LogOut className="size-4" />Sign out</button></div>}
            </Pop>
          </div>
        </header>
        <main id="main" ref={main} className="scroll-thin flex-1 overflow-y-auto p-4 sm:p-6"><div className="mx-auto max-w-[1500px]"><Outlet /></div></main>
      </div>
    </div>
  );
}
