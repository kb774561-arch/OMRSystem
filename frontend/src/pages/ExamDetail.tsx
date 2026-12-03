import { useEffect, useMemo, useState, type ReactNode } from 'react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { ArrowDown, ArrowUp, CheckCircle2, Download, Eye, GripVertical, Pencil, Plus, Printer, Shuffle, ScanLine, ShieldCheck, Trash2, Trophy } from 'lucide-react';
import { toast } from 'sonner';
import { api, download, listQuery, preview, type Paged } from '../lib/api';
import { useSession } from '../lib/session';
import { cx, fmtDate, fmtNum, fmtTime } from '../lib/format';
import { useOptions } from '../components/CrudPage';
import { DataTable } from '../components/DataTable';
import { MathText } from '../components/MathText';
import { Badge, Button, Card, Check, ConfirmDialog, Dl, Drawer, Empty, ErrorBox, Field, FormDrawer, Input, Loading, MultiCheck, PageHeader, Select, Tabs, Textarea, type Ask } from '../components/ui';
import { useExam, type ExamDetail as Exam, type ExamSubject } from './Exams';

type Run = (f: () => Promise<unknown>, ok?: string) => Promise<void>;
const isLocked = (e: Exam) => !!e.lockedAt;

export default function ExamDetail() {
  const { id } = useParams();
  const { can } = useSession();
  const nav = useNavigate();
  const qc = useQueryClient();
  const q = useExam(id);
  const [params, setParams] = useSearchParams();
  const [ask, setAsk] = useState<Ask | null>(null);
  const tab = params.get('tab') ?? 'overview';
  const run: Run = async (f, ok) => { try { await f(); if (ok) toast.success(ok); await qc.invalidateQueries(); } catch (e) { toast.error((e as Error).message); } };
  if (q.isError) return <ErrorBox error={q.error} retry={() => q.refetch()} />;
  if (!q.data) return <Loading />;
  const e = q.data, x = e.exam, st = x.status;
  const confirm = (title: string, message: string, url: string, opts: Partial<Ask> = {}) => setAsk({ title, message, ...opts, run: async (reason) => { await api.post(url, { reason }); toast.success('Done'); await qc.invalidateQueries(); } });
  const actions: ReactNode[] = [];
  if (e.canEdit) actions.push(<Button key="ed" icon={<Pencil className="size-4" />} onClick={() => nav(`/exams/${id}/edit`)}>Edit</Button>);
  if (st === 'Draft' && can('exams.create')) actions.push(<Button key="sub" variant="primary" onClick={() => confirm('Submit this paper?', 'The Science Head will be asked to approve it.', `/exams/${id}/submit`, { confirm: 'Submit' })}>Submit for approval</Button>);
  if (can('exams.approve')) {
    if (st === 'Submitted' || st === 'Approved') actions.push(<Button key="re" onClick={() => confirm('Send back to draft?', 'The paper can then be edited again.', `/exams/${id}/reopen`, { reason: true, confirm: 'Send back' })}>Send back</Button>);
    if (st === 'Submitted') actions.push(<Button key="ap" variant="primary" icon={<CheckCircle2 className="size-4" />} onClick={() => confirm('Approve this paper?', `${x.totalQuestions} questions, ${fmtNum(x.totalMarks)} marks.`, `/exams/${id}/approve`, { confirm: 'Approve' })}>Approve paper</Button>);
    if (st === 'Approved') actions.push(<Button key="gen" variant="primary" icon={<ShieldCheck className="size-4" />} onClick={() => confirm('Lock the paper and make the sets?', `${x.numberOfSets} set(s) will be made. The questions are frozen and can no longer change.`, `/exams/${id}/sets`, { confirm: 'Lock and make sets' })}>Lock and make sets</Button>);
    if (['Draft', 'Submitted', 'Approved', 'Locked', 'Scanning'].includes(st)) actions.push(<Button key="cx" variant="ghost" onClick={() => confirm('Cancel this examination?', 'This cannot be undone.', `/exams/${id}/cancel`, { reason: true, danger: true, confirm: 'Cancel examination' })}>Cancel exam</Button>);
  }
  const tabs = [
    { id: 'overview', label: 'Overview', show: true }, { id: 'designer', label: 'Paper designer', show: can('exams.create', 'exams.approve') }, { id: 'sets', label: 'Sets & printing', show: isLocked(e) }, { id: 'keys', label: 'Answer keys', show: isLocked(e) && can('answerkeys.view') }, { id: 'omr', label: 'OMR sheets', show: isLocked(e) && can('omr.print', 'scan.view') },
  ].filter((t) => t.show);
  return (
    <>
      <PageHeader title={x.name} subtitle={`${x.code} · ${x.examTypeName} · ${x.className} · ${fmtDate(x.examDate)}`} crumbs={[{ label: 'Examinations', to: '/exams' }]} badge={<Badge value={st} />} actions={actions} />
      <Tabs value={tab} onChange={(t) => setParams(t === 'overview' ? {} : { tab: t }, { replace: true })} tabs={tabs} />
      {tab === 'overview' && <Overview e={e} />}
      {tab === 'designer' && <Designer e={e} run={run} />}
      {tab === 'sets' && isLocked(e) && <Sets e={e} run={run} ask={setAsk} />}
      {tab === 'keys' && isLocked(e) && <Keys e={e} ask={setAsk} />}
      {tab === 'omr' && isLocked(e) && <Sheets e={e} run={run} ask={setAsk} />}
      <ConfirmDialog ask={ask} onClose={() => setAsk(null)} />
    </>
  );
}

