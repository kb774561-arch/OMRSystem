import { useRef, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { useFieldArray, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { Camera, FileDown, Pencil, Plus, Trash2, Upload } from 'lucide-react';
import { toast } from 'sonner';
import { z } from 'zod';
import { api, download } from '../lib/api';
import { useSession } from '../lib/session';
import { fmtDate, fmtTime, words } from '../lib/format';
import { DataTable, type Column } from '../components/DataTable';
import { activeCol, activeFilter, applyServerErrors, CrudPage, useOptions, type Row } from '../components/CrudPage';
import { Badge, Button, Check, ConfirmDialog, Dl, Drawer, Field, FormDrawer, Input, PageHeader, Select, Textarea, type Ask } from '../components/ui';
import { AuthImage } from '../components/AuthImage';

const code = z.string().trim().min(1, 'Enter a code').max(40).regex(/^[A-Za-z0-9/_.-]+$/, 'Use letters, numbers, / _ . - only');
const name = z.string().trim().min(1, 'Enter a name').max(200);
const pick = (what: string) => z.string().min(1, `Select ${what}`);
const num = (min: number, max: number) => z.coerce.number({ error: 'Enter a number' }).min(min, `At least ${min}`).max(max, `At most ${max}`);
const any = (s: z.ZodTypeAny) => s as never;
const base = { code, name, isActive: z.boolean() };
const codeName = [{ name: 'code', label: 'Code', half: true }, { name: 'name', label: 'Name', half: true }] as const;
const active = { name: 'isActive', label: 'Active', type: 'check' } as const;
const nameCols: Column<Row>[] = [{ key: 'code', header: 'Code', filter: 'text', render: (r) => <span className="font-medium">{String(r.code)}</span> }, { key: 'name', header: 'Name', filter: 'text' }];
const manage = ['masters.manage'];
const STD = [{ value: '11', label: '11' }, { value: '12', label: '12' }];
const GROUPS = [{ value: 'A', label: 'Group A' }, { value: 'B', label: 'Group B' }, { value: 'AB', label: 'Group AB' }];
export const LANGS = ['English', 'Gujarati', 'Hindi'].map((l) => ({ value: l, label: l }));
const asFilter = (key: string, label: string, options: { value: string; label: string }[]) => ({ key, label, options });

export const AcademicYears = () => <CrudPage title="Academic years" singular="Academic year" url="/academic-years" exportName="academic-years" manage={manage} filters={[activeFilter]} defaults={{ code: '', name: '', startDate: '', endDate: '', isCurrent: false, isActive: true }}
  schema={any(z.object({ ...base, startDate: pick('a start date'), endDate: pick('an end date'), isCurrent: z.boolean() }).refine((v) => v.endDate > v.startDate, { path: ['endDate'], message: 'End date must be after the start date' }))}
  columns={[...nameCols, { key: 'startDate', header: 'Start', filter: 'date', render: (r) => fmtDate(r.startDate as string) }, { key: 'endDate', header: 'End', render: (r) => fmtDate(r.endDate as string) }, { key: 'isCurrent', header: 'Current', render: (r) => r.isCurrent ? <Badge value="Yes" /> : '–' }, activeCol]}
  fields={[...codeName, { name: 'startDate', label: 'Start date', type: 'date', half: true }, { name: 'endDate', label: 'End date', type: 'date', half: true }, { name: 'isCurrent', label: 'This is the current year', type: 'check' }, active]} />;

export const Classes = () => <CrudPage title="Classes" singular="Class" url="/classes" exportName="classes" manage={manage} filters={[asFilter('standard', 'Standard', STD), activeFilter]} defaults={{ code: '', name: '', standard: '11', stream: 'Science', isActive: true }} schema={any(z.object({ ...base, standard: num(11, 12), stream: name }))}
  columns={[...nameCols, { key: 'standard', header: 'Standard', align: 'right' }, { key: 'stream', header: 'Stream' }, { key: 'studentCount', header: 'Students', align: 'right' }, activeCol]} fields={[...codeName, { name: 'standard', label: 'Standard', type: 'select', options: STD, half: true }, { name: 'stream', label: 'Stream', half: true }, active]} fromRow={(r) => ({ standard: String(r.standard) })} />;

export const Divisions = () => { const c = useOptions('/classes'); return <CrudPage title="Divisions" singular="Division" url="/divisions" exportName="divisions" manage={manage} filters={[asFilter('classId', 'Class', c.options), activeFilter]} defaults={{ code: '', name: '', classId: '', isActive: true }} schema={any(z.object({ ...base, classId: pick('a class') }))} columns={[...nameCols, { key: 'className', header: 'Class', filter: 'text' }, activeCol]} fields={[...codeName, { name: 'classId', label: 'Class', type: 'select', options: c.options }, active]} />; };

export const Batches = () => {
  const c = useOptions('/classes'), y = useOptions('/academic-years');
  return <CrudPage title="Batches" singular="Batch" url="/batches" exportName="batches" manage={manage} filters={[asFilter('classId', 'Class', c.options), asFilter('group', 'Group', GROUPS), activeFilter]} defaults={{ code: '', name: '', classId: '', academicYearId: '', group: '', isActive: true }} schema={any(z.object({ ...base, classId: pick('a class'), academicYearId: pick('an academic year'), group: z.string().nullish() }))}
    columns={[...nameCols, { key: 'className', header: 'Class', filter: 'text' }, { key: 'academicYearName', header: 'Year' }, { key: 'group', header: 'Group' }, { key: 'studentCount', header: 'Students', align: 'right' }, activeCol]} fields={[...codeName, { name: 'classId', label: 'Class', type: 'select', options: c.options, half: true }, { name: 'academicYearId', label: 'Academic year', type: 'select', options: y.options, half: true }, { name: 'group', label: 'Subject group', type: 'select', options: GROUPS, optional: true }, active]} />;
};
export const Subjects = () => <CrudPage title="Subjects" singular="Subject" url="/subjects" exportName="subjects" manage={manage} filters={[activeFilter]} defaults={{ code: '', name: '', nameGu: '', nameHi: '', color: '#1769AA', displayOrder: 1, isActive: true }} schema={any(z.object({ ...base, nameGu: z.string().nullish(), nameHi: z.string().nullish(), color: z.string().regex(/^#[0-9A-Fa-f]{6}$/, 'Use a colour like #1769AA'), displayOrder: num(0, 99) }))}
  columns={[...nameCols, { key: 'nameGu', header: 'Gujarati' }, { key: 'nameHi', header: 'Hindi' }, { key: 'color', header: 'Colour', sort: false, render: (r) => <span className="inline-flex items-center gap-2"><span className="size-4 rounded" style={{ background: String(r.color) }} />{String(r.color)}</span> }, { key: 'chapterCount', header: 'Chapters', align: 'right' }, activeCol]}
  fields={[...codeName, { name: 'nameGu', label: 'Gujarati name', half: true, optional: true }, { name: 'nameHi', label: 'Hindi name', half: true, optional: true }, { name: 'color', label: 'Colour', type: 'color', half: true }, { name: 'displayOrder', label: 'Order', type: 'number', half: true }, active]} />;

export const Chapters = () => { const s = useOptions('/subjects'); return <CrudPage title="Chapters" singular="Chapter" url="/chapters" exportName="chapters" manage={manage} filters={[asFilter('subjectId', 'Subject', s.options), asFilter('standard', 'Standard', STD), activeFilter]} defaults={{ code: '', name: '', subjectId: '', standard: '11', number: 1, isActive: true }} schema={any(z.object({ ...base, subjectId: pick('a subject'), standard: num(11, 12), number: num(1, 99) }))}
  columns={[...nameCols, { key: 'subjectName', header: 'Subject', filter: 'text' }, { key: 'standard', header: 'Std', align: 'right' }, { key: 'number', header: 'No.', align: 'right' }, { key: 'questionCount', header: 'Questions', align: 'right' }, activeCol]} fields={[...codeName, { name: 'subjectId', label: 'Subject', type: 'select', options: s.options }, { name: 'standard', label: 'Standard', type: 'select', options: STD, half: true }, { name: 'number', label: 'Chapter number', type: 'number', half: true }, active]} fromRow={(r) => ({ standard: String(r.standard) })} />; };

export const Topics = () => { const c = useOptions('/chapters', (r) => `${r.subjectName} ${r.standard} – ${r.name}`, 'subjectName,standard,number'), s = useOptions('/subjects'); return <CrudPage title="Topics" singular="Topic" url="/topics" exportName="topics" manage={manage} filters={[asFilter('subjectId', 'Subject', s.options), activeFilter]} defaults={{ code: '', name: '', chapterId: '', isActive: true }} schema={any(z.object({ ...base, chapterId: pick('a chapter') }))}
  columns={[...nameCols, { key: 'chapterName', header: 'Chapter', filter: 'text' }, { key: 'subjectName', header: 'Subject' }, activeCol]} fields={[...codeName, { name: 'chapterId', label: 'Chapter', type: 'select', options: c.options }, active]} />; };

export const ExamTypes = () => <CrudPage title="Exam types" singular="Exam type" url="/exam-types" exportName="exam-types" manage={['patterns.manage']} filters={[activeFilter]} defaults={{ code: '', name: '', description: '', isActive: true }} schema={any(z.object({ ...base, description: z.string().nullish() }))} columns={[...nameCols, { key: 'description', header: 'Description' }, { key: 'patternCount', header: 'Patterns', align: 'right' }, activeCol]} fields={[...codeName, { name: 'description', label: 'Description', type: 'textarea', optional: true }, active]} />;

export const Teachers = () => { const s = useOptions('/subjects'); return <CrudPage title="Teachers" singular="Teacher" url="/teachers" crumbs={[{ label: 'People' }]} exportName="teachers" manage={['teachers.manage']} filters={[activeFilter]} defaults={{ code: '', name: '', designation: '', email: '', phone: '', subjectIds: [], isActive: true }} schema={any(z.object({ ...base, designation: z.string().nullish(), email: z.union([z.literal(''), z.email('Enter a valid email')]).nullish(), phone: z.string().nullish(), subjectIds: z.array(z.string()).min(1, 'Assign at least one subject') }))}
  columns={[...nameCols, { key: 'designation', header: 'Designation' }, { key: 'subjectNames', header: 'Subjects', sort: false, render: (r) => (r.subjectNames as string[]).join(', ') }, { key: 'email', header: 'Email' }, { key: 'phone', header: 'Phone' }, activeCol]}
  fields={[...codeName, { name: 'designation', label: 'Designation', half: true, optional: true }, { name: 'phone', label: 'Phone', half: true, optional: true }, { name: 'email', label: 'Email', optional: true }, { name: 'subjectIds', label: 'Subjects taught', type: 'multi', options: s.options }, active]} />; };

export const Scanners = () => <CrudPage title="Scanners" singular="Scanner" subtitle="A folder scanner saves files into storage\scan-inbox\<folder>. They are imported into that scanner's open batch." url="/scanners" crumbs={[{ label: 'Scanning' }]} exportName="scanners" manage={['scan.config']} filters={[activeFilter]} defaults={{ code: '', name: '', type: 'AdfScanner', watchFolder: '', dpi: 200, duplex: false, fillThreshold: 0.45, blankThreshold: 0.25, minConfidence: 0.6, isActive: true }}
  schema={any(z.object({ ...base, type: pick('a type'), watchFolder: z.string().regex(/^[A-Za-z0-9_-]*$/, 'Use letters, numbers, _ and -').nullish(), dpi: num(100, 600), duplex: z.boolean(), fillThreshold: num(0.1, 0.95), blankThreshold: num(0.05, 0.6), minConfidence: num(0, 1) }).refine((v) => v.fillThreshold > v.blankThreshold, { path: ['fillThreshold'], message: 'Must be above the blank threshold' }))}
  columns={[...nameCols, { key: 'type', header: 'Type', render: (r) => words(String(r.type)) }, { key: 'watchFolder', header: 'Folder' }, { key: 'dpi', header: 'DPI', align: 'right' }, { key: 'fillThreshold', header: 'Filled ≥', align: 'right' }, { key: 'blankThreshold', header: 'Blank ≤', align: 'right' }, { key: 'lastSeenAt', header: 'Last file', render: (r) => fmtTime(r.lastSeenAt as string) }, activeCol]}
  fields={[...codeName, { name: 'type', label: 'Type', type: 'select', options: ['AdfScanner', 'Flatbed', 'FolderWatch', 'Upload'].map((v) => ({ value: v, label: words(v) })), half: true }, { name: 'watchFolder', label: 'Folder name', half: true, hint: 'Inside scan-inbox', show: (v) => v.type !== 'Upload' }, { name: 'dpi', label: 'DPI', type: 'number', half: true }, { name: 'minConfidence', label: 'Minimum confidence (0–1)', type: 'number', half: true, hint: 'Lower readings go to review' }, { name: 'fillThreshold', label: 'Filled at or above', type: 'number', half: true, hint: 'Bubble darkness 0–1' }, { name: 'blankThreshold', label: 'Blank at or below', type: 'number', half: true, hint: 'In between is ambiguous' }, { name: 'duplex', label: 'Scans both sides', type: 'check' }, active]} />;

/* ---------- students ---------- */
interface ImportOut { total: number; imported: number; failed: number; errors: { row: number; field: string; message: string }[] }
/** Excel import. The server checks every row and saves nothing if one row is wrong. */
export function ImportButton({ url, template, label }: { url: string; template: string; label: string }) {
  const [open, setOpen] = useState(false);
  const [res, setRes] = useState<ImportOut | null>(null);
  const [busy, setBusy] = useState(false);
  const qc = useQueryClient();
  const send = async (f?: File) => {
    if (!f) return;
    setBusy(true); setRes(null);
    try { const r = await api.upload<ImportOut>(url, 'file', [f]); setRes(r); if (r.imported) { toast.success(`${r.imported} records imported`); await qc.invalidateQueries(); } } catch (e) { toast.error((e as Error).message); } finally { setBusy(false); }
  };
  return (
    <>
      <Button icon={<Upload className="size-4" />} onClick={() => { setRes(null); setOpen(true); }}>Import</Button>
      <Drawer open={open} onClose={() => setOpen(false)} title={`Import ${label}`} subtitle="Excel (.xlsx). If any row has an error, nothing is imported.">
        <ol className="space-y-5 text-sm">
          <li><p className="mb-2 font-medium">1. Download the template and fill it in.</p><Button icon={<FileDown className="size-4" />} onClick={() => download(template).catch((e) => toast.error(e.message))}>Download template</Button></li>
          <li><p className="mb-2 font-medium">2. Choose the filled file.</p><Input type="file" accept=".xlsx" aria-label="Excel file" disabled={busy} onChange={(e) => { void send(e.target.files?.[0]); e.target.value = ''; }} className="h-auto py-1.5" />{busy && <p className="mt-2 text-muted">Checking…</p>}</li>
          {res && <li><p role="status" className="mb-2 font-medium">{res.imported ? `${res.imported} of ${res.total} rows were imported.` : `Nothing was imported. ${res.failed} of ${res.total} rows have errors.`}</p>{res.errors.length > 0 && <div className="scroll-thin max-h-96 overflow-auto rounded-lg border border-line"><table className="w-full text-xs"><thead className="bg-soft text-left"><tr><th className="px-3 py-2">Row</th><th>Field</th><th>Problem</th></tr></thead><tbody>{res.errors.slice(0, 300).map((e, i) => <tr key={i} className="border-t border-line"><td className="num px-3 py-1.5">{e.row}</td><td>{e.field}</td><td>{e.message}</td></tr>)}</tbody></table></div>}</li>}
        </ol>
      </Drawer>
    </>
  );
}
export function Students() {
  const { can } = useSession();
  const qc = useQueryClient();
  const c = useOptions('/classes'), d = useOptions('/divisions'), b = useOptions('/batches'), y = useOptions('/academic-years');
  const file = useRef<HTMLInputElement>(null);
  const [photoFor, setPhotoFor] = useState<string>();
  const inClass = (rows: Row[], cls: unknown) => rows.filter((r) => r.classId === cls).map((r) => ({ value: r.id, label: String(r.name) }));
  return (
    <>
      <CrudPage title="Students" singular="Student" url="/students" crumbs={[{ label: 'People' }]} exportName="students" manage={['students.manage']} searchHint="Roll number, admission number or name" toolbar={can('students.manage') && <ImportButton url="/students/import" template="/students/import-template" label="students" />}
        filters={[asFilter('classId', 'Class', c.options), asFilter('divisionId', 'Division', d.options), asFilter('group', 'Group', GROUPS), activeFilter]} defaults={{ rollNumber: '', admissionNumber: '', fullName: '', gender: '', dateOfBirth: '', academicYearId: '', classId: '', divisionId: '', batchId: '', group: 'A', medium: 'English', guardianName: '', guardianPhone: '', isActive: true }}
        schema={any(z.object({ rollNumber: z.string().regex(/^[0-9]{1,10}$/, 'Use 1 to 10 digits'), admissionNumber: z.string().trim().min(1, 'Enter the admission number'), fullName: z.string().trim().min(1, 'Enter the name'), gender: z.string().nullish(), dateOfBirth: z.string().nullish(), academicYearId: pick('an academic year'), classId: pick('a class'), divisionId: pick('a division'), batchId: z.string().nullish(), group: pick('a group'), medium: pick('a medium'), guardianName: z.string().nullish(), guardianPhone: z.union([z.literal(''), z.string().regex(/^[0-9+ -]{7,15}$/, 'Enter a valid phone number')]).nullish(), isActive: z.boolean() }))}
        columns={[{ key: 'rollNumber', header: 'Roll no.', filter: 'text', render: (r) => <span className="num font-semibold">{String(r.rollNumber)}</span> }, { key: 'fullName', header: 'Name', filter: 'text' }, { key: 'className', header: 'Class' }, { key: 'divisionName', header: 'Division' }, { key: 'batchName', header: 'Batch', filter: 'text' }, { key: 'group', header: 'Group' }, { key: 'medium', header: 'Medium' }, activeCol]}
        fields={[{ name: 'rollNumber', label: 'Roll number', half: true, hint: 'Digits only: it is bubbled on the OMR sheet' }, { name: 'admissionNumber', label: 'Admission number', half: true }, { name: 'fullName', label: 'Full name' }, { name: 'academicYearId', label: 'Academic year', type: 'select', options: y.options, half: true }, { name: 'classId', label: 'Class', type: 'select', options: c.options, half: true }, { name: 'divisionId', label: 'Division', type: 'select', optionsFor: (v) => inClass(d.rows, v.classId), half: true }, { name: 'batchId', label: 'Batch', type: 'select', optionsFor: (v) => inClass(b.rows, v.classId), half: true, optional: true }, { name: 'group', label: 'Subject group', type: 'select', options: GROUPS, half: true }, { name: 'medium', label: 'Medium', type: 'select', options: LANGS, half: true }, { name: 'gender', label: 'Gender', type: 'select', options: ['Male', 'Female', 'Other'].map((g) => ({ value: g, label: g })), half: true, optional: true }, { name: 'dateOfBirth', label: 'Date of birth', type: 'date', half: true, optional: true }, { name: 'guardianName', label: 'Guardian', half: true, optional: true }, { name: 'guardianPhone', label: 'Guardian phone', half: true, optional: true }, active]}
        details={(r) => [['Roll number', String(r.rollNumber)], ['Admission number', String(r.admissionNumber)], ['Class', `${r.className} / ${r.divisionName}`], ['Batch', String(r.batchName ?? '–')], ['Group', String(r.group)], ['Medium', String(r.medium)], ['Academic year', String(r.academicYearName)], ['Date of birth', fmtDate(r.dateOfBirth as string)], ['Guardian', String(r.guardianName ?? '–')], ['Guardian phone', String(r.guardianPhone ?? '–')]]}
        detailExtra={(r) => <div className="mt-6 flex items-center gap-4 border-t border-line pt-4">{r.hasPhoto ? <AuthImage url={`/students/${r.id}/photo`} alt="Student" className="size-24 rounded-lg object-cover" /> : <div className="grid size-24 place-items-center rounded-lg bg-soft text-muted"><Camera className="size-6" /></div>}{can('students.manage') && <Button size="sm" onClick={() => { setPhotoFor(r.id); file.current?.click(); }}>{r.hasPhoto ? 'Change photo' : 'Add photo'}</Button>}</div>} />
      <input ref={file} type="file" hidden accept="image/png,image/jpeg,image/webp" onChange={async (e) => { const f = e.target.files?.[0]; e.target.value = ''; if (!f || !photoFor) return; try { await api.upload(`/students/${photoFor}/photo`, 'file', [f]); toast.success('Photo saved'); await qc.invalidateQueries(); } catch (x) { toast.error((x as Error).message); } }} />
    </>
  );
}

/* ---------- exam patterns ---------- */
interface Section { paperCode: string; paperName: string; paperDurationMinutes: number; applicableGroups: string; subjectId: string; subjectName?: string; questionCount: number; positiveMarks: number; negativeMarks: number; unansweredMarks: number }
interface Pattern extends Row { name: string; examTypeId: string; examTypeName: string; year: number; patternVersion: number; isActive: boolean; inUse: boolean; notes?: string; totalQuestions: number; sections: Section[] }
const patternSchema = z.object({
  examTypeId: pick('an exam type'), name, year: num(2020, 2100), isActive: z.boolean(), notes: z.string().nullish(),
  sections: z.array(z.object({ paperCode: z.string().trim().min(1, 'Required').max(10), paperName: z.string().trim().min(1, 'Required'), paperDurationMinutes: num(5, 600), applicableGroups: z.string().min(1, 'Required'), subjectId: pick('a subject'), questionCount: num(1, 200), positiveMarks: num(0.01, 100), negativeMarks: num(0, 100), unansweredMarks: num(-100, 100) })).min(1, 'Add at least one section'),
});
export function Patterns() {
  const { can } = useSession();
  const qc = useQueryClient();
  const t = useOptions('/exam-types'), s = useOptions('/subjects');
  const [view, setView] = useState<Pattern | null>(null);
  const [edit, setEdit] = useState<Pattern | 'new' | null>(null);
  const [ask, setAsk] = useState<Ask | null>(null);
  const [busy, setBusy] = useState(false);
  const f = useForm({ resolver: zodResolver(patternSchema) });
  const arr = useFieldArray({ control: f.control, name: 'sections' });
  const blank = { paperCode: 'P1', paperName: 'Paper 1', paperDurationMinutes: 60, applicableGroups: 'A,B,AB', subjectId: '', questionCount: 40, positiveMarks: 1, negativeMarks: 0.25, unansweredMarks: 0 };
  const open = (p: Pattern | 'new') => { setView(null); f.reset(p === 'new' ? { examTypeId: '', name: '', year: new Date().getFullYear() + 1, isActive: true, notes: '', sections: [blank] } : p); setEdit(p); };
  const save = f.handleSubmit(async (v) => {
    setBusy(true);
    try { if (edit === 'new') await api.post('/exam-patterns', v); else await api.put(`/exam-patterns/${(edit as Pattern).id}`, { ...v, version: (edit as Pattern).version }); toast.success('Pattern saved'); setEdit(null); await qc.invalidateQueries(); }
    catch (e) { if (!applyServerErrors(e, (n, m) => f.setError(n as 'name', m), ['examTypeId', 'name', 'year'])) toast.error((e as Error).message); } finally { setBusy(false); }
  });
  const E = f.formState.errors;
  const write = can('patterns.manage');
  return (
    <>
      <PageHeader title="Exam patterns" subtitle="Rules of each exam and year. Editing a used pattern saves a new version; old exams keep theirs." crumbs={[{ label: 'Masters' }]} actions={write && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => open('new')}>Add pattern</Button>} />
      <DataTable<Pattern> url="/exam-patterns" inUrl exportName="exam-patterns" onRow={setView} filters={[asFilter('examTypeId', 'Type', t.options), activeFilter]}
        columns={[{ key: 'name', header: 'Name', filter: 'text', render: (r) => <span className="font-medium">{r.name}</span> }, { key: 'examTypeName', header: 'Type' }, { key: 'year', header: 'Year', align: 'right' }, { key: 'patternVersion', header: 'Version', align: 'right' }, { key: 'totalQuestions', header: 'Questions', align: 'right' }, { key: 'inUse', header: 'In use', render: (r) => r.inUse ? <Badge value="Yes" /> : '–' }, activeCol as unknown as Column<Pattern>]}
        actions={(r) => write && <><Button size="sm" variant="ghost" aria-label="Edit" onClick={() => open(r)}><Pencil className="size-4" /></Button>{!r.inUse && <Button size="sm" variant="ghost" aria-label="Delete" onClick={() => setAsk({ title: 'Delete this pattern?', message: r.name, danger: true, confirm: 'Delete', run: async () => { await api.del(`/exam-patterns/${r.id}`); await qc.invalidateQueries(); } })}><Trash2 className="size-4" /></Button>}</>} />
      <Drawer open={!!view} onClose={() => setView(null)} title={view?.name ?? ''} subtitle={`${view?.examTypeName} ${view?.year}, version ${view?.patternVersion}`} wide>
        {view && <><Dl items={[['Questions', view.totalQuestions], ['In use', view.inUse ? 'Yes' : 'No'], ['Notes', view.notes ?? '–']]} /><table className="mt-5 w-full text-sm"><thead className="bg-soft text-left text-xs"><tr>{['Paper', 'Subject', 'Groups', 'Minutes', 'Questions', 'Right', 'Wrong', 'Blank'].map((h) => <th key={h} className="px-2 py-2">{h}</th>)}</tr></thead><tbody>{view.sections.map((x, i) => <tr key={i} className="border-b border-line"><td className="px-2 py-2">{x.paperCode} – {x.paperName}</td><td>{x.subjectName}</td><td>{x.applicableGroups}</td><td className="num">{x.paperDurationMinutes}</td><td className="num">{x.questionCount}</td><td className="num">+{x.positiveMarks}</td><td className="num">−{x.negativeMarks}</td><td className="num">{x.unansweredMarks}</td></tr>)}</tbody></table></>}
      </Drawer>
      <FormDrawer wide open={!!edit} onClose={() => setEdit(null)} title={edit === 'new' ? 'Add pattern' : 'Edit pattern'} subtitle={edit !== 'new' && edit?.inUse ? 'This pattern is in use. Saving makes a new version.' : undefined} onSubmit={save} submitting={busy}>
        <div className="grid grid-cols-3 gap-4"><Field label="Exam type" error={E.examTypeId?.message}><Select {...f.register('examTypeId')}><option value="">Choose…</option>{t.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select></Field><Field label="Name" error={E.name?.message}><Input {...f.register('name')} /></Field><Field label="Year" error={E.year?.message}><Input type="number" {...f.register('year')} /></Field></div>
        <Field label="Notes" optional><Textarea {...f.register('notes')} /></Field><Check label="Active" {...f.register('isActive')} />
        <div className="flex items-center justify-between"><p className="text-sm font-semibold">Subject sections</p><Button size="sm" icon={<Plus className="size-3.5" />} onClick={() => arr.append(blank)}>Add section</Button></div>
        <p className="text-xs text-muted">Sections with the same paper code are printed as one paper. Write negative marks as a positive number.</p>
        {E.sections?.message && <p className="text-xs text-accent">{E.sections.message}</p>}
        {arr.fields.map((x, i) => { const e = E.sections?.[i]; return (
          <div key={x.id} className="grid grid-cols-4 gap-3 rounded-lg border border-line p-3">
            <Field label="Paper code" error={e?.paperCode?.message}><Input {...f.register(`sections.${i}.paperCode`)} /></Field><Field label="Paper name" error={e?.paperName?.message}><Input {...f.register(`sections.${i}.paperName`)} /></Field>
            <Field label="Subject" error={e?.subjectId?.message}><Select {...f.register(`sections.${i}.subjectId`)}><option value="">Choose…</option>{s.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select></Field><Field label="Groups" error={e?.applicableGroups?.message}><Input placeholder="A,B,AB" {...f.register(`sections.${i}.applicableGroups`)} /></Field>
            <Field label="Paper minutes" error={e?.paperDurationMinutes?.message}><Input type="number" {...f.register(`sections.${i}.paperDurationMinutes`)} /></Field><Field label="Questions" error={e?.questionCount?.message}><Input type="number" {...f.register(`sections.${i}.questionCount`)} /></Field><Field label="Right marks" error={e?.positiveMarks?.message}><Input type="number" step="any" {...f.register(`sections.${i}.positiveMarks`)} /></Field>
            <div className="flex items-end gap-2"><Field label="Wrong (minus)" error={e?.negativeMarks?.message}><Input type="number" step="any" {...f.register(`sections.${i}.negativeMarks`)} /></Field><input type="hidden" {...f.register(`sections.${i}.unansweredMarks`)} /><Button variant="ghost" aria-label="Remove section" onClick={() => arr.remove(i)}><Trash2 className="size-4" /></Button></div>
          </div>); })}
      </FormDrawer>
      <ConfirmDialog ask={ask} onClose={() => setAsk(null)} />
    </>
  );
}
