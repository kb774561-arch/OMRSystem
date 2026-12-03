import { useEffect, useRef, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { Eye, Pencil, Plus, Trash2 } from 'lucide-react';
import { toast } from 'sonner';
import { z } from 'zod';
import { api } from '../lib/api';
import { useSession } from '../lib/session';
import { fmtDate, fmtNum } from '../lib/format';
import { applyServerErrors, useOptions, type Row } from '../components/CrudPage';
import { DataTable } from '../components/DataTable';
import { Badge, Button, Card, Check, ConfirmDialog, ErrorBox, Field, Input, Loading, MultiCheck, PageHeader, Select, Textarea, type Ask } from '../components/ui';
import { LANGS } from './Masters';

export interface ExamRow { id: string; version: number; code: string; name: string; seriesName?: string; examTypeId: string; examTypeName: string; examTypeCode: string; classId: string; className: string; academicYearId: string; academicYearName: string; studentGroups: string; examDate: string; startTime?: string; durationMinutes: number; totalQuestions: number; totalMarks: number; numberOfSets: number; medium: string; status: string; selectedQuestions: number; isPrinted: boolean }
export interface ExamSubject { id: string; subjectId: string; subjectName: string; color: string; questionCount: number; positiveMarks: number; negativeMarks: number; unansweredMarks: number; chapterIds: string[]; selected: number }
export interface ExamDetail {
  exam: ExamRow; patternVersionId?: string; patternName?: string; paperCode?: string; shuffleQuestions: boolean; shuffleOptions: boolean; easyPercent: number; mediumPercent: number; hardPercent: number; multipleMarkPolicy: string; instructions?: string; omrTemplateVersionId?: string; omrTemplateName?: string; batchIds: string[]; batchNames: string[]; subjects: ExamSubject[];
  sets: { id: string; setCode: string; version: number; paperCode: string; isActive: boolean; contentHash: string; createdAt: string; printedAt?: string }[]; keys: { version: number; status: string; reason?: string; createdAt: string; approvedAt?: string; approvedByName?: string; sets: number }[];
  approvedAt?: string; approvedByName?: string; lockedAt?: string; printedAt?: string; eligibleStudents: number; sheetsGenerated: number; canEdit: boolean;
}
export const EXAM_STATUS = ['Draft', 'Submitted', 'Approved', 'Locked', 'Scanning', 'Evaluated', 'Verified', 'Published', 'Cancelled'];
export const useExam = (id?: string) => useQuery({ queryKey: ['exam', id], queryFn: () => api.get<ExamDetail>(`/exams/${id}`), enabled: !!id });

export function ExamList() {
  const { can } = useSession();
  const nav = useNavigate();
  const qc = useQueryClient();
  const [ask, setAsk] = useState<Ask | null>(null);
  const t = useOptions('/exam-types'), c = useOptions('/classes');
  return (
    <>
      <PageHeader title="Examinations" subtitle="Draft → Submitted → Approved → Locked → Scanning → Evaluated → Verified → Published" crumbs={[{ label: 'Examination' }]} actions={can('exams.create') && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => nav('/exams/new')}>New examination</Button>} />
      <DataTable<ExamRow> url="/exams" inUrl exportName="examinations" onRow={(r) => nav(`/exams/${r.id}`)} searchHint="Code, name or series"
        filters={[{ key: 'status', label: 'Status', options: EXAM_STATUS.map((s) => ({ value: s, label: s })) }, { key: 'examTypeId', label: 'Type', options: t.options }, { key: 'classId', label: 'Class', options: c.options }]}
        columns={[{ key: 'code', header: 'Code', filter: 'text', render: (r) => <span className="num font-medium whitespace-nowrap">{r.code}</span> }, { key: 'name', header: 'Name', filter: 'text' }, { key: 'examTypeName', header: 'Type' }, { key: 'className', header: 'Class' }, { key: 'studentGroups', header: 'Groups' }, { key: 'examDate', header: 'Date', filter: 'date', render: (r) => fmtDate(r.examDate) }, { key: 'totalQuestions', header: 'Questions', align: 'right', render: (r) => r.status === 'Draft' ? `${r.selectedQuestions} / ${r.totalQuestions}` : r.totalQuestions }, { key: 'totalMarks', header: 'Marks', align: 'right', render: (r) => fmtNum(r.totalMarks) }, { key: 'numberOfSets', header: 'Sets', align: 'right' }, { key: 'medium', header: 'Medium' }, { key: 'status', header: 'Status', render: (r) => <Badge value={r.status} /> }]}
        actions={(r) => <><Button size="sm" variant="ghost" aria-label="View" title="View" onClick={() => nav(`/exams/${r.id}`)}><Eye className="size-4" /></Button>{can('exams.create') && r.status === 'Draft' && <><Button size="sm" variant="ghost" aria-label="Edit" title="Edit" onClick={() => nav(`/exams/${r.id}/edit`)}><Pencil className="size-4" /></Button><Button size="sm" variant="ghost" aria-label="Delete" title="Delete" onClick={() => setAsk({ title: 'Delete this draft?', message: `${r.code} ${r.name}`, confirm: 'Delete', danger: true, run: async () => { await api.del(`/exams/${r.id}`); await qc.invalidateQueries(); } })}><Trash2 className="size-4" /></Button></>}</>} />
      <ConfirmDialog ask={ask} onClose={() => setAsk(null)} />
    </>
  );
}

