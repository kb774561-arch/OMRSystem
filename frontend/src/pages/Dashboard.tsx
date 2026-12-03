import { useState } from 'react';
import { Link } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { AlertTriangle, BookOpen, CalendarDays, ChevronLeft, ChevronRight, ClipboardCheck, ClipboardList, FileCheck2, GraduationCap, ListChecks, Plus, Printer, ScanLine, Trophy, Users, type LucideIcon } from 'lucide-react';
import { api } from '../lib/api';
import { useSession } from '../lib/session';
import { cx, fmtDate, fmtNum, fmtTime } from '../lib/format';
import { ChartCard, HBars, Lines, VBars, type Pt } from '../components/charts';
import { Badge, Button, Card, Empty, ErrorBox, PageHeader, Skeleton, Stat } from '../components/ui';

interface Cal { id: string; code: string; name: string; date: string; time?: string; status: string; className: string }
interface Dash { role: string; kpis: { key: string; label: string; value: number; hint?: string; link?: string }[]; examPerformance: Pt[]; subjectPerformance: Pt[]; batchPerformance: Pt[]; scanStatus: Pt[]; sheetsPerDay: Pt[]; questionStatus: Pt[]; myProgress: Pt[]; recent: { at: string; userName: string; action: string; summary?: string }[]; calendar: Cal[] }
const ICON: Record<string, LucideIcon> = { students: GraduationCap, teachers: Users, exams: ClipboardList, upcoming: CalendarDays, sheets: ScanLine, approvals: FileCheck2, verify: ClipboardCheck, review: AlertTriangle, corrections: ClipboardCheck, pendingBatches: ScanLine, sheetsToday: ScanLine, failed: AlertTriangle, toPrint: Printer, scanners: Printer, subjects: BookOpen, questions: ListChecks, pendingQuestions: ListChecks, results: Trophy, published: Trophy, average: Trophy, best: Trophy, bestRank: Trophy };

const useDashboard = () => useQuery({ queryKey: ['dashboard'], queryFn: () => api.get<Dash>('/analytics/dashboard'), refetchInterval: 60_000 });

export function Calendar({ items, linkable = true }: { items: Cal[]; linkable?: boolean }) {
  const [m, setM] = useState(() => { const d = new Date(); return new Date(d.getFullYear(), d.getMonth(), 1); });
  const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
  const start = new Date(m); start.setDate(1 - ((m.getDay() + 6) % 7));
  const days = Array.from({ length: 42 }, (_, i) => { const d = new Date(start); d.setDate(start.getDate() + i); return d; });
  const today = iso(new Date());
  return (
    <div>
      <div className="mb-2 flex items-center justify-between"><button type="button" aria-label="Previous month" onClick={() => setM(new Date(m.getFullYear(), m.getMonth() - 1, 1))} className="rounded p-1 hover:bg-soft"><ChevronLeft className="size-4" /></button><p className="text-sm font-semibold" aria-live="polite">{m.toLocaleDateString('en-IN', { month: 'long', year: 'numeric' })}</p><button type="button" aria-label="Next month" onClick={() => setM(new Date(m.getFullYear(), m.getMonth() + 1, 1))} className="rounded p-1 hover:bg-soft"><ChevronRight className="size-4" /></button></div>
      <div className="grid grid-cols-7 gap-px overflow-hidden rounded-lg border border-line bg-line text-xs">
        {['Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun'].map((d) => <div key={d} className="bg-soft py-1 text-center font-semibold text-muted">{d}</div>)}
        {days.map((d) => {
          const k = iso(d), list = items.filter((x) => x.date === k);
          return (
            <div key={k} className={cx('min-h-14 bg-surface p-1', d.getMonth() !== m.getMonth() && 'opacity-45')}>
              <span className={cx('num inline-grid size-5 place-items-center rounded-full', k === today && 'bg-brand-600 font-bold text-white')}>{d.getDate()}</span>
              {list.slice(0, 3).map((x) => linkable ? <Link key={x.id} to={`/exams/${x.id}`} title={`${x.name} · ${x.className}`} className="mt-0.5 block truncate rounded bg-tint px-1 py-0.5 text-[10px] font-medium text-link hover:underline">{x.name}</Link> : <span key={x.id} title={x.name} className="mt-0.5 block truncate rounded bg-tint px-1 py-0.5 text-[10px] font-medium text-link">{x.name}</span>)}
              {list.length > 3 && <span className="text-[10px] text-muted">+{list.length - 3} more</span>}
            </div>
          );
        })}
      </div>
    </div>
  );
}
export function CalendarPage() {
  const q = useDashboard();
  return <><PageHeader title="Exam calendar" subtitle="From one month back to three months ahead" />{q.isError ? <ErrorBox error={q.error} retry={() => q.refetch()} /> : <Card className="p-4">{q.data ? <Calendar items={q.data.calendar} /> : <Skeleton className="h-96" />}</Card>}</>;
}

