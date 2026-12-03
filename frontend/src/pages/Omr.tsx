import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { Eye, Pencil, Plus, Printer, Trash2 } from 'lucide-react';
import { toast } from 'sonner';
import { z } from 'zod';
import { api, preview } from '../lib/api';
import { useSession } from '../lib/session';
import { activeFilter, applyServerErrors } from '../components/CrudPage';
import { DataTable } from '../components/DataTable';
import { Badge, Button, Check, ConfirmDialog, Drawer, Field, FormDrawer, Input, Loading, PageHeader, Textarea, type Ask } from '../components/ui';

interface Bubble { value: string; x: number; y: number; r: number }
interface Page { pageNo: number; markers: { id: number; x: number; y: number; size: number }[]; qr: { x: number; y: number; w: number; h: number }; roll: { index: number; bubbles: Bubble[] }[]; sets: Bubble[]; questions: { no: number; labelX: number; y: number; options: Bubble[] }[]; boxes: { name: string; x: number; y: number; w: number; h: number }[] }
export interface Layout { width: number; height: number; pages: Page[] }
interface Tpl { id: string; version: number; code: string; name: string; description?: string; isActive: boolean; latestVersionId: string; latestVersion: number; questionCount: number; pageCount: number; rollDigits: number; setCount: number; columns: number; questionsPerPage: number; isLocked: boolean }

/** Draws the same coordinate map that the printer and the scanner use. */
export function LayoutView({ layout, page }: { layout: Layout; page: number }) {
  const p = layout.pages[page];
  const dot = (b: Bubble, k: string) => <g key={k}><circle cx={b.x} cy={b.y} r={b.r} fill="none" stroke="#475569" strokeWidth={0.25} /><text x={b.x} y={b.y + b.r * 0.4} fontSize={b.r * 1.15} textAnchor="middle" fill="#94a3b8">{b.value}</text></g>;
  return (
    <svg viewBox={`0 0 ${layout.width} ${layout.height}`} className="w-full rounded-lg border border-line bg-white" role="img" aria-label={`OMR sheet layout, page ${page + 1}`}>
      {p.boxes.filter((b) => !['header', 'footer'].includes(b.name)).map((b) => <rect key={b.name} x={b.x} y={b.y} width={b.w} height={b.h} fill="none" stroke="#cbd5e1" strokeWidth={0.3} />)}
      {p.markers.map((m) => <rect key={m.id} x={m.x} y={m.y} width={m.size} height={m.size} fill="#0f172a" />)}
      <rect x={p.qr.x} y={p.qr.y} width={p.qr.w} height={p.qr.h} fill="#e2e8f0" /><text x={p.qr.x + p.qr.w / 2} y={p.qr.y + p.qr.h / 2 + 1.5} fontSize={4} textAnchor="middle" fill="#475569">QR</text>
      <text x={105} y={15} fontSize={4.5} textAnchor="middle" fill="#1769AA" fontWeight="bold">Shree B.M. Patel School</text>
      {p.roll.map((d) => d.bubbles.map((b) => dot(b, `r${d.index}${b.value}`)))}{p.sets.map((b) => dot(b, 's' + b.value))}
      {p.questions.map((q) => <g key={q.no}><text x={q.labelX} y={q.y + 0.95} fontSize={2.7} textAnchor="end" fill="#0f172a">{q.no}</text>{q.options.map((b) => dot(b, `q${q.no}${b.value}`))}</g>)}
    </svg>
  );
}
const n = (a: number, b: number) => z.coerce.number({ error: 'Enter a number' }).int('Whole numbers only').min(a, `At least ${a}`).max(b, `At most ${b}`);
const schema = z.object({ code: z.string().trim().min(1, 'Enter a code').regex(/^[A-Za-z0-9/_.-]+$/, 'Use letters, numbers, / _ . - only'), name: z.string().trim().min(1, 'Enter a name'), description: z.string().nullish(), isActive: z.boolean(), questionCount: n(1, 400), rollDigits: n(1, 10), setCount: n(1, 26), columns: n(2, 5), questionsPerPage: n(10, 180) });
const BLANK = { code: '', name: '', description: '', isActive: true, questionCount: 60, rollDigits: 6, setCount: 26, columns: 4, questionsPerPage: 120 };