const n = (min: number, max: number) => z.coerce.number({ error: 'Enter a number' }).min(min, `At least ${min}`).max(max, `At most ${max}`);
const schema = z.object({
  name: z.string().trim().min(1, 'Enter a name').max(200), seriesName: z.string().nullish(), examTypeId: z.string().min(1, 'Select an exam type'), patternVersionId: z.string().nullish(), paperCode: z.string().nullish(), academicYearId: z.string().min(1, 'Select an academic year'), classId: z.string().min(1, 'Select a class'),
  batchIds: z.array(z.string()), groups: z.array(z.string()).min(1, 'Choose at least one group'), examDate: z.string().min(1, 'Choose the date'), startTime: z.string().nullish(), durationMinutes: n(5, 600), medium: z.string(), numberOfSets: n(1, 26), shuffleQuestions: z.boolean(), shuffleOptions: z.boolean(), easyPercent: n(0, 100), mediumPercent: n(0, 100), hardPercent: n(0, 100),
  multipleMarkPolicy: z.string(), instructions: z.string().nullish(), omrTemplateVersionId: z.string().nullish(), subjects: z.array(z.object({ subjectId: z.string().min(1, 'Select a subject'), questionCount: n(1, 200), positiveMarks: n(0.01, 100), negativeMarks: n(0, 100), unansweredMarks: n(-100, 100), chapterIds: z.array(z.string()) })),
}).superRefine((v, c) => {
  if (v.easyPercent + v.mediumPercent + v.hardPercent !== 100) c.addIssue({ code: 'custom', path: ['easyPercent'], message: 'The three percentages must add up to 100' });
  if (!v.patternVersionId && v.subjects.length === 0) c.addIssue({ code: 'custom', path: ['subjects'], message: 'Add at least one subject' });
  if (v.patternVersionId && !v.paperCode) c.addIssue({ code: 'custom', path: ['paperCode'], message: 'Choose the paper' });
  if (new Set(v.subjects.map((s) => s.subjectId)).size !== v.subjects.length) c.addIssue({ code: 'custom', path: ['subjects'], message: 'Each subject can be added once' });
});
type Form = z.input<typeof schema>;
const BLANK: Form = { name: '', seriesName: '', examTypeId: '', patternVersionId: '', paperCode: '', academicYearId: '', classId: '', batchIds: [], groups: ['A', 'B', 'AB'], examDate: '', startTime: '09:00', durationMinutes: 60, medium: 'English', numberOfSets: 4, shuffleQuestions: true, shuffleOptions: true, easyPercent: 30, mediumPercent: 50, hardPercent: 20, multipleMarkPolicy: 'Negative', instructions: '', omrTemplateVersionId: '', subjects: [] };
interface PatternRow extends Row { name: string; examTypeId: string; sections: { paperCode: string; paperName: string; paperDurationMinutes: number; applicableGroups: string; subjectId: string; subjectName: string; questionCount: number; positiveMarks: number; negativeMarks: number; unansweredMarks: number }[] }
interface Tpl { versionId: string; name: string; questionCount: number; setCount: number; pageCount: number }

