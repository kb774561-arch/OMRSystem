import { useEffect, useRef, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { ImagePlus, Pencil, Plus, Trash2, X } from 'lucide-react';
import { toast } from 'sonner';
import { z } from 'zod';
import { api } from '../lib/api';
import { useSession } from '../lib/session';
import { cx, fmtTime, words } from '../lib/format';
import { AuthImage } from '../components/AuthImage';
import { applyServerErrors, useOptions } from '../components/CrudPage';
import { DataTable } from '../components/DataTable';
import { MathText } from '../components/MathText';
import { Badge, Button, Card, ConfirmDialog, Dl, Drawer, ErrorBox, Field, Input, Loading, PageHeader, Select, Textarea, type Ask } from '../components/ui';
import { ImportButton, LANGS } from './Masters';

interface QRow { id: string; version: number; questionNo: string; subjectId: string; subjectName: string; chapterId: string; chapterName: string; standard: number; topicId?: string; topicName?: string; difficulty: string; language: string; text: string; formula?: string; marks: number; status: string; source?: string; hasImage: boolean; createdByName?: string; createdAt: string }
interface Detail { question: QRow; options: { label: string; text: string; hasImage: boolean }[]; correctOption?: string | null; explanation?: string | null; history: { from: string; to: string; remarks?: string; userName: string; at: string }[]; usedInExams: number; canEdit: boolean }

const NEXT: Record<string, { to: string; label: string; perm: string; reason?: boolean; danger?: boolean }[]> = {
  Draft: [{ to: 'Submitted', label: 'Submit for review', perm: 'questions.create' }],
  Rejected: [{ to: 'Submitted', label: 'Submit again', perm: 'questions.create' }],
  Submitted: [{ to: 'Reviewed', label: 'Mark reviewed', perm: 'questions.review' }, { to: 'Rejected', label: 'Reject', perm: 'questions.review', reason: true, danger: true }, { to: 'Draft', label: 'Back to draft', perm: 'questions.create' }],
  Reviewed: [{ to: 'Approved', label: 'Approve', perm: 'questions.approve' }, { to: 'Rejected', label: 'Reject', perm: 'questions.approve', reason: true, danger: true }],
  Approved: [{ to: 'Available', label: 'Release for exams', perm: 'questions.approve' }, { to: 'Rejected', label: 'Reject', perm: 'questions.approve', reason: true, danger: true }],
  Available: [{ to: 'Retired', label: 'Retire', perm: 'questions.approve', danger: true }, { to: 'Draft', label: 'Back to draft', perm: 'questions.approve' }],
  Retired: [{ to: 'Available', label: 'Use again', perm: 'questions.approve' }],
};

export function QuestionView({ d, id }: { d: Detail; id: string }) {
  return (
    <div className="space-y-3">
      <MathText text={d.question.text} className="block whitespace-pre-wrap" />
      {d.question.formula && <div className="text-center"><MathText text={d.question.formula.includes('$') ? d.question.formula : `$${d.question.formula}$`} /></div>}
      {d.question.hasImage && <AuthImage url={`/questions/${id}/image`} alt="Question figure" className="max-h-64 rounded-lg border border-line bg-white" />}
      <ul className="space-y-1.5">{d.options.map((o) => <li key={o.label} className={cx('flex gap-3 rounded-lg border px-3 py-2 text-sm', d.correctOption === o.label ? 'border-emerald-500 bg-emerald-50 dark:bg-emerald-950/50' : 'border-line')}><span className="font-semibold">{o.label}</span><div className="flex-1"><MathText text={o.text} />{o.hasImage && <AuthImage url={`/questions/${id}/image?option=${o.label}`} alt={`Option ${o.label} figure`} className="mt-1 max-h-32 rounded bg-white" />}</div>{d.correctOption === o.label && <span className="text-xs font-semibold text-emerald-700 dark:text-emerald-300">Correct</span>}</li>)}</ul>
      {d.explanation && <div className="rounded-lg bg-soft p-3 text-sm"><p className="mb-1 text-xs font-semibold text-muted">Explanation</p><MathText text={d.explanation} /></div>}
    </div>
  );
}

export function QuestionList() {
  const { can } = useSession();
  const nav = useNavigate();
  const qc = useQueryClient();
  const [sel, setSel] = useState<string[]>([]);
  const [open, setOpen] = useState<string | null>(null);
  const [ask, setAsk] = useState<Ask | null>(null);
  const subjects = useOptions('/subjects');
  const q = useQuery({ queryKey: ['question', open], queryFn: () => api.get<Detail>(`/questions/${open}`), enabled: !!open });
  const move = (ids: string[], n: { to: string; label: string; reason?: boolean; danger?: boolean }) => setAsk({ title: `${n.label}?`, message: `${ids.length} question${ids.length > 1 ? 's' : ''} will move to "${words(n.to)}".`, confirm: n.label, reason: n.reason, danger: n.danger, run: async (remarks) => { await api.post('/questions/status', { ids, to: n.to, remarks: remarks || null }); toast.success('Done'); setSel([]); await qc.invalidateQueries(); } });
  const bulk = Object.entries(NEXT).flatMap(([from, list]) => list.filter((x) => can(x.perm) && ['Submitted', 'Reviewed', 'Approved', 'Available'].includes(x.to) && from !== 'Retired' && from !== 'Rejected'));
  const uniq = bulk.filter((x, i) => bulk.findIndex((y) => y.to === x.to) === i);
  return (
    <>
      <PageHeader title="Question bank" subtitle="Draft → Submitted → Reviewed → Approved → Available" crumbs={[{ label: 'Examination' }]} actions={can('questions.create') && <><ImportButton url="/questions/import" template="/questions/import-template" label="questions" /><Button variant="primary" icon={<Plus className="size-4" />} onClick={() => nav('/questions/new')}>New question</Button></>} />
      <DataTable<QRow> url="/questions" inUrl exportName="question-bank" selectable selected={sel} onSelect={setSel} onRow={(r) => setOpen(r.id)} searchHint="Question ID, text or chapter"
        filters={[{ key: 'subjectId', label: 'Subject', options: subjects.options }, { key: 'status', label: 'Status', options: Object.keys(NEXT).map((s) => ({ value: s, label: s })) }, { key: 'difficulty', label: 'Difficulty', options: ['Easy', 'Medium', 'Hard'].map((s) => ({ value: s, label: s })) }, { key: 'language', label: 'Language', options: LANGS }]}
        toolbar={sel.length > 0 && uniq.map((n) => <Button key={n.to} size="sm" variant="primary" onClick={() => move(sel, n)}>{n.label} ({sel.length})</Button>)}
        columns={[
          { key: 'questionNo', header: 'ID', filter: 'text', render: (r) => <span className="num font-medium whitespace-nowrap">{r.questionNo}</span> }, { key: 'text', header: 'Question', sort: false, filter: 'text', render: (r) => <MathText text={r.text} className="line-clamp-2 block max-w-md min-w-72" /> }, { key: 'subjectName', header: 'Subject' }, { key: 'chapterName', header: 'Chapter', filter: 'text', render: (r) => <span className="block max-w-48">{r.chapterName}</span> },
          { key: 'standard', header: 'Std', align: 'right' }, { key: 'difficulty', header: 'Difficulty', render: (r) => <Badge value={r.difficulty} /> }, { key: 'language', header: 'Language' }, { key: 'status', header: 'Status', render: (r) => <Badge value={r.status} /> }, { key: 'createdByName', header: 'Created by', filter: 'text' },
        ]} />
      <Drawer open={!!open} onClose={() => setOpen(null)} title={q.data?.question.questionNo ?? 'Question'} subtitle={q.data && `${q.data.question.subjectName} · ${q.data.question.chapterName}`} wide
        footer={q.data && <>
          {q.data.canEdit && <><Button variant="ghost" icon={<Trash2 className="size-4" />} onClick={() => setAsk({ title: 'Delete this question?', message: q.data.question.questionNo, confirm: 'Delete', danger: true, run: async () => { await api.del(`/questions/${open}`); setOpen(null); await qc.invalidateQueries(); } })}>Delete</Button><Button icon={<Pencil className="size-4" />} onClick={() => nav(`/questions/${open}/edit`)}>Edit</Button></>}
          {(NEXT[q.data.question.status] ?? []).filter((n) => can(n.perm)).map((n) => <Button key={n.to} variant={n.danger ? 'danger' : 'primary'} onClick={() => move([open!], n)}>{n.label}</Button>)}
        </>}>
        {q.isError ? <ErrorBox error={q.error} /> : !q.data ? <Loading /> : (
          <div className="space-y-6">
            <Dl items={[['Status', <Badge value={q.data.question.status} />], ['Difficulty', <Badge value={q.data.question.difficulty} />], ['Language', q.data.question.language], ['Marks', q.data.question.marks], ['Topic', q.data.question.topicName], ['Source', q.data.question.source], ['Created by', q.data.question.createdByName], ['Used in exams', q.data.usedInExams]]} />
            <QuestionView d={q.data} id={open!} />
            <div><p className="mb-2 text-sm font-semibold">History</p>{q.data.history.length === 0 ? <p className="text-sm text-muted">No changes yet.</p> : <ol className="space-y-2 border-l-2 border-line pl-4 text-sm">{q.data.history.map((h, i) => <li key={i}><p>{words(h.from)} → <b>{words(h.to)}</b></p><p className="text-xs text-muted">{h.userName} · {fmtTime(h.at)}{h.remarks && ` · ${h.remarks}`}</p></li>)}</ol>}</div>
          </div>
        )}
      </Drawer>
      <ConfirmDialog ask={ask} onClose={() => setAsk(null)} />
    </>
  );
}

const opt = z.string().trim().min(1, 'Enter this option').max(1000);
const schema = z.object({
  subjectId: z.string().min(1, 'Select a subject'), chapterId: z.string().min(1, 'Select a chapter'), topicId: z.string().nullish(), difficulty: z.string(), language: z.string(), text: z.string().trim().min(1, 'Enter the question').max(4000).refine((t) => (t.match(/\$/g) ?? []).length % 2 === 0, 'A $ sign that marks a formula is not closed'),
  formula: z.string().nullish(), optionA: opt, optionB: opt, optionC: opt, optionD: opt, correctOption: z.string().regex(/^[A-D]$/, 'Choose the correct option'), explanation: z.string().nullish(), marks: z.coerce.number().min(0.01).max(100), source: z.string().nullish(),
}).refine((v) => new Set([v.optionA, v.optionB, v.optionC, v.optionD].map((x) => x.trim())).size === 4, { path: ['optionD'], message: 'The four options must all be different' });
type Form = z.infer<typeof schema>;
const EMPTY = { subjectId: '', chapterId: '', topicId: '', difficulty: 'Medium', language: 'English', text: '', formula: '', optionA: '', optionB: '', optionC: '', optionD: '', correctOption: '', explanation: '', marks: 1, source: '' };
const DRAFT = 'bmp.question-draft';
const HELP: [string, string][] = [['Fraction', '$\\frac{a}{b}$'], ['Power', '$x^{2}$'], ['Root', '$\\sqrt{x}$'], ['Integral', '$\\int_0^1 x\\,dx$'], ['Greek', '$\\alpha\\beta\\lambda$'], ['Chemistry', '$\\ce{H2SO4}$'], ['Reaction', '$\\ce{2H2 + O2 -> 2H2O}$'], ['Scientific', '$6.02\\times10^{23}$']];

export function QuestionEdit() {
  const { id } = useParams();
  const nav = useNavigate();
  const qc = useQueryClient();
  const subjects = useOptions('/subjects'), chapters = useOptions('/chapters', (c) => `${c.standard} – ${c.number}. ${c.name}`, 'subjectName,standard,number'), topics = useOptions('/topics');
  const q = useQuery({ queryKey: ['question', id], queryFn: () => api.get<Detail>(`/questions/${id}`), enabled: !!id });
  const f = useForm({ resolver: zodResolver(schema), defaultValues: EMPTY });
  const v = f.watch();
  const loaded = useRef(false);
  useEffect(() => {
    if (loaded.current) return;
    if (!id) { loaded.current = true; try { const d = JSON.parse(sessionStorage.getItem(DRAFT) ?? ''); f.reset({ ...EMPTY, ...d }); toast.info('Your unsaved draft was restored.'); } catch { /* no draft */ } return; }
    if (q.data && chapters.rows.length && subjects.rows.length) {
      loaded.current = true;
      const o = (l: string) => q.data.options.find((x) => x.label === l)?.text ?? '', x = q.data.question;
      f.reset({ subjectId: x.subjectId, chapterId: x.chapterId, topicId: x.topicId ?? '', difficulty: x.difficulty, language: x.language, text: x.text, formula: x.formula ?? '', optionA: o('A'), optionB: o('B'), optionC: o('C'), optionD: o('D'), correctOption: q.data.correctOption ?? '', explanation: q.data.explanation ?? '', marks: x.marks, source: x.source ?? '' });
    }
  }, [id, q.data, chapters.rows.length, subjects.rows.length]); // eslint-disable-line
  // A half-written new question survives a page reload.
  useEffect(() => { if (id || !f.formState.isDirty) return; const t = setTimeout(() => sessionStorage.setItem(DRAFT, JSON.stringify(v)), 600); return () => clearTimeout(t); }, [JSON.stringify(v)]); // eslint-disable-line
  const E = f.formState.errors;
  const save = (submit: boolean) => f.handleSubmit(async (x: Form) => {
    const body = { ...x, topicId: x.topicId || null, formula: x.formula || null, version: q.data?.question.version };
    try {
      const r = id ? await api.put<Detail>(`/questions/${id}`, body) : await api.post<Detail>('/questions', body);
      if (!id) sessionStorage.removeItem(DRAFT);
      if (submit) await api.post('/questions/status', { ids: [r.question.id], to: 'Submitted' });
      toast.success(submit ? 'Submitted for review' : 'Draft saved');
      await qc.invalidateQueries();
      if (submit) nav('/questions'); else if (!id) { loaded.current = false; nav(`/questions/${r.question.id}/edit`, { replace: true }); }
    } catch (e) { if (!applyServerErrors(e, (n, m) => f.setError(n as 'text', m), Object.keys(EMPTY))) toast.error((e as Error).message); }
  })();
  const insert = (s: string) => f.setValue('text', (v.text ? v.text + ' ' : '') + s, { shouldDirty: true });
  const picture = async (option: string | null, file?: File) => { if (!file) return; try { await api.upload(`/questions/${id}/image${option ? `?option=${option}` : ''}`, 'file', [file]); toast.success('Picture saved'); await qc.invalidateQueries(); } catch (e) { toast.error((e as Error).message); } };
  const noPicture = async (option: string | null) => { try { await api.del(`/questions/${id}/image${option ? `?option=${option}` : ''}`); await qc.invalidateQueries(); } catch (e) { toast.error((e as Error).message); } };
  if (id && q.isError) return <ErrorBox error={q.error} />;
  if (id && !q.data) return <Loading />;
  if (id && !q.data!.canEdit) return <ErrorBox error={new Error('This question can no longer be edited. Send it back to draft first.')} />;
  const PictureBox = ({ option, has }: { option: string | null; has: boolean }) => id ? <div className="mt-1 flex items-center gap-2">{has && <><AuthImage url={`/questions/${id}/image${option ? `?option=${option}` : ''}`} alt="Figure" className="max-h-20 rounded border border-line bg-white" /><Button size="sm" variant="ghost" aria-label="Remove picture" onClick={() => noPicture(option)}><X className="size-3.5" /></Button></>}<label className="inline-flex cursor-pointer items-center gap-1 text-xs text-link hover:underline has-focus-visible:underline"><ImagePlus className="size-3.5" />{has ? 'Change picture' : 'Add picture'}<input type="file" className="sr-only" accept="image/png,image/jpeg,image/webp" onChange={(e) => { void picture(option, e.target.files?.[0]); e.target.value = ''; }} /></label></div> : null;
  return (
    <>
      <PageHeader title={id ? `Edit ${q.data!.question.questionNo}` : 'New question'} crumbs={[{ label: 'Question bank', to: '/questions' }]} actions={<><Button onClick={() => nav('/questions')}>Cancel</Button><Button loading={f.formState.isSubmitting} onClick={() => save(false)}>Save draft</Button><Button variant="primary" loading={f.formState.isSubmitting} onClick={() => save(true)}>Save and submit</Button></>} />
      <div className="grid gap-4 xl:grid-cols-2">
        <Card className="space-y-4 p-5">
          <div className="grid grid-cols-2 gap-4">
            <Field label="Subject" htmlFor="s" error={E.subjectId?.message}><Select id="s" {...f.register('subjectId', { onChange: () => { f.setValue('chapterId', ''); f.setValue('topicId', ''); } })}><option value="">Choose…</option>{subjects.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select></Field>
            <Field label="Chapter" htmlFor="c" error={E.chapterId?.message}><Select id="c" {...f.register('chapterId', { onChange: () => f.setValue('topicId', '') })}><option value="">Choose…</option>{chapters.rows.filter((c) => c.subjectId === v.subjectId).map((c) => <option key={c.id} value={c.id}>{`${c.standard} – ${c.number}. ${c.name}`}</option>)}</Select></Field>
            <Field label="Topic" optional htmlFor="t"><Select id="t" {...f.register('topicId')}><option value="">None</option>{topics.rows.filter((c) => c.chapterId === v.chapterId).map((c) => <option key={c.id} value={c.id}>{String(c.name)}</option>)}</Select></Field>
            <Field label="Difficulty" htmlFor="d"><Select id="d" {...f.register('difficulty')}>{['Easy', 'Medium', 'Hard'].map((x) => <option key={x}>{x}</option>)}</Select></Field>
            <Field label="Language" htmlFor="l"><Select id="l" {...f.register('language')}>{LANGS.map((x) => <option key={x.value}>{x.label}</option>)}</Select></Field>
            <Field label="Marks" htmlFor="m" error={E.marks?.message}><Input id="m" type="number" step="any" {...f.register('marks')} /></Field>
          </div>
          <Field label="Question" htmlFor="q" error={E.text?.message} hint="Write formulas between $ signs. English, Gujarati and Hindi all work."><Textarea id="q" rows={4} aria-invalid={!!E.text} {...f.register('text')} /></Field>
          <div className="flex flex-wrap gap-1.5">{HELP.map(([l, s]) => <button key={l} type="button" onClick={() => insert(s)} title={s} className="rounded-md border border-line px-2 py-1 text-xs hover:bg-soft">{l}</button>)}</div>
          <PictureBox option={null} has={!!q.data?.question.hasImage} />
          <Field label="Formula on its own line" optional htmlFor="fo" hint="LaTeX without $ signs"><Input id="fo" {...f.register('formula')} /></Field>
          <div className="space-y-3" role="radiogroup" aria-label="Correct option">
            {(['A', 'B', 'C', 'D'] as const).map((l) => <Field key={l} label={`Option ${l}`} htmlFor={'o' + l} error={E[`option${l}`]?.message}><div className="flex items-center gap-2"><input type="radio" value={l} aria-label={`Option ${l} is correct`} className="size-4 accent-emerald-600" {...f.register('correctOption')} /><Input id={'o' + l} {...f.register(`option${l}`)} /></div><PictureBox option={l} has={!!q.data?.options.find((x) => x.label === l)?.hasImage} /></Field>)}
            {E.correctOption && <p role="alert" className="text-xs font-medium text-accent dark:text-red-400">{E.correctOption.message}</p>}
          </div>
          <Field label="Explanation" optional htmlFor="e"><Textarea id="e" {...f.register('explanation')} /></Field>
          <Field label="Source" optional htmlFor="so" hint="Where the question comes from"><Input id="so" {...f.register('source')} /></Field>
          {!id && <p className="text-xs text-muted">Save the draft once to add pictures.</p>}
        </Card>
        <Card className="h-fit p-5 xl:sticky xl:top-0">
          <p className="mb-3 text-xs font-semibold text-muted uppercase">Preview</p>
          <div className="space-y-3"><MathText text={v.text || 'The question appears here.'} className="block whitespace-pre-wrap" />{v.formula && <div className="text-center"><MathText text={`$${v.formula}$`} /></div>}<ul className="grid gap-2 sm:grid-cols-2">{(['A', 'B', 'C', 'D'] as const).map((l) => <li key={l} className={cx('rounded-lg border px-3 py-2 text-sm', v.correctOption === l ? 'border-emerald-500 bg-emerald-50 dark:bg-emerald-950/50' : 'border-line')}><b className="mr-2">{l}</b><MathText text={v[`option${l}`]} /></li>)}</ul>{v.explanation && <div className="rounded-lg bg-soft p-3 text-sm"><MathText text={v.explanation} /></div>}</div>
        </Card>
      </div>
    </>
  );
}