export default function Dashboard() {
  const { me, can } = useSession();
  const q = useDashboard();
  const d = q.data, load = q.isPending;
  const upcoming = (d?.calendar ?? []).filter((c) => c.date >= new Date().toISOString().slice(0, 10)).slice(0, 5);
  const student = d?.role === 'STUDENT';
  const quick: [string, string, LucideIcon, string][] = [['/exams/new', 'New examination', Plus, 'exams.create'], ['/questions/new', 'New question', ListChecks, 'questions.create'], ['/scanning', 'Start scanning', ScanLine, 'scan.upload'], ['/exams?status=Locked', 'Print papers', Printer, 'papers.print'], ['/results', 'Results', Trophy, 'results.view'], ['/my-results', 'My results', Trophy, 'self.results']];
  if (q.isError) return <ErrorBox error={q.error} retry={() => q.refetch()} />;
  return (
    <>
      <PageHeader title={`Welcome, ${me!.fullName}`} subtitle={`${me!.roleName} · ${new Date().toLocaleDateString('en-IN', { weekday: 'long', day: 'numeric', month: 'long' })}`} actions={quick.filter((x) => can(x[3])).slice(0, 4).map(([to, label, Icon]) => <Link key={to} to={to}><Button icon={<Icon className="size-4" />}>{label}</Button></Link>)} />
      <div className="grid grid-cols-2 gap-3 md:grid-cols-3 xl:grid-cols-5">{load ? Array.from({ length: 5 }, (_, i) => <Skeleton key={i} className="h-24" />) : d!.kpis.map((k) => <Stat key={k.key} label={k.label} value={fmtNum(k.value)} to={k.link ?? undefined} icon={ICON[k.key]} hint={k.hint ?? undefined} />)}</div>
      <div className="mt-4 grid gap-4 xl:grid-cols-3">
        {student && <ChartCard className="xl:col-span-2" title="My progress" subtitle="Percentage in each published examination" names={['My %', 'Class average %']} rows={d!.myProgress}><Lines rows={d!.myProgress} names={['My %', 'Class average %']} /></ChartCard>}
        {can('results.view') && <ChartCard className="xl:col-span-2" title="Examination performance" subtitle="Average and highest percentage, latest eight" names={['Average %', 'Highest %']} rows={d?.examPerformance ?? []} loading={load}><Lines rows={d?.examPerformance ?? []} names={['Average %', 'Highest %']} /></ChartCard>}
        {(student || can('results.view')) && <ChartCard title="Subject performance" subtitle="Marks scored, as a percentage" names={['Score %']} rows={d?.subjectPerformance ?? []} loading={load}><HBars rows={d?.subjectPerformance ?? []} unit="%" bySubject max={100} /></ChartCard>}
        {can('scan.view') && <ChartCard className={can('results.view') ? '' : 'xl:col-span-2'} title="Sheets read per day" subtitle="Last 14 days" names={['Sheets']} rows={d?.sheetsPerDay ?? []} loading={load}><VBars rows={d?.sheetsPerDay ?? []} name="Sheets" /></ChartCard>}
        {can('scan.view') && <ChartCard title="Scan status" subtitle="All scanned pages" names={['Pages']} rows={d?.scanStatus ?? []} loading={load}><HBars rows={d?.scanStatus ?? []} /></ChartCard>}
        {can('results.view') && !!d?.batchPerformance.length && <ChartCard title="Batch performance" subtitle="Average percentage" names={['Average %']} rows={d.batchPerformance}><HBars rows={d.batchPerformance} unit="%" max={100} /></ChartCard>}
        {can('questions.view') && !can('scan.view') && <ChartCard title="Question bank" subtitle="Questions at each step" names={['Questions']} rows={d?.questionStatus ?? []} loading={load}><HBars rows={d?.questionStatus ?? []} /></ChartCard>}
        <Card className="p-4 xl:col-span-2"><h3 className="mb-3 text-sm font-semibold">Examination calendar</h3>{load ? <Skeleton className="h-72" /> : <Calendar items={d!.calendar} linkable={!student} />}</Card>
        <div className="space-y-4">
          <Card className="p-4"><h3 className="mb-2 text-sm font-semibold">Coming up</h3>{upcoming.length === 0 ? <p className="py-4 text-sm text-muted">No examination is planned.</p> : <ul className="divide-y divide-line">{upcoming.map((u) => <li key={u.id} className="flex items-center justify-between gap-2 py-2"><div className="min-w-0"><p className="truncate text-sm font-medium">{student ? u.name : <Link to={`/exams/${u.id}`} className="hover:text-link">{u.name}</Link>}</p><p className="text-xs text-muted">{fmtDate(u.date)} · {u.className}</p></div>{!student && <Badge value={u.status} />}</li>)}</ul>}</Card>
          {!student && <Card className="p-4"><h3 className="mb-2 text-sm font-semibold">Recent activity</h3>{!d?.recent.length ? <Empty title="No activity yet" /> : <ul className="space-y-2.5">{d.recent.map((r, i) => <li key={i} className="text-sm"><p className="line-clamp-2">{r.summary}</p><p className="text-xs text-muted">{r.userName} · {fmtTime(r.at)}</p></li>)}</ul>}</Card>}
        </div>
      </div>
    </>
  );
}