export function ExamEdit() {
  const { id } = useParams();
  const nav = useNavigate();
  const qc = useQueryClient();
  const ex = useExam(id);
  const types = useOptions('/exam-types'), years = useOptions('/academic-years'), classes = useOptions('/classes'), batches = useOptions('/batches'), subjects = useOptions('/subjects'), chapters = useOptions('/chapters', undefined, 'subjectName,standard,number'), patterns = useOptions('/exam-patterns');
  const tpls = useQuery({ queryKey: ['tpl-options'], queryFn: () => api.get<Tpl[]>('/omr-templates/options') });
  const f = useForm<Form, unknown, z.output<typeof schema>>({ resolver: zodResolver(schema), defaultValues: BLANK });
  const v = f.watch();
  const loaded = useRef(false);
  const ready = [types, years, classes, batches, subjects, chapters].every((o) => o.rows.length > 0) && patterns.rows.length >= 0 && !!tpls.data;
  useEffect(() => {
    if (loaded.current || !ready) return;
    if (id && !ex.data) return;
    loaded.current = true;
    if (!id) { f.reset({ ...BLANK, academicYearId: String(years.rows.find((y) => y.isCurrent)?.id ?? '') }); return; }
    const d = ex.data!, e = d.exam;
    f.reset({ ...BLANK, name: e.name, seriesName: e.seriesName ?? '', examTypeId: e.examTypeId, patternVersionId: d.patternVersionId ?? '', paperCode: d.paperCode ?? '', academicYearId: e.academicYearId, classId: e.classId, batchIds: d.batchIds, groups: e.studentGroups.split(','), examDate: e.examDate, startTime: e.startTime?.slice(0, 5) ?? '', durationMinutes: e.durationMinutes, medium: e.medium, numberOfSets: e.numberOfSets, shuffleQuestions: d.shuffleQuestions, shuffleOptions: d.shuffleOptions, easyPercent: d.easyPercent, mediumPercent: d.mediumPercent, hardPercent: d.hardPercent, multipleMarkPolicy: d.multipleMarkPolicy, instructions: d.instructions ?? '', omrTemplateVersionId: d.omrTemplateVersionId ?? '', subjects: d.subjects.map(({ subjectId, questionCount, positiveMarks, negativeMarks, unansweredMarks, chapterIds }) => ({ subjectId, questionCount, positiveMarks, negativeMarks, unansweredMarks, chapterIds })) });
  }, [id, ex.data, ready]); // eslint-disable-line
  const pats = (patterns.rows as PatternRow[]).filter((p) => p.examTypeId === v.examTypeId && (p.isActive || p.id === v.patternVersionId));
  const pat = pats.find((p) => p.id === v.patternVersionId);
  const papers = pat ? [...new Map(pat.sections.map((s) => [s.paperCode, s])).values()] : [];
  // Choosing a paper of a pattern fills the rules; they cannot be changed for this exam.
  const usePaper = (code: string) => {
    f.setValue('paperCode', code);
    const secs = pat?.sections.filter((s) => s.paperCode === code) ?? [];
    if (!secs.length) return;
    f.setValue('durationMinutes', secs[0].paperDurationMinutes); f.setValue('groups', secs[0].applicableGroups.split(','));
    f.setValue('subjects', secs.map((s) => ({ subjectId: s.subjectId, questionCount: s.questionCount, positiveMarks: s.positiveMarks, negativeMarks: s.negativeMarks, unansweredMarks: s.unansweredMarks, chapterIds: [] })));
  };
  const setSub = (i: number, p: Partial<Form['subjects'][number]>) => f.setValue('subjects', v.subjects.map((s, k) => k === i ? { ...s, ...p } : s), { shouldDirty: true });
  const total = v.subjects.reduce((a, s) => a + (Number(s.questionCount) || 0), 0), marks = v.subjects.reduce((a, s) => a + (Number(s.questionCount) || 0) * (Number(s.positiveMarks) || 0), 0);
  const save = f.handleSubmit(async ({ groups, ...x }) => {
    const body = { ...x, studentGroups: groups.join(','), patternVersionId: x.patternVersionId || null, paperCode: x.paperCode || null, omrTemplateVersionId: x.omrTemplateVersionId || null, startTime: x.startTime ? x.startTime + ':00' : null, seriesName: x.seriesName || null, instructions: x.instructions || null, version: ex.data?.exam.version };
    try { const r = id ? await api.put<ExamDetail>(`/exams/${id}`, body) : await api.post<ExamDetail>('/exams', body); toast.success('Examination saved as draft'); await qc.invalidateQueries(); nav(`/exams/${r.exam.id}?tab=designer`); }
    catch (e) { if (!applyServerErrors(e, (k, m) => f.setError(k as 'name', m), Object.keys(BLANK))) toast.error((e as Error).message); }
  });
  const E = f.formState.errors;
  if (id && ex.isError) return <ErrorBox error={ex.error} />;
  if (id && ex.data && !ex.data.canEdit) return <ErrorBox error={new Error(`This examination is ${ex.data.exam.status}, so it can no longer be edited.`)} />;
  if (!ready || (id && !ex.data)) return <Loading />;
  const std = classes.rows.find((c) => c.id === v.classId)?.standard;
  const locked = !!pat;
  return (
    <form onSubmit={save} noValidate>
      <PageHeader title={id ? 'Edit examination' : 'New examination'} crumbs={[{ label: 'Examinations', to: '/exams' }]} actions={<><Button onClick={() => nav(-1)}>Cancel</Button><Button type="submit" variant="primary" loading={f.formState.isSubmitting}>Save draft</Button></>} />
      <div className="grid gap-4 xl:grid-cols-3">
        <Card className="space-y-4 p-5 xl:col-span-2">
          <div className="grid grid-cols-2 gap-4">
            <Field label="Exam type" htmlFor="et" error={E.examTypeId?.message}><Select id="et" {...f.register('examTypeId', { onChange: () => { f.setValue('patternVersionId', ''); f.setValue('paperCode', ''); f.setValue('subjects', []); } })}><option value="">Choose…</option>{types.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select></Field>
            <Field label="Pattern" optional htmlFor="pt" hint={pats.length ? 'Leave empty for a custom test' : 'No pattern for this type: custom test'}><Select id="pt" {...f.register('patternVersionId', { onChange: () => { f.setValue('paperCode', ''); f.setValue('subjects', []); } })}><option value="">Custom test</option>{pats.map((p) => <option key={p.id} value={p.id}>{`${p.name} (version ${p.patternVersion})`}</option>)}</Select></Field>
            {pat && <Field label="Paper" htmlFor="pp" error={E.paperCode?.message}><Select id="pp" value={v.paperCode ?? ''} onChange={(e) => usePaper(e.target.value)}><option value="">Choose…</option>{papers.map((s) => <option key={s.paperCode} value={s.paperCode}>{`${s.paperCode} – ${s.paperName} (${s.paperDurationMinutes} min)`}</option>)}</Select></Field>}
            <Field label="Series" optional htmlFor="sr" hint="Papers with the same series name get one combined rank list"><Input id="sr" {...f.register('seriesName')} /></Field>
          </div>
          <Field label="Examination name" htmlFor="nm" error={E.name?.message}><Input id="nm" aria-invalid={!!E.name} {...f.register('name')} /></Field>
          <div className="grid grid-cols-3 gap-4">
            <Field label="Academic year" htmlFor="ay" error={E.academicYearId?.message}><Select id="ay" {...f.register('academicYearId')}><option value="">Choose…</option>{years.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select></Field>
            <Field label="Class" htmlFor="cl" error={E.classId?.message}><Select id="cl" {...f.register('classId', { onChange: () => f.setValue('batchIds', []) })}><option value="">Choose…</option>{classes.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select></Field>
            <Field label="Medium" htmlFor="md"><Select id="md" {...f.register('medium')}>{LANGS.map((x) => <option key={x.value}>{x.label}</option>)}</Select></Field>
            <Field label="Date" htmlFor="dt" error={E.examDate?.message}><Input id="dt" type="date" {...f.register('examDate')} /></Field>
            <Field label="Start time" optional htmlFor="st"><Input id="st" type="time" {...f.register('startTime')} /></Field>
            <Field label="Minutes" htmlFor="du" error={E.durationMinutes?.message}><Input id="du" type="number" disabled={locked} {...f.register('durationMinutes')} /></Field>
          </div>
          <Field label="Student groups" error={E.groups?.message}><MultiCheck label="Student groups" options={['A', 'B', 'AB'].map((g) => ({ id: g, label: `Group ${g}` }))} value={v.groups} onChange={(x) => f.setValue('groups', x)} /></Field>
          <Field label="Batches" optional hint="None chosen = all batches of the class"><MultiCheck label="Batches" options={batches.rows.filter((b) => b.classId === v.classId).map((b) => ({ id: b.id, label: String(b.name) }))} value={v.batchIds} onChange={(x) => f.setValue('batchIds', x)} /></Field>
          <div className="flex items-center justify-between border-t border-line pt-4"><p className="text-sm font-semibold">Subjects <span className="num ml-2 font-normal text-muted">{total} questions, {fmtNum(marks)} marks</span></p>{!locked && <Button size="sm" icon={<Plus className="size-3.5" />} onClick={() => f.setValue('subjects', [...v.subjects, { subjectId: '', questionCount: 20, positiveMarks: 1, negativeMarks: 0.25, unansweredMarks: 0, chapterIds: [] }])}>Add subject</Button>}</div>
          {E.subjects?.message && <p role="alert" className="text-xs font-medium text-accent dark:text-red-400">{E.subjects.message}</p>}
          {v.subjects.map((s, i) => {
            const e = E.subjects?.[i];
            return (
              <div key={i} className="space-y-3 rounded-lg border border-line p-3">
                <div className="grid grid-cols-5 gap-3">
                  <Field label="Subject" error={e?.subjectId?.message}><Select disabled={locked} value={s.subjectId} onChange={(x) => setSub(i, { subjectId: x.target.value, chapterIds: [] })} aria-label="Subject"><option value="">Choose…</option>{subjects.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select></Field>
                  {([['questionCount', 'Questions'], ['positiveMarks', 'Right'], ['negativeMarks', 'Wrong (minus)']] as const).map(([k, l]) => <Field key={k} label={l} error={e?.[k]?.message}><Input aria-label={l} type="number" step="any" disabled={locked} value={String(s[k] ?? '')} onChange={(x) => setSub(i, { [k]: x.target.value })} /></Field>)}
                  <div className="flex items-end gap-2"><Field label="Blank"><Input aria-label="Blank marks" type="number" step="any" disabled={locked} value={String(s.unansweredMarks ?? 0)} onChange={(x) => setSub(i, { unansweredMarks: x.target.value })} /></Field>{!locked && <Button variant="ghost" aria-label="Remove subject" onClick={() => f.setValue('subjects', v.subjects.filter((_, k) => k !== i))}><Trash2 className="size-4" /></Button>}</div>
                </div>
                <details><summary className="cursor-pointer text-xs text-link">Chapters: {s.chapterIds.length ? `${s.chapterIds.length} chosen` : 'all'}</summary><div className="mt-2"><MultiCheck label="Chapters" options={chapters.rows.filter((c) => c.subjectId === s.subjectId && (!std || Number(c.standard) <= Number(std))).map((c) => ({ id: c.id, label: `${c.standard}: ${c.name}` }))} value={s.chapterIds} onChange={(x) => setSub(i, { chapterIds: x })} /></div></details>
              </div>
            );
          })}
        </Card>
        <div className="space-y-4">
          <Card className="space-y-4 p-5">
            <p className="text-sm font-semibold">Paper sets</p>
            <Field label="Number of sets (A to Z)" htmlFor="ns" error={E.numberOfSets?.message}><Input id="ns" type="number" min={1} max={26} {...f.register('numberOfSets')} /></Field>
            <div className="flex flex-col gap-2"><Check label="Shuffle question order" {...f.register('shuffleQuestions')} /><Check label="Shuffle answer options" {...f.register('shuffleOptions')} /></div>
            <Field label="Two marks on one question" htmlFor="mm"><Select id="mm" {...f.register('multipleMarkPolicy')}><option value="Negative">Count as wrong (minus marks)</option><option value="Zero">No marks</option></Select></Field>
          </Card>
          <Card className="space-y-3 p-5">
            <p className="text-sm font-semibold">Difficulty for automatic selection</p>
            <div className="grid grid-cols-3 gap-3">{([['easyPercent', 'Easy %'], ['mediumPercent', 'Medium %'], ['hardPercent', 'Hard %']] as const).map(([k, l]) => <Field key={k} label={l} htmlFor={k}><Input id={k} type="number" {...f.register(k)} /></Field>)}</div>
            {E.easyPercent && <p role="alert" className="text-xs font-medium text-accent dark:text-red-400">{E.easyPercent.message}</p>}
          </Card>
          <Card className="space-y-4 p-5">
            <Field label="OMR template" optional htmlFor="om" error={E.omrTemplateVersionId?.message} hint="Can also be chosen later"><Select id="om" {...f.register('omrTemplateVersionId')}><option value="">Choose later</option>{tpls.data!.filter((t) => t.questionCount >= total && t.setCount >= Number(v.numberOfSets)).map((t) => <option key={t.versionId} value={t.versionId}>{`${t.name}, ${t.pageCount} page${t.pageCount > 1 ? 's' : ''}`}</option>)}</Select></Field>
            <Field label="Instructions on the paper" optional htmlFor="ins" hint="One per line. Empty = the school's standard text."><Textarea id="ins" rows={5} {...f.register('instructions')} /></Field>
          </Card>
        </div>
      </div>
    </form>
  );
}