export default function OmrTemplates() {
  const { can } = useSession();
  const qc = useQueryClient();
  const [edit, setEdit] = useState<Tpl | 'new' | null>(null);
  const [view, setView] = useState<Tpl | null>(null);
  const [page, setPage] = useState(0);
  const [ask, setAsk] = useState<Ask | null>(null);
  const [live, setLive] = useState<Layout | null>(null);
  const [liveError, setLiveError] = useState('');
  const f = useForm({ resolver: zodResolver(schema), defaultValues: BLANK as z.input<typeof schema> });
  const v = f.watch();
  const lq = useQuery({ queryKey: ['layout', view?.latestVersionId], queryFn: () => api.get<Layout>(`/omr-templates/versions/${view!.latestVersionId}/layout`), enabled: !!view });
  const spec = JSON.stringify([v.questionCount, v.rollDigits, v.setCount, v.columns, v.questionsPerPage]);
  useEffect(() => {
    if (!edit) return;
    const t = setTimeout(async () => {
      const p = schema.safeParse({ ...v, code: v.code || 'X', name: v.name || 'X' });
      if (!p.success) { setLive(null); setLiveError(p.error.issues[0].message); return; }
      try { setLive(await api.post<Layout>('/omr-templates/preview', p.data)); setLiveError(''); setPage(0); } catch (e) { setLive(null); setLiveError((e as Error).message); }
    }, 350);
    return () => clearTimeout(t);
  }, [spec, edit]); // eslint-disable-line
  const open = (t: Tpl | 'new') => { setView(null); f.reset(t === 'new' ? BLANK : { ...BLANK, ...t, description: t.description ?? '' }); setEdit(t); };
  const save = f.handleSubmit(async (x) => {
    try { if (edit === 'new') await api.post('/omr-templates', x); else await api.put(`/omr-templates/${(edit as Tpl).id}`, { ...x, version: (edit as Tpl).version }); toast.success('Template saved'); setEdit(null); await qc.invalidateQueries(); }
    catch (e) { if (!applyServerErrors(e, (k, m) => f.setError(k as 'code', m), Object.keys(BLANK))) toast.error((e as Error).message); }
  });
  const E = f.formState.errors, shown = edit ? live : lq.data, write = can('omr.templates');
  const pages = shown && shown.pages.length > 1 && <div className="mb-2 flex gap-2">{shown.pages.map((_, i) => <Button key={i} size="sm" variant={page === i ? 'primary' : 'secondary'} onClick={() => setPage(i)}>Page {i + 1}</Button>)}</div>;
  const sample = (t: Tpl) => preview(`/omr-templates/versions/${t.latestVersionId}/sample`).catch((e) => toast.error(e.message));
  return (
    <>
      <PageHeader title="OMR designer" subtitle="Each template has a fixed map of bubble positions. The printer and the scanner use the same map." crumbs={[{ label: 'Examination' }]} actions={write && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => open('new')}>New template</Button>} />
      <DataTable<Tpl> url="/omr-templates" inUrl exportName="omr-templates" filters={[activeFilter]} onRow={(r) => { setPage(0); setView(r); }}
        columns={[{ key: 'code', header: 'Code', render: (r) => <b>{r.code}</b> }, { key: 'name', header: 'Name', filter: 'text' }, { key: 'questionCount', header: 'Questions', align: 'right', filter: 'number' }, { key: 'pageCount', header: 'Pages', align: 'right' }, { key: 'rollDigits', header: 'Roll digits', align: 'right' }, { key: 'setCount', header: 'Sets', align: 'right' }, { key: 'latestVersion', header: 'Version', align: 'right' }, { key: 'isLocked', header: 'Printed', render: (r) => r.isLocked ? <Badge value="Locked" /> : '–' }, { key: 'isActive', header: 'Status', render: (r) => <Badge value={r.isActive ? 'Active' : 'Inactive'} /> }]}
        actions={(r) => <><Button size="sm" variant="ghost" aria-label="View" onClick={() => { setPage(0); setView(r); }}><Eye className="size-4" /></Button><Button size="sm" variant="ghost" aria-label="Sample PDF" title="Sample PDF" onClick={() => sample(r)}><Printer className="size-4" /></Button>{write && <><Button size="sm" variant="ghost" aria-label="Edit" onClick={() => open(r)}><Pencil className="size-4" /></Button><Button size="sm" variant="ghost" aria-label="Delete" onClick={() => setAsk({ title: 'Delete this template?', message: r.name, danger: true, confirm: 'Delete', run: async () => { await api.del(`/omr-templates/${r.id}`); await qc.invalidateQueries(); } })}><Trash2 className="size-4" /></Button></>}</>} />
      <Drawer wide open={!!view} onClose={() => setView(null)} title={view?.name ?? ''} subtitle={`Version ${view?.latestVersion}`} footer={view && <Button icon={<Printer className="size-4" />} onClick={() => sample(view)}>Sample PDF</Button>}>{pages}{lq.data ? <LayoutView layout={lq.data} page={Math.min(page, lq.data.pages.length - 1)} /> : <Loading />}</Drawer>
      <FormDrawer wide open={!!edit} onClose={() => setEdit(null)} title={edit === 'new' ? 'New OMR template' : 'Edit OMR template'} subtitle={edit !== 'new' && edit?.isLocked ? 'Sheets were already printed. A new layout is saved as a new version.' : undefined} onSubmit={save} submitting={f.formState.isSubmitting}>
        <div className="grid gap-5 md:grid-cols-2">
          <div className="space-y-4">
            <Field label="Code" htmlFor="oc" error={E.code?.message}><Input id="oc" {...f.register('code')} /></Field><Field label="Name" htmlFor="on" error={E.name?.message}><Input id="on" {...f.register('name')} /></Field>
            <div className="grid grid-cols-2 gap-4">
              <Field label="Questions" htmlFor="oq" error={E.questionCount?.message}><Input id="oq" type="number" list="sizes" {...f.register('questionCount')} /><datalist id="sizes">{[20, 40, 50, 80, 100, 120, 180].map((x) => <option key={x} value={x} />)}</datalist></Field>
              <Field label="Columns" htmlFor="ol" error={E.columns?.message}><Input id="ol" type="number" {...f.register('columns')} /></Field>
              <Field label="Most questions per page" htmlFor="op" error={E.questionsPerPage?.message}><Input id="op" type="number" {...f.register('questionsPerPage')} /></Field>
              <Field label="Roll number digits" htmlFor="or" error={E.rollDigits?.message}><Input id="or" type="number" {...f.register('rollDigits')} /></Field>
              <Field label="Paper sets" htmlFor="os" error={E.setCount?.message}><Input id="os" type="number" {...f.register('setCount')} /></Field>
            </div>
            <Field label="Description" optional htmlFor="od"><Textarea id="od" {...f.register('description')} /></Field><Check label="Active" {...f.register('isActive')} />
          </div>
          <div>{liveError ? <p role="alert" className="text-sm text-accent dark:text-red-400">{liveError}</p> : live ? <>{pages}<LayoutView layout={live} page={Math.min(page, live.pages.length - 1)} /></> : <Loading />}</div>
        </div>
      </FormDrawer>
      <ConfirmDialog ask={ask} onClose={() => setAsk(null)} />
    </>
  );
}