const STEPS = ['Draft', 'Submitted', 'Approved', 'Locked', 'Scanning', 'Evaluated', 'Verified', 'Published'];
function Overview({ e }: { e: Exam }) {
  const { can } = useSession();
  const at = STEPS.indexOf(e.exam.status);
  return (
    <div className="grid gap-4 xl:grid-cols-3">
      <Card className="p-5 xl:col-span-3"><ol className="flex flex-wrap items-center gap-y-3">{STEPS.map((s, i) => <li key={s} aria-current={i === at ? 'step' : undefined} className="flex items-center"><span className={cx('grid size-7 place-items-center rounded-full text-xs font-bold', i < at ? 'bg-emerald-600 text-white' : i === at ? 'bg-brand-600 text-white' : 'bg-soft text-muted')}>{i < at ? '✓' : i + 1}</span><span className={cx('mx-2 text-sm', i === at ? 'font-semibold' : 'text-muted')}>{s}</span>{i < STEPS.length - 1 && <span className="mr-2 h-px w-6 bg-line" />}</li>)}</ol></Card>
      <Card className="p-5 xl:col-span-2">
        <Dl items={[['Pattern', e.patternName ? `${e.patternName}, paper ${e.paperCode}` : 'Custom test'], ['Series', e.exam.seriesName ?? '–'], ['Groups', e.exam.studentGroups], ['Batches', e.batchNames.join(', ') || 'All'], ['Time', `${e.exam.startTime?.slice(0, 5) ?? '–'}, ${e.exam.durationMinutes} minutes`], ['Medium', e.exam.medium], ['Questions / marks', `${e.exam.totalQuestions} / ${fmtNum(e.exam.totalMarks)}`], ['Paper sets', `${e.exam.numberOfSets}`], ['Shuffling', [e.shuffleQuestions && 'questions', e.shuffleOptions && 'options'].filter(Boolean).join(' and ') || 'none'], ['Two marks on one question', e.multipleMarkPolicy === 'Negative' ? 'Counts as wrong' : 'No marks'], ['OMR template', e.omrTemplateName ?? 'Not chosen'], ['Eligible students', e.eligibleStudents], ['OMR sheets made', e.sheetsGenerated], ['Approved', e.approvedAt ? `${fmtTime(e.approvedAt)} by ${e.approvedByName ?? '–'}` : '–'], ['Locked', fmtTime(e.lockedAt)], ['Printed', fmtTime(e.printedAt)]]} />
      </Card>
      <div className="space-y-4">
        <Card className="p-5"><p className="mb-3 text-sm font-semibold">Subjects</p><ul className="space-y-3">{e.subjects.map((s) => <li key={s.id} className="text-sm"><div className="flex justify-between"><span className="font-medium">{s.subjectName}</span><span className="num">{s.selected} / {s.questionCount}</span></div><p className="text-xs text-muted">+{s.positiveMarks} right, −{s.negativeMarks} wrong, {s.unansweredMarks} blank</p></li>)}</ul></Card>
        {isLocked(e) && <Card className="space-y-2 p-5">{can('scan.view') && <Link to={`/scanning?examinationId=${e.exam.id}`} className="block"><Button className="w-full" icon={<ScanLine className="size-4" />}>Scanning</Button></Link>}{can('results.view') && <Link to={`/results/${e.exam.id}`} className="block"><Button className="w-full" icon={<Trophy className="size-4" />}>Results</Button></Link>}</Card>}
      </div>
    </div>
  );
}

