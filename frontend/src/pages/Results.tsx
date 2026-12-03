import { useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { AlertTriangle, CheckCircle2, Download, FileText, Printer, RefreshCw, Trophy } from 'lucide-react';
import { toast } from 'sonner';
import { api, download, preview } from '../lib/api';
import { useSession } from '../lib/session';
import { cx, fmtDate, fmtNum, fmtTime } from '../lib/format';
import { ChartCard, HBars, Lines, type Pt, VBars } from '../components/charts';
import { DataTable } from '../components/DataTable';
import { useOptions } from '../components/CrudPage';
import { Badge, Button, Card, Check, ConfirmDialog, Dl, Drawer, Empty, ErrorBox, Field, FormDrawer, Loading, PageHeader, Select, Stat, Tabs, Textarea, type Ask } from '../components/ui';
import { useExam, type ExamRow } from './Exams';

interface Res { id: string; examinationId: string; examCode: string; examName: string; examDate: string; studentId: string; rank: number; rollNumber: string; studentName: string; className: string; divisionName: string; batchName?: string; group: string; setCode: string; correct: number; incorrect: number; unanswered: number; multipleMarked: number; totalMarks: number; maxMarks: number; percentage: number; batchRank?: number; classRank: number; runStatus: string; runNo: number }
interface RunDto { id: string; runNo: number; status: string; answerKeyVersion: number; reason?: string; studentsEvaluated: number; sheetsExcluded: number; isCurrent: boolean; createdAt: string; publishedAt?: string; actions: { action: string; remarks?: string; userName: string; at: string }[] }
interface Ready { eligible: number; sheetsScanned: number; ready: number; needsReview: number; missingPages: number; notScanned: number; keysApproved: boolean; keyVersion?: number; newerKeyThanRun: boolean; problems: string[] }
interface View { result: Res; subjects: { name: string; correct: number; incorrect: number; unanswered: number; multiple: number; marks: number; maxMarks: number }[]; chapters: { subject: string; chapter: string; total: number; correct: number; incorrect: number; unanswered: number }[]; answers?: { position: number; questionNo: string; subjectName: string; chapterName: string; marked: string; correctOptions: string; outcome: string; marks: number }[] | null; outOf: number; publishedAt?: string }
interface Analytics { students: number; average: number; highest: number; lowest: number; median: number; maxMarks: number; distribution: { label: string; count: number }[]; subjects: Pt[]; batches: Pt[]; divisions: Pt[]; sets: Pt[]; chapters: { subjectName: string; chapterName: string; asked: number; correct: number; percentCorrect: number }[]; questions: { questionNo: string; subjectName: string; chapterName: string; attempts: number; correct: number; wrong: number; blank: number; percentCorrect: number }[] }

export function ResultExams() {
  const nav = useNavigate();
  return (
    <>
      <PageHeader title="Results" subtitle="Choose an examination to mark, verify or publish" crumbs={[{ label: 'Results' }]} actions={<Button icon={<Trophy className="size-4" />} onClick={() => nav('/results/series')}>Combined series result</Button>} />
      <DataTable<ExamRow> url="/exams" inUrl fixed={{ status: 'Scanning,Evaluated,Verified,Published' }} exportName="examinations" onRow={(r) => nav(`/results/${r.id}`)} columns={[{ key: 'code', header: 'Code', filter: 'text' }, { key: 'name', header: 'Name', filter: 'text' }, { key: 'examTypeName', header: 'Type' }, { key: 'className', header: 'Class' }, { key: 'examDate', header: 'Date', filter: 'date', render: (r) => fmtDate(r.examDate) }, { key: 'totalMarks', header: 'Marks', align: 'right', render: (r) => fmtNum(r.totalMarks) }, { key: 'status', header: 'Status', render: (r) => <Badge value={r.status} /> }]} />
    </>
  );
}
export function ResultDetail() {
  const { examId: id } = useParams();
  const { can } = useSession();
  const qc = useQueryClient();
  const ex = useExam(id);
  const [tab, setTab] = useState<'list' | 'analysis' | 'history'>('list');
  const ready = useQuery({ queryKey: ['ready', id], queryFn: () => api.get<Ready>(`/results/exams/${id}/readiness`) });
  const runs = useQuery({ queryKey: ['runs', id], queryFn: () => api.get<RunDto[]>(`/results/exams/${id}/runs`) });
  const [ask, setAsk] = useState<Ask | null>(null);
  const [evalOpen, setEvalOpen] = useState(false);
  const [ev, setEv] = useState({ reason: '', excludeUnresolved: false });
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [view, setView] = useState<string | null>(null);
  const [runId, setRunId] = useState<string>();
  if (ex.isError) return <ErrorBox error={ex.error} />;
  if (!ex.data || !ready.data || !runs.data) return <Loading />;
  const e = ex.data.exam, r = ready.data, cur = runs.data.find((x) => x.isCurrent), again = runs.data.length > 0;
  const evaluate = async () => {
    if (again && !ev.reason.trim()) { setError('Give a reason for marking again.'); return; }
    setBusy(true); setError('');
    try { await api.post(`/results/exams/${id}/evaluate`, { reason: ev.reason || null, excludeUnresolved: ev.excludeUnresolved }); toast.success('Sheets marked'); setEvalOpen(false); setRunId(undefined); await qc.invalidateQueries(); } catch (x) { setError((x as Error).message); } finally { setBusy(false); }
  };
  const step = (title: string, message: string, url: string, o: Partial<Ask>) => setAsk({ title, message, ...o, run: async (reason) => { await api.post(`/results/exams/${id}/${url}`, { reason: reason || null }); toast.success('Done'); await qc.invalidateQueries(); } });
  const get = (u: string) => download(u).catch((x) => toast.error(x.message));
  return (
    <>
      <PageHeader title={e.name} subtitle={`${e.code} · ${fmtDate(e.examDate)} · ${fmtNum(e.totalMarks)} marks`} crumbs={[{ label: 'Results', to: '/results' }]} badge={<><Badge value={e.status} />{cur && <span className="text-xs text-muted">run {cur.runNo}, key version {cur.answerKeyVersion}</span>}</>}
        actions={<>
          {can('results.evaluate') && <Button icon={<RefreshCw className="size-4" />} variant={again ? 'secondary' : 'primary'} onClick={() => { setEv({ reason: '', excludeUnresolved: false }); setError(''); setEvalOpen(true); }}>{again ? 'Mark again' : 'Mark sheets'}</Button>}
          {cur && ['Draft', 'Verified'].includes(cur.status) && can('results.verify') && <Button onClick={() => step('Reject these results?', 'They will not be published.', 'reject', { reason: true, danger: true, confirm: 'Reject' })}>Reject</Button>}
          {cur?.status === 'Draft' && can('results.verify') && <Button variant="primary" icon={<CheckCircle2 className="size-4" />} onClick={() => step('Verify these results?', `${cur.studentsEvaluated} students. Check the marks and rank list first.`, 'verify', { confirm: 'Verify' })}>Verify</Button>}
          {cur?.status === 'Verified' && can('results.publish') && <Button variant="primary" onClick={() => step('Publish these results?', `${cur.studentsEvaluated} students will see their marks.`, 'publish', { confirm: 'Publish' })}>Publish</Button>}
        </>} />
      <div className="mb-4 grid grid-cols-2 gap-3 md:grid-cols-5"><Stat label="Eligible students" value={r.eligible} /><Stat label="Sheets scanned" value={r.sheetsScanned} /><Stat label="Ready to mark" value={r.ready} /><Stat label="Need review" value={r.needsReview} to={r.needsReview ? `/scanning/sheets?status=NeedsReview&examCode=${e.code}` : undefined} /><Stat label="Not scanned" value={r.notScanned} /></div>
      {(r.problems.length > 0 || r.newerKeyThanRun) && <Card className="mb-4 border-amber-400 p-4"><ul className="space-y-1 text-sm">{r.newerKeyThanRun && <li className="flex gap-2"><AlertTriangle className="size-4 text-amber-600" />The answer key was revised after marking. Mark the sheets again.</li>}{r.problems.map((p) => <li key={p} className="flex gap-2"><AlertTriangle className="size-4 text-amber-600" />{p}</li>)}</ul></Card>}
      <Tabs value={tab} onChange={setTab} tabs={[{ id: 'list', label: 'Rank list' }, { id: 'analysis', label: 'Analysis' }, { id: 'history', label: 'Marking history', count: runs.data.length }]} />
      {tab === 'list' && (!again ? <Card><Empty title="Not marked yet" message="Settle the problems above, then mark the sheets." /></Card> : <>
        {runId && <p className="mb-3 rounded-lg bg-soft px-4 py-2 text-sm">You are looking at old run {runs.data.find((x) => x.id === runId)?.runNo}. <button type="button" className="text-link underline" onClick={() => setRunId(undefined)}>Back to the current run</button></p>}
        <DataTable<Res> key={runId ?? 'cur'} url={`/results/exams/${id}${runId ? `?runId=${runId}` : ''}`} exportUrl={`/results/exams/${id}/export`} exportName={can('reports.export') && !runId ? 'results' : undefined} pageSize={50} onRow={(x) => setView(x.id)} searchHint="Roll number or name"
          toolbar={can('reports.export') && !runId && <><Button size="sm" icon={<Printer className="size-3.5" />} onClick={() => preview(`/results/exams/${id}/ranklist`).catch((x) => toast.error(x.message))}>Rank list PDF</Button><Button size="sm" icon={<FileText className="size-3.5" />} onClick={() => get(`/results/exams/${id}/scorecards`)}>All scorecards</Button></>}
          filters={[{ key: 'group', label: 'Group', options: ['A', 'B', 'AB'].map((g) => ({ value: g, label: g })) }]}
          columns={[{ key: 'rank', header: 'Rank', align: 'right', render: (x) => <b>{x.rank}</b> }, { key: 'rollNumber', header: 'Roll no.', filter: 'text' }, { key: 'studentName', header: 'Student', filter: 'text' }, { key: 'divisionName', header: 'Division', filter: 'text' }, { key: 'batchName', header: 'Batch', filter: 'text' }, { key: 'setCode', header: 'Set' }, { key: 'correct', header: 'Right', align: 'right' }, { key: 'incorrect', header: 'Wrong', align: 'right' }, { key: 'unanswered', header: 'Blank', align: 'right' }, { key: 'multipleMarked', header: 'Multiple', align: 'right' }, { key: 'totalMarks', header: 'Marks', align: 'right', filter: 'number', render: (x) => <b>{fmtNum(x.totalMarks)}</b> }, { key: 'percentage', header: '%', align: 'right', render: (x) => x.percentage.toFixed(2) }, { key: 'batchRank', header: 'Batch rank', align: 'right' }, { key: 'classRank', header: 'Division rank', align: 'right' }]} /></>)}
      {tab === 'analysis' && <ExamAnalysis id={id!} />}
      {tab === 'history' && <div className="space-y-3">{runs.data.length === 0 ? <Card><Empty title="Not marked yet" /></Card> : runs.data.map((x) => <Card key={x.id} className="p-4"><div className="flex flex-wrap items-center gap-3"><b>Run {x.runNo}</b><Badge value={x.status} />{x.isCurrent && <Badge value="Current" tone="info" />}<span className="text-sm text-muted">{fmtTime(x.createdAt)} · key version {x.answerKeyVersion} · {x.studentsEvaluated} students{x.sheetsExcluded > 0 && ` · ${x.sheetsExcluded} sheet(s) left out`}</span>{!x.isCurrent && <Button size="sm" className="ml-auto" onClick={() => { setRunId(x.id); setTab('list'); }}>See these marks</Button>}</div>{x.reason && <p className="mt-1 text-sm">Reason: {x.reason}</p>}<ul className="mt-2 text-xs text-muted">{x.actions.map((a, i) => <li key={i}>{fmtTime(a.at)}: {a.action} by {a.userName}{a.remarks && ` – ${a.remarks}`}</li>)}</ul></Card>)}</div>}
      <FormDrawer open={evalOpen} onClose={() => setEvalOpen(false)} title={again ? 'Mark the sheets again' : 'Mark the sheets'} subtitle={`${r.ready} sheets with answer key version ${r.keyVersion ?? '–'}`} onSubmit={evaluate} submitting={busy} submitLabel="Mark now">
        {again && <><p className="rounded-lg bg-tint p-3 text-sm">The earlier marks are kept. Students see the old published marks until you publish the new ones.</p><Field label="Reason" htmlFor="er"><Textarea id="er" value={ev.reason} onChange={(x) => setEv({ ...ev, reason: x.target.value })} /></Field></>}
        {r.needsReview + r.missingPages > 0 && <Check label={`Leave out ${r.needsReview + r.missingPages} unfinished sheet(s)`} checked={ev.excludeUnresolved} onChange={(x) => setEv({ ...ev, excludeUnresolved: x.target.checked })} />}
        {error && <p role="alert" className="text-sm font-medium text-accent dark:text-red-400">{error}</p>}
      </FormDrawer>
      <ResultDrawer id={view} onClose={() => setView(null)} />
      <ConfirmDialog ask={ask} onClose={() => setAsk(null)} />
    </>
  );
}
function ResultDrawer({ id, onClose }: { id: string | null; onClose: () => void }) {
  return <Drawer wide open={!!id} onClose={onClose} title="Student result" footer={id && <Button icon={<Download className="size-4" />} onClick={() => download(`/results/${id}/scorecard`).catch((e) => toast.error(e.message))}>Scorecard PDF</Button>}>{id && <ResultBody id={id} />}</Drawer>;
}
function ResultBody({ id }: { id: string }) {
  const q = useQuery({ queryKey: ['result', id], queryFn: () => api.get<View>(`/results/${id}`) });
  if (q.isError) return <ErrorBox error={q.error} />;
  if (!q.data) return <Loading />;
  const { result: r, subjects, chapters, answers, outOf } = q.data;
  return (
    <div className="space-y-5">
      <Dl items={[['Student', r.studentName], ['Roll number', r.rollNumber], ['Examination', r.examName], ['Date', fmtDate(r.examDate)], ['Class', `${r.className} / ${r.divisionName}`], ['Batch', r.batchName ?? '–']]} />
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-4"><Stat label="Marks" value={`${fmtNum(r.totalMarks)} / ${fmtNum(r.maxMarks)}`} /><Stat label="Percentage" value={`${r.percentage.toFixed(2)}%`} /><Stat label={`Rank of ${outOf}`} value={r.rank} /><Stat label="Batch rank" value={r.batchRank ?? '–'} /></div>
      <Table head={['Subject', 'Right', 'Wrong', 'Blank', 'Multiple', 'Marks']} rows={subjects.map((s) => [s.name, s.correct, s.incorrect, s.unanswered, s.multiple, `${fmtNum(s.marks)} / ${fmtNum(s.maxMarks)}`])} />
      <div><p className="mb-2 text-sm font-semibold">Chapters</p><Table head={['Chapter', 'Questions', 'Right', 'Wrong', 'Blank']} rows={chapters.map((c) => [`${c.subject}: ${c.chapter}`, c.total, c.correct, c.incorrect, c.unanswered])} /></div>
      {answers && <div><p className="mb-2 text-sm font-semibold">Answers (Set {r.setCode})</p><div className="grid grid-cols-2 gap-1.5 sm:grid-cols-4">{answers.map((a) => <div key={a.position} title={`${a.questionNo}, ${a.chapterName}`} className={cx('flex items-center justify-between rounded-lg border px-2 py-1 text-xs', a.outcome === 'Correct' || a.outcome === 'Bonus' ? 'border-emerald-400 bg-emerald-50 dark:bg-emerald-950/40' : a.outcome === 'Unanswered' || a.outcome === 'Cancelled' ? 'border-line' : 'border-red-300 bg-red-50 dark:bg-red-950/40')}><span className="num text-muted">{a.position}</span><span>{a.marked || '–'} <span className="text-muted">/ {a.outcome === 'Bonus' ? 'bonus' : a.outcome === 'Cancelled' ? 'cancelled' : a.correctOptions}</span></span><span className="num font-semibold">{a.marks > 0 ? '+' : ''}{fmtNum(a.marks)}</span></div>)}</div><p className="mt-1 text-xs text-muted">Your mark / right answer, and the marks given</p></div>}
    </div>
  );
}
const Table = ({ head, rows }: { head: string[]; rows: (string | number)[][] }) => <div className="overflow-x-auto"><table className="w-full text-sm"><thead className="bg-soft text-left text-xs text-muted"><tr>{head.map((h, i) => <th key={h} className={cx('px-3 py-2', i > 0 && 'text-right')}>{h}</th>)}</tr></thead><tbody>{rows.map((r, i) => <tr key={i} className="border-t border-line">{r.map((c, j) => <td key={j} className={cx('px-3 py-1.5', j > 0 && 'num text-right')}>{c}</td>)}</tr>)}</tbody></table></div>;

export function ExamAnalysis({ id }: { id: string }) {
  const { can } = useSession();
  const q = useQuery({ queryKey: ['analysis', id], queryFn: () => api.get<Analytics>(`/analytics/exams/${id}`), enabled: can('analytics.view') });
  if (!can('analytics.view')) return <Card><Empty title="You do not have access to analytics" /></Card>;
  if (q.isError) return <ErrorBox error={q.error} />;
  if (!q.data) return <Loading />;
  const d = q.data;
  if (!d.students) return <Card><Empty title="Not marked yet" /></Card>;
  const spread = d.distribution.map((x) => ({ label: x.label, value: x.count }));
  return (
    <div className="space-y-4">
      <div className="grid grid-cols-2 gap-3 md:grid-cols-5"><Stat label="Students" value={d.students} /><Stat label="Average" value={fmtNum(d.average)} hint={`of ${fmtNum(d.maxMarks)}`} /><Stat label="Median" value={fmtNum(d.median)} /><Stat label="Highest" value={fmtNum(d.highest)} /><Stat label="Lowest" value={fmtNum(d.lowest)} /></div>
      <div className="grid gap-4 lg:grid-cols-2">
        <ChartCard title="Spread of marks" subtitle="Students in each percentage band" names={['Students']} rows={spread}><VBars rows={spread} name="Students" /></ChartCard>
        <ChartCard title="Subjects" subtitle="Marks scored, as a percentage" names={['Score %', 'Highest marks']} rows={d.subjects}><HBars rows={d.subjects} unit="%" bySubject max={100} /></ChartCard>
        <ChartCard title="Batches" subtitle="Average percentage" names={['Average %', 'Students']} rows={d.batches} height={200}><HBars rows={d.batches} unit="%" max={100} /></ChartCard>
        <ChartCard title="Paper sets" subtitle="Average percentage: sets should be close to each other" names={['Average %', 'Students']} rows={d.sets.map((s) => ({ ...s, label: `Set ${s.label}` }))} height={200}><HBars rows={d.sets.map((s) => ({ ...s, label: `Set ${s.label}` }))} unit="%" max={100} /></ChartCard>
      </div>
      <div className="grid gap-4 lg:grid-cols-2">
        <Card className="p-4"><p className="mb-2 text-sm font-semibold">Weakest chapters first</p><div className="scroll-thin max-h-96 overflow-y-auto"><Table head={['Chapter', 'Answers', 'Right', '% right']} rows={d.chapters.map((c) => [`${c.subjectName}: ${c.chapterName}`, c.asked, c.correct, c.percentCorrect.toFixed(1)])} /></div></Card>
        <Card className="p-4"><p className="mb-2 text-sm font-semibold">Hardest questions first</p><div className="scroll-thin max-h-96 overflow-y-auto"><Table head={['Question', 'Right', 'Wrong', 'Blank', '% right']} rows={d.questions.map((x) => [`${x.questionNo} ${x.chapterName}`, x.correct, x.wrong, x.blank, x.percentCorrect.toFixed(1)])} /></div></Card>
      </div>
    </div>
  );
}
export function SeriesResult() {
  const { can } = useSession();
  const names = useQuery({ queryKey: ['series'], queryFn: () => api.get<string[]>('/results/series') });
  const [name, setName] = useState('');
  const pick = name || names.data?.[0] || '';
  const q = useQuery({ queryKey: ['series', pick], queryFn: () => api.get<{ headers: string[]; rows: string[][] }>(`/results/series/table?name=${encodeURIComponent(pick)}`), enabled: !!pick });
  return (
    <>
      <PageHeader title="Combined series result" subtitle="Marks of all papers in a series. Each group is ranked separately, because groups sit different papers." crumbs={[{ label: 'Results', to: '/results' }]} actions={<><Select aria-label="Series" className="!w-auto" value={pick} onChange={(e) => setName(e.target.value)}>{names.data?.map((n) => <option key={n}>{n}</option>)}</Select>{can('reports.export') && pick && <Button icon={<Download className="size-4" />} onClick={() => download(`/results/series/export?name=${encodeURIComponent(pick)}`).catch((e) => toast.error(e.message))}>Excel</Button>}</>} />
      {names.data?.length === 0 ? <Card><Empty title="No series yet" message="Give papers the same series name when you create them." /></Card> : !q.data ? <Loading /> : q.data.rows.length === 0 ? <Card><Empty title="Not marked yet" /></Card> : <Card className="p-4"><Table head={q.data.headers} rows={q.data.rows} /></Card>}
    </>
  );
}

/* ---------- analytics ---------- */
export function AnalyticsPage() {
  const [tab, setTab] = useState<'compare' | 'student'>('compare');
  const classes = useOptions('/classes'), types = useOptions('/exam-types');
  const [f, setF] = useState({ classId: '', examTypeId: '' });
  const [text, setText] = useState('');
  const [sid, setSid] = useState('');
  const cmp = useQuery({ queryKey: ['compare', f], queryFn: () => api.get<{ examId: string; code: string; name: string; date: string; averagePercent: number; highestPercent: number; students: number }[]>(`/analytics/compare?${new URLSearchParams(Object.entries(f).filter(([, v]) => v))}`) });
  const found = useQuery({ queryKey: ['find', text], queryFn: async () => (await api.get<{ items: { id: string; rollNumber: string; fullName: string }[] }>(`/students?pageSize=8&search=${encodeURIComponent(text)}`)).items, enabled: text.length > 1 });
  const prog = useQuery({ queryKey: ['progress', sid], queryFn: () => api.get<{ examCode: string; examName: string; date: string; percentage: number; classAverage: number; rank: number }[]>(`/analytics/students/${sid}/progress`), enabled: !!sid });
  const rows = (cmp.data ?? []).map((c) => ({ label: c.code, value: c.averagePercent, value2: c.highestPercent }));
  const pr = (prog.data ?? []).map((p) => ({ label: p.examCode, value: p.percentage, value2: p.classAverage }));
  return (
    <>
      <PageHeader title="Analytics" crumbs={[{ label: 'Results' }]} />
      <Tabs value={tab} onChange={setTab} tabs={[{ id: 'compare', label: 'Compare examinations' }, { id: 'student', label: 'Student progress' }]} />
      {tab === 'compare' ? (
        <div className="space-y-4">
          <div className="flex flex-wrap gap-2"><Select aria-label="Class" className="!w-auto" value={f.classId} onChange={(e) => setF({ ...f, classId: e.target.value })}><option value="">All classes</option>{classes.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select><Select aria-label="Exam type" className="!w-auto" value={f.examTypeId} onChange={(e) => setF({ ...f, examTypeId: e.target.value })}><option value="">All exam types</option>{types.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select></div>
          <ChartCard title="Average and highest percentage" subtitle="In date order" names={['Average %', 'Highest %']} rows={rows} loading={cmp.isPending} height={320}><Lines rows={rows} names={['Average %', 'Highest %']} /></ChartCard>
          <Card className="p-4"><Table head={['Examination', 'Date', 'Students', 'Average %', 'Highest %']} rows={(cmp.data ?? []).map((c) => [`${c.code} ${c.name}`, fmtDate(c.date), c.students, c.averagePercent.toFixed(2), c.highestPercent.toFixed(2)])} /></Card>
        </div>
      ) : (
        <div className="space-y-4">
          <Card className="p-4"><Field label="Find a student" htmlFor="fs"><input id="fs" className="h-9 w-full max-w-md rounded-lg border border-line bg-surface px-3 text-sm" placeholder="Roll number or name" value={text} onChange={(e) => setText(e.target.value)} /></Field><div className="mt-2 flex flex-wrap gap-2">{found.data?.map((s) => <Button key={s.id} size="sm" variant={sid === s.id ? 'primary' : 'secondary'} onClick={() => setSid(s.id)}>{s.rollNumber} {s.fullName}</Button>)}</div></Card>
          {sid && <><ChartCard title="Progress" subtitle="Compared with everyone who sat the same exam" names={['Student %', 'Average %']} rows={pr} loading={prog.isPending} height={300}><Lines rows={pr} names={['Student %', 'Average %']} /></ChartCard><Card className="p-4"><Table head={['Examination', 'Date', 'Student %', 'Average %', 'Rank']} rows={(prog.data ?? []).map((p) => [`${p.examCode} ${p.examName}`, fmtDate(p.date), p.percentage.toFixed(2), p.classAverage.toFixed(2), p.rank])} /></Card></>}
        </div>
      )}
    </>
  );
}

/* ---------- student pages ---------- */
export function MyResults() {
  const [view, setView] = useState<string | null>(null);
  return (
    <>
      <PageHeader title="My results" subtitle="Only published results are shown" />
      <DataTable<Res> url="/results/mine" onRow={(r) => setView(r.id)} emptyTitle="No result is published yet" columns={[{ key: 'examName', header: 'Examination' }, { key: 'examDate', header: 'Date', render: (r) => fmtDate(r.examDate) }, { key: 'totalMarks', header: 'Marks', align: 'right', render: (r) => `${fmtNum(r.totalMarks)} / ${fmtNum(r.maxMarks)}` }, { key: 'percentage', header: '%', align: 'right', render: (r) => r.percentage.toFixed(2) }, { key: 'rank', header: 'Rank', align: 'right' }, { key: 'batchRank', header: 'Batch rank', align: 'right' }]} actions={(r) => <Button size="sm" icon={<Download className="size-3.5" />} onClick={() => download(`/results/${r.id}/scorecard`).catch((e) => toast.error(e.message))}>Scorecard</Button>} />
      <ResultDrawer id={view} onClose={() => setView(null)} />
    </>
  );
}
export function Profile() {
  const q = useQuery({ queryKey: ['profile'], queryFn: () => api.get<Record<string, string | null>>('/profile') });
  if (q.isError) return <ErrorBox error={q.error} />;
  if (!q.data) return <Loading />;
  const p = q.data;
  return <><PageHeader title="My profile" subtitle="Ask the school office to correct any mistake" /><Card className="max-w-2xl p-6"><Dl items={[['Name', p.fullName], ['Roll number', p.rollNumber], ['Admission number', p.admissionNumber], ['Academic year', p.academicYear], ['Class', p.class], ['Division', p.division], ['Batch', p.batch ?? '–'], ['Subject group', p.group], ['Medium', p.medium], ['Date of birth', fmtDate(p.dateOfBirth)], ['Guardian', p.guardianName ?? '–']]} /></Card></>;
}