/* ---------- paper designer ---------- */
interface DQ { questionId: string; questionNo: string; text: string; formula?: string; chapterName: string; difficulty: string; status: string }
function Designer({ e, run }: { e: Exam; run: Run }) {
  const id = e.exam.id, edit = e.canEdit;
  const q = useQuery({ queryKey: ['designer', id], queryFn: () => api.get<{ subject: ExamSubject; questions: DQ[] }[]>(`/exams/${id}/designer`) });
  const [pick, setPick] = useState<ExamSubject | null>(null);
  const [drag, setDrag] = useState<{ sec: string; i: number } | null>(null);
  const [warn, setWarn] = useState<string[]>([]);
  const [fill, setFill] = useState<{ section: ExamSubject | null } | null>(null);
  if (q.isError) return <ErrorBox error={q.error} />;
  if (!q.data) return <Loading />;
  const save = (sec: string, ids: string[]) => run(() => api.put(`/exams/${id}/section`, { examinationSubjectId: sec, questionIds: ids }));
  const moveTo = (sec: string, list: DQ[], from: number, to: number) => { if (to < 0 || to >= list.length || from === to) return; const a = [...list]; a.splice(to, 0, ...a.splice(from, 1)); void save(sec, a.map((x) => x.questionId)); };
  return (
    <div className="space-y-4">
      {edit ? <Card className="flex flex-wrap items-center gap-2 p-4"><p className="mr-auto text-sm text-muted">Choose questions by hand, or let the system take random approved questions.</p><Button variant="primary" icon={<Shuffle className="size-4" />} onClick={() => setFill({ section: null })}>Random fill (all subjects)</Button></Card>
        : <p className="rounded-lg bg-tint px-4 py-2 text-sm">{isLocked(e) ? 'This paper is locked. The questions below are the frozen copy.' : `This paper is ${e.exam.status.toLowerCase()}, so it cannot be changed.`}</p>}
      {warn.length > 0 && <ul className="list-disc rounded-lg bg-amber-100 py-2 pr-4 pl-8 text-sm text-amber-900">{warn.map((w) => <li key={w}>{w}</li>)}</ul>}
      {q.data.map(({ subject: s, questions: list }) => (
        <Card key={s.id}>
          <div className="flex flex-wrap items-center gap-3 border-b border-line px-5 py-3"><span className="size-3 rounded-full" style={{ background: s.color }} /><h2 className="text-sm font-semibold">{s.subjectName}</h2><Badge value={`${list.length} of ${s.questionCount}`} tone={list.length === s.questionCount ? 'good' : 'warn'} /><span className="text-xs text-muted">{['Easy', 'Medium', 'Hard'].map((d) => `${list.filter((x) => x.difficulty === d).length} ${d.toLowerCase()}`).join(', ')}</span>{edit && <Button size="sm" className="ml-auto" icon={<Shuffle className="size-3.5" />} onClick={() => setFill({ section: s })}>Random</Button>}{edit && list.length < s.questionCount && <Button size="sm" icon={<Plus className="size-3.5" />} onClick={() => setPick(s)}>Choose questions</Button>}</div>
          {list.length === 0 ? <Empty title="No questions yet" /> : (
            <ol className="scroll-thin max-h-[32rem] divide-y divide-line/60 overflow-y-auto">
              {list.map((x, i) => (
                <li key={x.questionId} draggable={edit} onDragStart={() => setDrag({ sec: s.id, i })} onDragOver={(ev) => { if (drag?.sec === s.id) ev.preventDefault(); }} onDrop={() => { if (drag?.sec === s.id) moveTo(s.id, list, drag.i, i); setDrag(null); }} className={cx('flex items-center gap-3 px-4 py-2 text-sm', drag?.sec === s.id && drag.i === i && 'opacity-40')}>
                  {edit && <GripVertical className="size-4 shrink-0 cursor-grab text-muted" aria-hidden />}<span className="num w-7 text-right text-muted">{i + 1}</span><MathText text={x.text} className="line-clamp-2 flex-1" /><span className="hidden w-40 truncate text-xs text-muted lg:block">{x.chapterName}</span><Badge value={x.difficulty} /><span className="num hidden w-24 text-xs text-muted md:block">{x.questionNo}</span>
                  {edit && <span className="flex"><Button size="sm" variant="ghost" aria-label={`Move question ${i + 1} up`} disabled={i === 0} onClick={() => moveTo(s.id, list, i, i - 1)}><ArrowUp className="size-3.5" /></Button><Button size="sm" variant="ghost" aria-label={`Move question ${i + 1} down`} disabled={i === list.length - 1} onClick={() => moveTo(s.id, list, i, i + 1)}><ArrowDown className="size-3.5" /></Button><Button size="sm" variant="ghost" aria-label={`Remove question ${i + 1}`} onClick={() => save(s.id, list.filter((y) => y !== x).map((y) => y.questionId))}><Trash2 className="size-3.5" /></Button></span>}
                </li>
              ))}
            </ol>
          )}
        </Card>
      ))}
      {fill && <RandomFill e={e} section={fill.section} onClose={() => setFill(null)} onDone={async (w) => { setFill(null); setWarn(w); await run(async () => {}, 'Questions filled'); }} />}
      {pick && <Picker exam={e} subject={pick} chosen={q.data.find((d) => d.subject.id === pick.id)!.questions.map((x) => x.questionId)} onClose={() => setPick(null)} onAdd={async (ids) => { await save(pick.id, ids); setPick(null); }} />}
    </div>
  );
}
interface Stock { sectionId: string; subjectName: string; need: number; selected: number; stock: { language: string; easy: number; medium: number; hard: number; total: number }[] }
/** Takes random approved questions. It shows beforehand whether the question bank has enough. */
function RandomFill({ e, section, onClose, onDone }: { e: Exam; section: ExamSubject | null; onClose: () => void; onDone: (w: string[]) => Promise<void> }) {
  const q = useQuery({ queryKey: ['stock', e.exam.id], queryFn: () => api.get<Stock[]>(`/exams/${e.exam.id}/fill-stock`), staleTime: 0 });
  const [v, setV] = useState({ medium: e.exam.medium, replace: false, easy: e.easyPercent, mid: e.mediumPercent, hard: e.hardPercent });
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const rows = (q.data ?? []).filter((r) => !section || r.sectionId === section.id);
  const free = (r: Stock) => r.stock.find((x) => x.language === v.medium)?.total ?? 0;
  const other = v.medium !== e.exam.medium, filled = rows.some((r) => r.selected > 0), replace = v.replace || (other && filled);
  const go = async () => {
    if (v.easy + v.mid + v.hard !== 100) { setError('The three percentages must add up to 100.'); return; }
    setBusy(true); setError('');
    try { const r = await api.post<{ warnings: string[] }>(`/exams/${e.exam.id}/random-fill`, { sectionId: section?.id ?? null, replace, medium: section ? null : v.medium, easyPercent: v.easy, mediumPercent: v.mid, hardPercent: v.hard }); await onDone(r.warnings); } catch (x) { setError((x as Error).message); setBusy(false); }
  };
  return (
    <FormDrawer open onClose={onClose} onSubmit={go} submitting={busy} submitLabel="Fill now" title={section ? `Random fill: ${section.subjectName}` : 'Random fill: all subjects'} subtitle="Only approved questions are used.">
      {!section && <Field label="Question language" htmlFor="rfl"><Select id="rfl" value={v.medium} onChange={(x) => setV({ ...v, medium: x.target.value })}>{['English', 'Gujarati', 'Hindi'].map((l) => <option key={l}>{l}</option>)}</Select></Field>}
      <Field label="What to do" htmlFor="rfr" hint={other && filled ? 'The language changes, so all questions are replaced.' : undefined}><Select id="rfr" value={replace ? '1' : '0'} disabled={other && filled} onChange={(x) => setV({ ...v, replace: x.target.value === '1' })}><option value="0">Fill only the empty places</option><option value="1">Take out all questions and choose again</option></Select></Field>
      <div className="grid grid-cols-3 gap-3">{([['easy', 'Easy %'], ['mid', 'Medium %'], ['hard', 'Hard %']] as const).map(([k, l]) => <Field key={k} label={l} htmlFor={'rf' + k}><Input id={'rf' + k} type="number" min={0} max={100} value={v[k]} onChange={(x) => setV({ ...v, [k]: Number(x.target.value) })} /></Field>)}</div>
      {!q.data ? <Loading /> : <table className="w-full text-sm"><thead className="bg-soft text-left text-xs text-muted"><tr>{['Subject', 'Needed', 'In paper', 'Approved in bank', ''].map((h) => <th key={h} className="px-3 py-2">{h}</th>)}</tr></thead><tbody>{rows.map((r) => <tr key={r.sectionId} className="border-t border-line"><td className="px-3 py-2 font-medium">{r.subjectName}</td><td className="num px-3">{r.need}</td><td className="num px-3">{r.selected}</td><td className="num px-3">{free(r)}</td><td className="px-3">{free(r) >= r.need ? <Badge value="Enough" tone="good" /> : <Badge value={`Short by ${r.need - free(r)}`} tone="warn" />}</td></tr>)}</tbody></table>}
      {rows.some((r) => free(r) < r.need) && <p className="rounded-lg bg-amber-100 p-3 text-sm text-amber-900 dark:bg-amber-950 dark:text-amber-200">The bank does not have enough approved {v.medium} questions. Choose another language, or ask the Science Head to approve waiting questions.</p>}
      {error && <p role="alert" className="text-sm font-medium text-accent dark:text-red-400">{error}</p>}
    </FormDrawer>
  );
}
function Picker({ exam, subject, chosen, onClose, onAdd }: { exam: Exam; subject: ExamSubject; chosen: string[]; onClose: () => void; onAdd: (ids: string[]) => Promise<void> }) {
  const chapters = useOptions(`/chapters?f_subjectId=${subject.subjectId}`, (c) => `${c.standard}: ${c.name}`, 'standard,number');
  const [s, setS] = useState({ page: 1, pageSize: 20, search: '', filters: {} as Record<string, string> });
  const [sel, setSel] = useState<string[]>([]);
  const query = listQuery(s);
  const q = useQuery({ queryKey: ['cand', subject.id, query], queryFn: () => api.get<Paged<DQ>>(`/exams/${exam.exam.id}/sections/${subject.id}/candidates?${query}`) });
  const room = subject.questionCount - chosen.length;
  return (
    <Drawer wide open onClose={onClose} title={`Choose ${subject.subjectName} questions`} subtitle={`${sel.length} chosen, ${room} place(s) free. Only available ${exam.exam.medium} questions are listed.`} footer={<><Button onClick={onClose}>Cancel</Button><Button variant="primary" disabled={!sel.length} onClick={() => onAdd([...chosen, ...sel])}>Add {sel.length} question(s)</Button></>}>
      <div className="mb-3 flex flex-wrap gap-2"><Input className="!w-60" placeholder="Search…" aria-label="Search questions" onChange={(e) => setS({ ...s, page: 1, search: e.target.value })} /><Select className="!w-auto max-w-64" aria-label="Chapter" onChange={(e) => setS({ ...s, page: 1, filters: { ...s.filters, chapterId: e.target.value } })}><option value="">All chapters</option>{chapters.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select><Select className="!w-auto" aria-label="Difficulty" onChange={(e) => setS({ ...s, page: 1, filters: { ...s.filters, difficulty: e.target.value } })}><option value="">All difficulties</option>{['Easy', 'Medium', 'Hard'].map((d) => <option key={d}>{d}</option>)}</Select></div>
      {!q.data ? <Loading /> : q.data.items.length === 0 ? <Empty title="No question found" /> : <ul className="divide-y divide-line/60">{q.data.items.map((x) => { const on = sel.includes(x.questionId); return <li key={x.questionId}><label className={cx('flex cursor-pointer items-center gap-3 px-2 py-2 text-sm hover:bg-soft', !on && sel.length >= room && 'opacity-50')}><input type="checkbox" className="size-4 accent-brand-600" checked={on} disabled={!on && sel.length >= room} onChange={() => setSel(on ? sel.filter((y) => y !== x.questionId) : [...sel, x.questionId])} /><MathText text={x.text} className="flex-1" /><span className="w-36 truncate text-xs text-muted">{x.chapterName}</span><Badge value={x.difficulty} /></label></li>; })}</ul>}
      {q.data && q.data.total > s.pageSize && <div className="mt-3 flex items-center justify-end gap-2 text-xs"><Button size="sm" disabled={s.page === 1} onClick={() => setS({ ...s, page: s.page - 1 })}>Previous</Button><span className="num">Page {s.page} of {Math.ceil(q.data.total / s.pageSize)}</span><Button size="sm" disabled={s.page * s.pageSize >= q.data.total} onClick={() => setS({ ...s, page: s.page + 1 })}>Next</Button></div>}
    </Drawer>
  );
}

/* ---------- sets and printing ---------- */
function Sets({ e, run, ask }: { e: Exam; run: Run; ask: (a: Ask) => void }) {
  const { can } = useSession();
  const id = e.exam.id;
  const [map, setMap] = useState<{ id: string; code: string } | null>(null);
  const [intact, setIntact] = useState<Record<string, boolean> | null>(null);
  const mq = useQuery({ queryKey: ['setq', map?.id], queryFn: () => api.get<{ position: number; questionNo: string; text: string; subjectName: string; mapping: string[] }[]>(`/exams/${id}/sets/${map!.id}/questions`), enabled: !!map });
  const pdf = (sid: string, kind: string) => preview(`/exams/${id}/sets/${sid}/pdf?kind=${kind}`).catch((x) => toast.error(x.message));
  const zip = (a: boolean) => download(`/exams/${id}/package?answers=${a}`).catch((x) => toast.error(x.message));
  return (
    <div className="space-y-4">
      <Card className="flex flex-wrap items-center gap-2 p-4">
        {can('papers.print', 'exams.create', 'exams.approve') && <Button icon={<Download className="size-4" />} onClick={() => zip(false)}>All papers (zip)</Button>}
        {can('answerkeys.view') && <Button icon={<Download className="size-4" />} onClick={() => zip(true)}>Papers, keys and solutions (zip)</Button>}
        {can('exams.approve') && <Button icon={<ShieldCheck className="size-4" />} onClick={() => run(async () => setIntact(await api.get(`/exams/${id}/sets/verify`)))}>Check that sets are unchanged</Button>}
        {can('papers.print') && !e.printedAt && <Button variant="primary" icon={<Printer className="size-4" />} onClick={() => ask({ title: 'Mark papers as printed?', message: 'After this, the sets can never be made again.', confirm: 'Mark as printed', run: async () => { await api.post(`/exams/${id}/printed`); await run(async () => {}, 'Marked as printed'); } })}>Mark as printed</Button>}
        {can('exams.approve') && e.exam.status === 'Locked' && !e.printedAt && <Button variant="ghost" className="ml-auto" onClick={() => ask({ title: 'Make the sets again?', message: 'New sets replace the current ones. The old sets stay in the history.', reason: true, danger: true, confirm: 'Make again', run: async (reason) => { await api.post(`/exams/${id}/sets`, { reason }); await run(async () => {}, 'New sets made'); } })}>Make sets again</Button>}
      </Card>
      <Card className="overflow-x-auto"><table className="w-full text-sm"><thead className="bg-soft text-left text-xs text-muted uppercase"><tr>{['Set', 'Paper code', 'Version', 'Made', 'Fingerprint', 'Printed', ''].map((h) => <th key={h} className="px-4 py-2.5">{h}</th>)}</tr></thead><tbody>
        {e.sets.map((s) => <tr key={s.id} className={cx('border-t border-line', !s.isActive && 'opacity-50')}><td className="px-4 py-2.5 text-lg font-bold">{s.setCode}</td><td className="num px-4">{s.paperCode}</td><td className="px-4">{s.version}{!s.isActive && ' (replaced)'}</td><td className="px-4">{fmtTime(s.createdAt)}</td><td className="px-4 font-mono text-xs" title={s.contentHash}>{s.contentHash.slice(0, 12)}… {s.isActive && intact && <Badge value={intact[s.setCode] ? 'Unchanged' : 'CHANGED'} tone={intact[s.setCode] ? 'good' : 'bad'} />}</td><td className="px-4">{fmtTime(s.printedAt)}</td><td className="px-4 text-right"><div className="inline-flex flex-wrap justify-end gap-1">{can('papers.print', 'exams.create', 'exams.approve') && <Button size="sm" icon={<Eye className="size-3.5" />} onClick={() => pdf(s.id, 'Question')}>Paper</Button>}{can('answerkeys.view') && <><Button size="sm" onClick={() => pdf(s.id, 'AnswerKey')}>Key</Button><Button size="sm" onClick={() => pdf(s.id, 'Solution')}>Solutions</Button><Button size="sm" variant="ghost" onClick={() => setMap({ id: s.id, code: s.setCode })}>Order</Button></>}</div></td></tr>)}
      </tbody></table></Card>
      <Drawer wide open={!!map} onClose={() => setMap(null)} title={`Set ${map?.code}: exact order`} subtitle="Printed option ← original option">{!mq.data ? <Loading /> : <table className="w-full text-sm"><thead className="text-left text-xs text-muted"><tr><th className="py-2">No.</th><th>Original ID</th><th>Question</th><th>Options</th></tr></thead><tbody>{mq.data.map((m) => <tr key={m.position} className="border-t border-line"><td className="num py-1.5">{m.position}</td><td className="num whitespace-nowrap">{m.questionNo}</td><td><MathText text={m.text} className="line-clamp-1" /></td><td className="font-mono text-xs whitespace-nowrap">{m.mapping.join('  ')}</td></tr>)}</tbody></table>}</Drawer>
    </div>
  );
}

/* ---------- answer keys ---------- */
interface KeyLine { position: number; questionId: string; questionNo: string; correctOptions: string; originalOptions: string; disposition: string; subjectName: string }
interface KeySet { paperSetId: string; setCode: string; version: number; status: string; lines: KeyLine[] }
function Keys({ e, ask }: { e: Exam; ask: (a: Ask) => void }) {
  const { can } = useSession();
  const qc = useQueryClient();
  const id = e.exam.id;
  const [ver, setVer] = useState(e.keys[0]?.version ?? 1);
  const [set, setSet] = useState('A');
  const [revise, setRevise] = useState(false);
  useEffect(() => { if (e.keys[0]) setVer(e.keys[0].version); }, [e.keys[0]?.version]); // eslint-disable-line
  const q = useQuery({ queryKey: ['keys', id, ver], queryFn: () => api.get<KeySet[]>(`/exams/${id}/keys?version=${ver}`) });
  const key = q.data?.find((k) => k.setCode === set) ?? q.data?.[0];
  const info = e.keys.find((k) => k.version === ver);
  const act = (title: string, url: string, opts: Partial<Ask>) => ask({ title, message: `Answer key version ${ver}`, ...opts, run: async (reason) => { await api.post(url, { reason }); toast.success('Done'); await qc.invalidateQueries(); } });
  if (q.isError) return <ErrorBox error={q.error} />;
  return (
    <div className="space-y-4">
      <Card className="flex flex-wrap items-center gap-3 p-4">
        <Select aria-label="Key version" className="!w-auto" value={ver} onChange={(x) => setVer(Number(x.target.value))}>{e.keys.map((k) => <option key={k.version} value={k.version}>{`Version ${k.version}`}</option>)}</Select>
        {info && <><Badge value={info.status} /><span className="text-xs text-muted">{info.reason}{info.approvedAt && ` · approved ${fmtTime(info.approvedAt)} by ${info.approvedByName ?? '–'}`}</span></>}
        <div className="ml-auto flex gap-2">
          {info?.status === 'PendingApproval' && can('answerkeys.approve') && <>{ver > 1 && <Button onClick={() => act('Reject this key?', `/exams/${id}/keys/${ver}/reject`, { reason: true, danger: true, confirm: 'Reject' })}>Reject</Button>}<Button variant="primary" onClick={() => act('Approve this key?', `/exams/${id}/keys/${ver}/approve`, { confirm: 'Approve key' })}>Approve key</Button></>}
          {can('answerkeys.revise') && <Button icon={<Pencil className="size-4" />} onClick={() => setRevise(true)}>Request a revision</Button>}
        </div>
      </Card>
      {!q.data ? <Loading /> : !key ? <Empty title="No key" /> : (
        <Card className="p-5">
          <div className="mb-4 flex flex-wrap gap-2">{q.data.map((k) => <button key={k.setCode} type="button" aria-pressed={k.setCode === key.setCode} onClick={() => setSet(k.setCode)} className={cx('rounded-lg px-4 py-1.5 text-sm font-semibold', k.setCode === key.setCode ? 'bg-brand-600 text-white' : 'bg-soft')}>Set {k.setCode}</button>)}</div>
          <div className="grid grid-cols-3 gap-1.5 sm:grid-cols-5 lg:grid-cols-8 xl:grid-cols-10">{key.lines.map((l) => <div key={l.position} title={`${l.questionNo} (original ${l.originalOptions})`} className={cx('flex items-center justify-between rounded-lg border px-2.5 py-1.5 text-sm', l.disposition !== 'Normal' || l.correctOptions.length > 1 ? 'border-amber-400 bg-amber-50 dark:bg-amber-950/40' : 'border-line')}><span className="num text-xs text-muted">{l.position}</span><b>{l.disposition === 'Normal' ? l.correctOptions.split('').join('/') : l.disposition}</b></div>)}</div>
        </Card>
      )}
      {revise && q.data && <Revise examId={id} lines={(q.data.find((k) => k.setCode === 'A') ?? q.data[0]).lines} onClose={() => setRevise(false)} onDone={async () => { setRevise(false); await qc.invalidateQueries(); }} />}
    </div>
  );
}
function Revise({ examId, lines, onClose, onDone }: { examId: string; lines: KeyLine[]; onClose: () => void; onDone: () => Promise<void> }) {
  const [reason, setReason] = useState('');
  const [rows, setRows] = useState<{ questionId: string; correctOptions: string; disposition: string }[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const add = (qid: string) => { const l = lines.find((x) => x.questionId === qid); if (l && !rows.some((r) => r.questionId === qid)) setRows([...rows, { questionId: qid, correctOptions: l.originalOptions, disposition: l.disposition }]); };
  const set = (i: number, p: Partial<(typeof rows)[number]>) => setRows(rows.map((r, k) => k === i ? { ...r, ...p } : r));
  const save = async () => {
    if (!reason.trim()) { setError('Explain why the key is changing.'); return; }
    if (!rows.length) { setError('Add at least one question.'); return; }
    if (rows.some((r) => r.disposition === 'Normal' && !r.correctOptions)) { setError('Choose at least one correct option for each question.'); return; }
    setBusy(true); setError('');
    try { await api.post(`/exams/${examId}/keys/revise`, { reason, changes: rows }); toast.success('Revision sent for approval'); await onDone(); } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  return (
    <FormDrawer open onClose={onClose} onSubmit={save} submitting={busy} submitLabel="Send for approval" title="Revise the answer key" subtitle="Use Set A numbers and the original option letters. The change is translated for every set.">
      <Field label="Reason" htmlFor="rr"><Textarea id="rr" value={reason} onChange={(e) => setReason(e.target.value)} /></Field>
      <Field label="Add a question" htmlFor="rq"><Select id="rq" value="" onChange={(e) => add(e.target.value)}><option value="">Choose a Set A question number…</option>{lines.map((l) => <option key={l.questionId} value={l.questionId}>{`${l.position} – ${l.questionNo} (key: ${l.originalOptions})`}</option>)}</Select></Field>
      {rows.map((r, i) => { const l = lines.find((x) => x.questionId === r.questionId)!; return (
        <div key={r.questionId} className="rounded-lg border border-line p-3">
          <div className="mb-2 flex items-center justify-between text-sm font-semibold"><span>Question {l.position} ({l.questionNo})</span><Button size="sm" variant="ghost" aria-label="Remove" onClick={() => setRows(rows.filter((x) => x !== r))}><Trash2 className="size-3.5" /></Button></div>
          <Select aria-label="What happens" value={r.disposition} onChange={(e) => set(i, { disposition: e.target.value })}><option value="Normal">Change the correct option(s)</option><option value="Bonus">Bonus: full marks to everyone</option><option value="Cancelled">Cancelled: no marks for anyone</option></Select>
          {r.disposition === 'Normal' && <div className="mt-2 flex gap-4">{['A', 'B', 'C', 'D'].map((o) => <Check key={o} label={o} checked={r.correctOptions.includes(o)} onChange={(e) => set(i, { correctOptions: e.target.checked ? [...r.correctOptions, o].sort().join('') : r.correctOptions.replace(o, '') })} />)}</div>}
        </div>); })}
      {error && <p role="alert" className="text-sm font-medium text-accent dark:text-red-400">{error}</p>}
    </FormDrawer>
  );
}

/* ---------- OMR sheets ---------- */
interface SheetRow { id: string; sheetNo: string; rollNumber?: string; studentName?: string; batchName?: string; divisionName?: string; setCode?: string; isPreprinted: boolean; status: string; printedAt?: string }
interface Tpl { versionId: string; name: string; questionCount: number; setCount: number }
function Sheets({ e, run, ask }: { e: Exam; run: Run; ask: (a: Ask) => void }) {
  const { can } = useSession();
  const id = e.exam.id;
  const [make, setMake] = useState(false);
  const [mode, setMode] = useState({ preprinted: true, assignSets: true, blankCount: 20, batchIds: [] as string[] });
  const [busy, setBusy] = useState(false);
  const batches = useOptions(`/batches?f_classId=${e.exam.classId}`);
  const tpls = useQuery({ queryKey: ['tpl-options'], queryFn: () => api.get<Tpl[]>('/omr-templates/options') });
  const usable = useMemo(() => (tpls.data ?? []).filter((t) => t.questionCount >= e.exam.totalQuestions && t.setCount >= e.exam.numberOfSets), [tpls.data, e]);
  const print = (qs: string) => preview(`/exams/${id}/sheets/pdf?${qs}`).then(() => run(async () => {})).catch((x) => toast.error(x.message));
  const create = async () => { setBusy(true); await run(async () => { const r = await api.post<{ created: number }>(`/exams/${id}/sheets`, mode); toast.success(`${r.created} sheets made`); setMake(false); }); setBusy(false); };
  return (
    <div className="space-y-4">
      <Card className="flex flex-wrap items-center gap-3 p-4">
        <span className="text-sm">Template:</span>
        {e.sheetsGenerated > 0 || !can('exams.create', 'exams.approve') ? <b className="text-sm">{e.omrTemplateName ?? 'Not chosen'}</b> : <Select aria-label="OMR template" className="!w-auto" value={e.omrTemplateVersionId ?? ''} onChange={(x) => x.target.value && run(() => api.put(`/exams/${id}/template?versionId=${x.target.value}`), 'Template saved')}><option value="">Choose…</option>{usable.map((t) => <option key={t.versionId} value={t.versionId}>{t.name}</option>)}</Select>}
        {can('omr.print') && <div className="ml-auto flex flex-wrap gap-2">
          <Button icon={<Plus className="size-4" />} disabled={!e.omrTemplateVersionId} onClick={() => setMake(true)}>Make sheets</Button>
          <Select aria-label="Print batch" className="!w-auto" value="" disabled={!e.sheetsGenerated} onChange={(x) => x.target.value && print(`batchId=${x.target.value}`)}><option value="">Print one batch…</option>{batches.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select>
          <Button variant="primary" icon={<Printer className="size-4" />} disabled={!e.sheetsGenerated} onClick={() => print('')}>Print all</Button>
        </div>}
      </Card>
      <p className="rounded-lg bg-amber-100 px-4 py-2 text-sm text-amber-900 dark:bg-amber-950 dark:text-amber-200">Print at 100% (actual size) on plain white A4 paper. Do not use “Fit to page”. After printing, the template layout can never change.</p>
      <DataTable<SheetRow> url={`/exams/${id}/sheets`} exportName="omr-sheets" searchHint="Sheet ID, roll number or name" filters={[{ key: 'status', label: 'Status', options: ['Generated', 'Printed', 'Scanned', 'Evaluated', 'Void'].map((s) => ({ value: s, label: s })) }, { key: 'isPreprinted', label: 'Kind', options: [{ value: 'true', label: 'Pre-printed' }, { value: 'false', label: 'Blank' }] }]}
        columns={[{ key: 'sheetNo', header: 'Sheet ID', filter: 'text', render: (r) => <span className="font-mono">{r.sheetNo}</span> }, { key: 'rollNumber', header: 'Roll no.', filter: 'text' }, { key: 'studentName', header: 'Student', filter: 'text' }, { key: 'divisionName', header: 'Division' }, { key: 'batchName', header: 'Batch' }, { key: 'setCode', header: 'Set' }, { key: 'isPreprinted', header: 'Kind', render: (r) => r.isPreprinted ? 'Pre-printed' : 'Blank' }, { key: 'status', header: 'Status', render: (r) => <Badge value={r.status} /> }, { key: 'printedAt', header: 'Printed', render: (r) => fmtTime(r.printedAt) }]}
        actions={(r) => can('omr.print') && r.status !== 'Void' && <><Button size="sm" variant="ghost" aria-label="Print" onClick={() => print(`sheetId=${r.id}`)}><Printer className="size-4" /></Button>{['Generated', 'Printed'].includes(r.status) && <Button size="sm" variant="ghost" aria-label="Void" onClick={() => ask({ title: 'Void this sheet?', message: `${r.sheetNo} will be refused by the scanner.`, reason: true, danger: true, confirm: 'Void', run: async (reason) => { await api.post(`/exams/${id}/sheets/${r.id}/void`, { reason }); await run(async () => {}, 'Sheet voided'); } })}><Trash2 className="size-4" /></Button>}</>} />
      <FormDrawer open={make} onClose={() => setMake(false)} title="Make OMR sheets" onSubmit={create} submitting={busy} submitLabel="Make sheets">
        <Field label="Kind" htmlFor="mk"><Select id="mk" value={mode.preprinted ? '1' : '0'} onChange={(x) => setMode({ ...mode, preprinted: x.target.value === '1' })}><option value="1">Pre-printed: one sheet for each student</option><option value="0">Blank: students fill their roll number</option></Select></Field>
        {mode.preprinted ? <><Check label="Give each student a paper set in turn (A, B, C, D, A …)" checked={mode.assignSets} onChange={(x) => setMode({ ...mode, assignSets: x.target.checked })} /><Field label="Batches" optional hint="None chosen = all eligible students. Students who already have a sheet are skipped."><MultiCheck label="Batches" options={batches.options.map((o) => ({ id: o.value, label: o.label }))} value={mode.batchIds} onChange={(batchIds) => setMode({ ...mode, batchIds })} /></Field></> : <Field label="How many" htmlFor="bc"><Input id="bc" type="number" min={1} max={1000} value={mode.blankCount} onChange={(x) => setMode({ ...mode, blankCount: Number(x.target.value) })} /></Field>}
      </FormDrawer>
    </div>
  );
}
