import { useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { AlertTriangle, CheckCircle2, ChevronLeft, ChevronRight, Copy, FileWarning, Hash, Layers, Plus, RefreshCw, ScanLine, Upload, Wifi, WifiOff, XCircle } from 'lucide-react';
import { toast } from 'sonner';
import { api, type Paged } from '../lib/api';
import { useSession } from '../lib/session';
import { cx, fmtTime, words } from '../lib/format';
import { useAuthImage } from '../components/AuthImage';
import { useOptions } from '../components/CrudPage';
import { DataTable } from '../components/DataTable';
import { Badge, Button, Card, Check, ConfirmDialog, Empty, ErrorBox, Field, FormDrawer, Input, Loading, PageHeader, Progress, Select, Stat, Tabs, Textarea, type Ask } from '../components/ui';
import type { ExamRow } from './Exams';

interface Batch { id: string; batchNo: string; examinationId: string; examCode: string; examName: string; scannerName?: string; status: string; notes?: string; files: number; filesPending: number; filesFailed: number; pagesTotal: number; pagesDone: number; total: number; processed: number; needsReview: number; failed: number; duplicate: number; unknownRoll: number; multipleMarks: number; createdByName?: string; createdAt: string }
interface FileRow { id: string; originalName: string; sizeBytes: number; pageCount: number; pagesDone: number; status: string; error?: string; createdAt: string }
interface Sheet { id: string; examinationId: string; examCode: string; scanBatchId: string; batchNo: string; fileName: string; filePageNo: number; sheetNo?: string; sheetPageNo?: number; detectedRoll?: string; rollNumber?: string; studentName?: string; setCode?: string; confidence: number; status: string; openExceptions: number; pendingReviews: number; problem?: string; createdAt: string }
export const SCAN_STATUS = ['Processed', 'NeedsReview', 'Failed', 'Duplicate', 'Superseded', 'Rejected'];
const pct = (n: number) => `${Math.round(n * 100)}%`;

function WorkerStatus() {
  const { data } = useQuery({ queryKey: ['worker'], queryFn: () => api.get<{ workerOnline: boolean }>('/scanning/status'), refetchInterval: 15_000 });
  if (!data) return null;
  return data.workerOnline ? <span className="inline-flex items-center gap-1.5 text-xs font-medium text-emerald-700 dark:text-emerald-300"><Wifi className="size-4" />Reader is running</span> : <span role="alert" className="inline-flex items-center gap-1.5 text-xs font-medium text-accent dark:text-red-400"><WifiOff className="size-4" />Reader is stopped: files will wait</span>;
}

export function ScanBatches() {
  const { can } = useSession();
  const nav = useNavigate();
  const qc = useQueryClient();
  const [params] = useSearchParams();
  const [open, setOpen] = useState(false);
  const [v, setV] = useState({ examinationId: params.get('examinationId') ?? '', scannerDeviceId: '', notes: '' });
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const exams = useQuery({ queryKey: ['scan-exams'], queryFn: async () => (await api.get<Paged<ExamRow>>('/exams?pageSize=200&sort=-examDate&f_status=Locked,Scanning,Evaluated,Verified,Published')).items });
  const scanners = useOptions('/scanners');
  const save = async () => {
    if (!v.examinationId) { setError('Select an examination'); return; }
    setBusy(true); setError('');
    try { const b = await api.post<Batch>('/scanning/batches', { ...v, scannerDeviceId: v.scannerDeviceId || null, notes: v.notes || null }); await qc.invalidateQueries(); nav(`/scanning/batches/${b.id}`); } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  return (
    <>
      <PageHeader title="Scanning centre" subtitle="1. Start a batch   2. Scan or upload   3. The reader finds the student and the answers   4. A person checks anything unclear" crumbs={[{ label: 'Scanning' }]} badge={<WorkerStatus />} actions={can('scan.upload') && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => setOpen(true)}>Start scan batch</Button>} />
      <DataTable<Batch> url="/scanning/batches" inUrl exportName="scan-batches" onRow={(r) => nav(`/scanning/batches/${r.id}`)} refetchMs={5000} filters={[{ key: 'status', label: 'Status', options: ['Open', 'Processing', 'Completed', 'Closed'].map((s) => ({ value: s, label: s })) }, { key: 'examinationId', label: 'Exam', options: (exams.data ?? []).map((e) => ({ value: e.id, label: `${e.code} ${e.name}` })) }]}
        columns={[{ key: 'batchNo', header: 'Batch', filter: 'text', render: (r) => <span className="num font-medium whitespace-nowrap">{r.batchNo}</span> }, { key: 'examName', header: 'Examination', filter: 'text' }, { key: 'scannerName', header: 'Scanner' }, { key: 'status', header: 'Status', render: (r) => <Badge value={r.status} /> }, { key: 'total', header: 'Sheets', align: 'right' }, { key: 'processed', header: 'Processed', align: 'right' }, { key: 'needsReview', header: 'To review', align: 'right', render: (r) => r.needsReview ? <b className="text-amber-700 dark:text-amber-300">{r.needsReview}</b> : 0 }, { key: 'failed', header: 'Failed', align: 'right', render: (r) => r.failed ? <b className="text-accent dark:text-red-400">{r.failed}</b> : 0 }, { key: 'duplicate', header: 'Duplicate', align: 'right' }, { key: 'createdByName', header: 'Started by' }, { key: 'createdAt', header: 'Started', render: (r) => fmtTime(r.createdAt) }]} />
      <FormDrawer open={open} onClose={() => setOpen(false)} title="Start a scan batch" subtitle="Click Start batch. The next page has the Choose files button." onSubmit={save} submitting={busy} submitLabel="Start batch and upload">
        <Field label="Examination" htmlFor="be" error={error}><Select id="be" value={v.examinationId} onChange={(e) => setV({ ...v, examinationId: e.target.value })}><option value="">Choose…</option>{exams.data?.map((e) => <option key={e.id} value={e.id}>{`${e.code} – ${e.name}`}</option>)}</Select></Field>
        <Field label="Scanner" optional htmlFor="bs" hint="Choose a folder scanner to import its files by themselves"><Select id="bs" value={v.scannerDeviceId} onChange={(e) => setV({ ...v, scannerDeviceId: e.target.value })}><option value="">Upload by hand</option>{scanners.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select></Field>
        <Field label="Notes" optional htmlFor="bn"><Textarea id="bn" value={v.notes} onChange={(e) => setV({ ...v, notes: e.target.value })} /></Field>
      </FormDrawer>
    </>
  );
}

function SheetTable({ fixed, refetchMs = 5000 }: { fixed?: Record<string, string>; refetchMs?: number }) {
  const nav = useNavigate();
  return (
    <DataTable<Sheet> url="/scanning/results" inUrl={!fixed} fixed={fixed} exportName="scanned-sheets" onRow={(r) => nav(`/scanning/review/${r.id}`)} refetchMs={refetchMs} searchHint="Sheet ID, roll number, student or file" filters={[{ key: 'status', label: 'Status', options: SCAN_STATUS.map((s) => ({ value: s, label: words(s) })) }]} emptyTitle="No sheets yet"
      columns={[{ key: 'fileName', header: 'File', render: (r) => <span className="block max-w-48 truncate" title={r.fileName}>{r.fileName} <span className="num text-muted">p{r.filePageNo}</span></span> }, ...(fixed ? [] : [{ key: 'examCode', header: 'Exam', filter: 'text' as const }]), { key: 'sheetNo', header: 'Sheet ID', filter: 'text', render: (r) => r.sheetNo ? <span className="font-mono text-xs">{r.sheetNo}{r.sheetPageNo ? ` / ${r.sheetPageNo}` : ''}</span> : '–' }, { key: 'rollNumber', header: 'Roll no.', filter: 'text', render: (r) => r.rollNumber ?? <span className="text-muted">{r.detectedRoll ? `read: ${r.detectedRoll}` : '–'}</span> }, { key: 'studentName', header: 'Student', filter: 'text' }, { key: 'setCode', header: 'Set' }, { key: 'confidence', header: 'Confidence', align: 'right', render: (r) => pct(r.confidence) }, { key: 'status', header: 'Status', render: (r) => <Badge value={r.status} /> }, { key: 'problem', header: 'Problem', sort: false, render: (r) => <span className="line-clamp-1 max-w-72 text-xs" title={r.problem}>{r.problem ?? '–'}</span> }]} />
  );
}
export const ScannedSheets = () => <><PageHeader title="Scanned sheets" subtitle="Every page the reader has seen. Open one to check it." crumbs={[{ label: 'Scanning' }]} /><SheetTable refetchMs={15000} /></>;

export function BatchDetail() {
  const { id } = useParams();
  const { can } = useSession();
  const qc = useQueryClient();
  const input = useRef<HTMLInputElement>(null);
  const [over, setOver] = useState(false);
  const [up, setUp] = useState(false);
  const [tab, setTab] = useState<'sheets' | 'files'>('sheets');
  const b = useQuery({ queryKey: ['batch', id], queryFn: () => api.get<Batch>(`/scanning/batches/${id}`), refetchInterval: (q) => q.state.data?.filesPending ? 1500 : 6000 });
  const f = useQuery({ queryKey: ['batch-files', id], queryFn: () => api.get<FileRow[]>(`/scanning/batches/${id}/files`), refetchInterval: b.data?.filesPending ? 2000 : 8000 });
  if (b.isError) return <ErrorBox error={b.error} />;
  if (!b.data) return <Loading />;
  const d = b.data;
  const send = async (list: File[]) => {
    if (!list.length) return;
    setUp(true);
    try { const r = await api.upload<FileRow[]>(`/scanning/batches/${id}/files`, 'uploads', list); const dup = r.filter((x) => x.status === 'Duplicate').length; toast.success(`${r.length - dup} file(s) queued`); if (dup) toast.warning(`${dup} file(s) were already scanned`); await qc.invalidateQueries(); } catch (e) { toast.error((e as Error).message); } finally { setUp(false); }
  };
  const act = async (url: string, ok: string) => { try { await api.post(url); toast.success(ok); await qc.invalidateQueries(); } catch (e) { toast.error((e as Error).message); } };
  const live = can('scan.upload') && d.status !== 'Closed';
  return (
    <>
      <PageHeader title={d.batchNo} subtitle={`${d.examCode} – ${d.examName}${d.scannerName ? ` · ${d.scannerName}` : ''}`} crumbs={[{ label: 'Scanning centre', to: '/scanning' }]} badge={<><Badge value={d.status} /><WorkerStatus /></>} actions={live && <Button onClick={() => act(`/scanning/batches/${id}/close`, 'Batch closed')} disabled={d.filesPending > 0}>Close batch</Button>} />
      <div className="mb-4 grid grid-cols-2 gap-3 md:grid-cols-4 xl:grid-cols-7"><Stat label="Total sheets" value={d.total} icon={Layers} /><Stat label="Processed" value={d.processed} icon={CheckCircle2} /><Stat label="Pending review" value={d.needsReview} icon={AlertTriangle} /><Stat label="Failed" value={d.failed} icon={XCircle} /><Stat label="Duplicate" value={d.duplicate} icon={Copy} /><Stat label="Unknown roll no." value={d.unknownRoll} icon={Hash} /><Stat label="Multiple marks" value={d.multipleMarks} icon={FileWarning} /></div>
      <div className="mb-4 grid gap-4 lg:grid-cols-2">
        {live && <div onDragOver={(e) => { e.preventDefault(); setOver(true); }} onDragLeave={() => setOver(false)} onDrop={(e) => { e.preventDefault(); setOver(false); void send([...e.dataTransfer.files]); }} className={cx('flex flex-col items-center justify-center gap-2 rounded-xl border-2 border-dashed p-6 text-center', over ? 'border-brand-500 bg-tint' : 'border-line bg-surface')}>
          <Upload className="size-7 text-muted" aria-hidden /><p className="text-sm">Drop scanned files here: PDF, TIFF, PNG or JPEG</p><Button variant="primary" loading={up} onClick={() => input.current?.click()}>Choose files</Button><input ref={input} type="file" multiple hidden accept=".pdf,.tif,.tiff,.png,.jpg,.jpeg" onChange={(e) => { void send([...(e.target.files ?? [])]); e.target.value = ''; }} />
        </div>}
        <Card className="flex flex-col justify-center gap-4 p-5"><Progress label="Pages read" value={d.pagesDone} total={d.pagesTotal} /><Progress label="Files finished" value={d.files - d.filesPending} total={d.files} />{d.filesFailed > 0 && <p className="text-sm text-accent dark:text-red-400">{d.filesFailed} file(s) failed. Open the Files tab to try again.</p>}</Card>
      </div>
      <Tabs value={tab} onChange={setTab} tabs={[{ id: 'sheets', label: 'Sheets', count: d.total }, { id: 'files', label: 'Files', count: d.files }]} />
      {tab === 'sheets' ? <SheetTable fixed={{ scanBatchId: id! }} refetchMs={d.filesPending ? 2500 : 10000} /> : (
        <Card className="overflow-x-auto">{!f.data?.length ? <Empty title="No files yet" /> : <table className="w-full text-sm"><thead className="bg-soft text-left text-xs text-muted uppercase"><tr>{['File', 'Size', 'Pages', 'Status', 'Note', 'Added', ''].map((h) => <th key={h} className="px-4 py-2.5">{h}</th>)}</tr></thead><tbody>{f.data.map((x) => <tr key={x.id} className="border-t border-line"><td className="px-4 py-2.5">{x.originalName}</td><td className="num px-4">{(x.sizeBytes / 1048576).toFixed(1)} MB</td><td className="num px-4">{x.pagesDone} / {x.pageCount || '?'}</td><td className="px-4"><Badge value={x.status} /></td><td className="px-4 text-xs">{x.error ?? '–'}</td><td className="px-4">{fmtTime(x.createdAt)}</td><td className="px-4">{live && x.status === 'Failed' && <Button size="sm" icon={<RefreshCw className="size-3.5" />} onClick={() => act(`/scanning/files/${x.id}/retry`, 'Queued again')}>Try again</Button>}</td></tr>)}</tbody></table>}</Card>
      )}
    </>
  );
}

/* ---------- manual review ---------- */
interface Bubble { label: string; fill: number; x: number; y: number; r: number }
interface Resp { questionNo: number; detectedClass: string; detectedOptions: string; confidence: number; bubbles: Bubble[]; finalClass: string; finalOptions: string; needsReview: boolean; isCorrected: boolean }
interface Detail {
  result: Sheet; examName: string; detectedSheetNo?: string; detectedSet?: string; isPreprinted: boolean; pixelsPerMm?: number; hasNormalized: boolean; hasOriginal: boolean; processingLog?: string; qualityJson?: string; attempt: number; responses: Resp[]; exceptions: { id: string; type: string; message: string; createdAt: string; resolvedAt?: string; resolution?: string }[];
  reviews: { id: string; field: string; oldValue?: string; newValue?: string; reason: string; reviewerName: string; at: string; status: string; approverName?: string }[]; setCodes: string[]; activeDuplicateId?: string; canReview: boolean; needsApproval: boolean; previousId?: string; nextId?: string;
}
const ACCEPTABLE = ['LowQuality', 'MultipleMarks', 'NotEligible', 'PaperSetMismatch', 'RollMismatch'];
const HEAD_ONLY = ['NotEligible', 'PaperSetMismatch', 'RollMismatch'];

export function Review() {
  const { id } = useParams();
  const { can } = useSession();
  const nav = useNavigate();
  const qc = useQueryClient();
  const q = useQuery({ queryKey: ['review', id], queryFn: () => api.get<Detail>(`/scanning/results/${id}`) });
  const [original, setOriginal] = useState(false);
  const [focus, setFocus] = useState<number | null>(null);
  const [only, setOnly] = useState(false);
  const [fix, setFix] = useState<{ field: string; label: string; value: string } | null>(null);
  const [reason, setReason] = useState('Checked against the paper sheet');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [ask, setAsk] = useState<Ask | null>(null);
  const [zoom, setZoom] = useState(1);
  const box = useRef<HTMLDivElement>(null);
  const d = q.data;
  const { src } = useAuthImage(d ? `/scanning/results/${id}/image?original=${original || !d.hasNormalized}` : null);
  useEffect(() => { setFocus(null); setOriginal(false); setZoom(1); setOnly(false); }, [id]);
  useEffect(() => {
    // Brings the chosen question into view on the picture.
    const r = d?.responses.find((x) => x.questionNo === focus), el = box.current;
    if (!r?.bubbles.length || !el) return;
    const img = el.querySelector('svg'); if (!img) return;
    el.scrollTo({ top: (r.bubbles[0].y / H) * img.clientHeight - el.clientHeight / 2, left: (r.bubbles[0].x / W) * img.clientWidth - el.clientWidth / 2, behavior: 'smooth' });
  }, [focus]); // eslint-disable-line
  if (q.isError) return <ErrorBox error={q.error} />;
  if (!d) return <Loading />;
  const r = d.result, ppm = Number(d.pixelsPerMm ?? 8), W = 210 * ppm, H = 297 * ppm, flat = d.hasNormalized && !original;
  const open = d.exceptions.filter((x) => !x.resolvedAt), list = only ? d.responses.filter((x) => x.needsReview || x.finalClass === 'Multiple') : d.responses;
  const start = (field: string, label: string, value: string) => { setError(''); setFix({ field, label, value }); };
  const save = async () => {
    if (!reason.trim()) { setError('Give a reason.'); return; }
    setBusy(true); setError('');
    try { const s = await api.post<{ status: string }>(`/scanning/results/${id}/corrections`, { field: fix!.field, value: fix!.value, reason }); toast.success(s.status === 'PendingApproval' ? 'Sent to the Science Head for approval' : 'Corrected'); setFix(null); await qc.invalidateQueries(); } catch (e) { setError((e as Error).message === 'Please correct the highlighted fields.' ? Object.values((e as { errors?: Record<string, string[]> }).errors ?? {})[0]?.[0] ?? 'Not valid.' : (e as Error).message); } finally { setBusy(false); }
  };
  const confirm = (title: string, message: string, url: string, o: Partial<Ask> = {}) => setAsk({ title, message, reason: true, ...o, run: async (x) => { await api.post(url, { reason: x }); toast.success('Done'); await qc.invalidateQueries(); } });
  const decide = async (rid: string, ok: boolean) => { if (!ok) { confirm('Reject this correction?', 'The reading stays as it is.', `/scanning/reviews/${rid}/reject`, { danger: true, confirm: 'Reject' }); return; } try { await api.post(`/scanning/reviews/${rid}/approve`); toast.success('Approved'); await qc.invalidateQueries(); } catch (e) { toast.error((e as Error).message); } };
  const inUse = ['Processed', 'NeedsReview'].includes(r.status);
  return (
    <>
      <PageHeader title={r.studentName ?? r.sheetNo ?? 'Scanned sheet'} subtitle={`${r.examCode} – ${d.examName} · ${r.fileName}, page ${r.filePageNo}`} crumbs={[{ label: 'Scanned sheets', to: '/scanning/sheets' }]} badge={<Badge value={r.status} />}
        actions={<><Button size="sm" disabled={!d.previousId} icon={<ChevronLeft className="size-4" />} onClick={() => nav(`/scanning/review/${d.previousId}`)}>Previous</Button><Button size="sm" disabled={!d.nextId} onClick={() => nav(`/scanning/review/${d.nextId}`)}>Next to review<ChevronRight className="size-4" /></Button>
          {can('scan.upload') && ['Failed', 'NeedsReview'].includes(r.status) && d.reviews.every((v) => v.status === 'Rejected') && <Button size="sm" icon={<RefreshCw className="size-4" />} onClick={async () => { try { await api.post(`/scanning/results/${id}/reprocess`); toast.success('Read again'); await qc.invalidateQueries(); } catch (e) { toast.error((e as Error).message); } }}>Read again</Button>}
          {r.status === 'Duplicate' && can('scan.approve') && <Button size="sm" onClick={() => confirm('Use this scan instead?', 'The earlier scan of this sheet is put aside.', `/scanning/results/${id}/use-instead`, { confirm: 'Use this scan' })}>Use this scan</Button>}
          {d.canReview && !['Rejected', 'Superseded'].includes(r.status) && <Button size="sm" variant="ghost" onClick={() => confirm('Reject this scan?', 'It will not be marked. The sheet can be scanned again.', `/scanning/results/${id}/reject`, { danger: true, confirm: 'Reject scan' })}>Reject scan</Button>}</>} />
      {d.activeDuplicateId && <p className="mb-3 rounded-lg bg-soft px-4 py-2 text-sm">This sheet was already scanned. <Link className="text-link underline" to={`/scanning/review/${d.activeDuplicateId}`}>Open the scan in use</Link></p>}
      {open.length > 0 && <Card className="mb-4 border-amber-400 p-4"><p className="mb-2 flex items-center gap-2 text-sm font-semibold"><AlertTriangle className="size-4 text-amber-600" />To settle</p><ul className="space-y-2">{open.map((x) => <li key={x.id} className="flex flex-wrap items-center gap-2 text-sm"><Badge value={x.type} tone="warn" /><span className="flex-1">{x.message}</span>{d.canReview && ACCEPTABLE.includes(x.type) && (!HEAD_ONLY.includes(x.type) || can('scan.approve')) && <Button size="sm" onClick={() => confirm('Accept this warning?', x.message, `/scanning/exceptions/${x.id}/accept`, { confirm: 'Accept' })}>Accept</Button>}</li>)}</ul></Card>}
      <div className="grid gap-4 xl:grid-cols-2">
        <Card className="overflow-hidden">
          <div className="flex items-center gap-2 border-b border-line px-4 py-2 text-sm"><b>Scan</b><div className="ml-auto flex items-center gap-1">{d.hasNormalized && d.hasOriginal && <Button size="sm" variant="ghost" onClick={() => setOriginal(!original)}>{original ? 'Show straightened' : 'Show original'}</Button>}<Button size="sm" variant="ghost" aria-label="Zoom out" onClick={() => setZoom(Math.max(1, zoom - 0.5))}>−</Button><span className="num text-xs">{zoom * 100}%</span><Button size="sm" variant="ghost" aria-label="Zoom in" onClick={() => setZoom(Math.min(4, zoom + 0.5))}>+</Button></div></div>
          <div ref={box} className="scroll-thin h-[72vh] overflow-auto bg-slate-200 dark:bg-slate-900">
            {!src ? <Loading /> : !flat ? <img src={src} alt="Original scan" style={{ width: `${zoom * 100}%`, maxWidth: 'none' }} /> : (
              <svg viewBox={`0 0 ${W} ${H}`} style={{ width: `${zoom * 100}%` }} className="block" role="img" aria-label="Straightened scan with detected marks">
                <image href={src} width={W} height={H} />
                {d.responses.map((x) => x.bubbles.map((b) => { const on = x.finalOptions.includes(b.label), warn = x.needsReview; return on || warn || focus === x.questionNo ? <circle key={x.questionNo + b.label} cx={b.x} cy={b.y} r={b.r + 3} fill={warn ? '#f59e0b' : 'none'} fillOpacity={0.18} stroke={warn ? '#d97706' : x.finalClass === 'Multiple' ? '#dc2626' : on ? '#16a34a' : '#2b86cf'} strokeWidth={focus === x.questionNo ? 6 : 3.5} onClick={() => setFocus(x.questionNo)} className="cursor-pointer" /> : null; }))}
              </svg>
            )}
          </div>
          <p className="flex flex-wrap gap-4 border-t border-line px-4 py-2 text-xs text-muted"><span><span className="mr-1 inline-block size-2.5 rounded-full border-2 border-emerald-600" />answered</span><span><span className="mr-1 inline-block size-2.5 rounded-full border-2 border-red-600" />multiple</span><span><span className="mr-1 inline-block size-2.5 rounded-full border-2 border-amber-600 bg-amber-200" />uncertain</span></p>
        </Card>
        <div className="space-y-4">
          <Card className="grid grid-cols-3 gap-3 p-4 text-sm">
            {([['ROLL', 'Roll number', r.rollNumber ?? r.detectedRoll ?? '', `read: ${r.detectedRoll ?? '–'}`], ['SET', 'Paper set', r.setCode ?? '', `read: ${d.detectedSet ?? '–'}`], ['SHEET', 'Sheet ID', r.sheetNo ?? '', d.isPreprinted ? 'pre-printed' : 'blank sheet']] as const).map(([k, l, val, hint]) => <div key={k}><p className="text-xs text-muted">{l}</p><p className="num font-semibold">{val || '–'}</p><p className="text-[11px] text-muted">{hint}</p>{d.canReview && (inUse || r.status === 'Failed') && !(k === 'SHEET' && r.sheetNo) && <button type="button" className="text-xs text-link hover:underline" onClick={() => start(k, l, val.replace(/[_?]/g, ''))}>Correct</button>}</div>)}
          </Card>
          <Card>
            <div className="flex items-center justify-between border-b border-line px-4 py-2 text-sm"><b>Readings</b><Check label="Only unclear" checked={only} onChange={(e) => setOnly(e.target.checked)} /></div>
            {list.length === 0 ? <Empty title={only ? 'Nothing unclear' : 'No readings'} /> : (
              <ul className="scroll-thin grid max-h-[46vh] gap-1 overflow-y-auto p-2 sm:grid-cols-2">
                {list.map((x) => (
                  <li key={x.questionNo} className={cx('flex items-center gap-2 rounded-lg border px-2 py-1.5 text-sm', focus === x.questionNo ? 'border-brand-500 bg-tint' : x.needsReview ? 'border-amber-400 bg-amber-50 dark:bg-amber-950/40' : 'border-transparent hover:bg-soft')}>
                    <button type="button" className="num w-8 text-right font-semibold" onClick={() => setFocus(x.questionNo)} aria-label={`Show question ${x.questionNo}`}>{x.questionNo}</button>
                    <span className="flex gap-1">{x.bubbles.map((b) => <span key={b.label} title={`Darkness ${pct(b.fill)}`} className={cx('grid size-6 place-items-center rounded-full border text-[11px] font-semibold', x.finalOptions.includes(b.label) ? 'border-brand-600 bg-brand-600 text-white' : b.fill > 0.25 ? 'border-amber-500 text-amber-700 dark:text-amber-300' : 'border-line text-muted')}>{b.label}</span>)}</span>
                    <span className="ml-auto flex items-center gap-1">{x.isCorrected ? <Badge value="Corrected" tone="info" /> : x.finalClass !== 'Answered' && <Badge value={x.finalClass} />}<span className="num w-9 text-right text-[11px] text-muted">{pct(x.confidence)}</span>{d.canReview && inUse && <button type="button" className="text-xs text-link hover:underline" onClick={() => { setFocus(x.questionNo); start(`Q${x.questionNo}`, `Question ${x.questionNo}`, x.finalOptions); }}>Edit</button>}</span>
                  </li>
                ))}
              </ul>
            )}
          </Card>
          {d.reviews.length > 0 && <Card className="p-4"><p className="mb-2 text-sm font-semibold">Corrections</p><ul className="space-y-2">{d.reviews.map((v) => <li key={v.id} className="flex flex-wrap items-center gap-2 text-sm"><span className="font-medium">{v.field}</span><span>“{v.oldValue || 'blank'}” → “{v.newValue || 'blank'}”</span><Badge value={v.status} /><span className="w-full text-xs text-muted">{v.reviewerName}, {fmtTime(v.at)}: {v.reason}{v.approverName && ` · ${v.approverName}`}</span>{v.status === 'PendingApproval' && can('scan.approve') && <><Button size="sm" variant="primary" onClick={() => decide(v.id, true)}>Approve</Button><Button size="sm" onClick={() => decide(v.id, false)}>Reject</Button></>}</li>)}</ul></Card>}
          <Card className="p-4"><details><summary className="cursor-pointer text-sm font-semibold">Processing log (attempt {d.attempt})</summary><pre className="mt-2 text-xs whitespace-pre-wrap text-muted">{d.processingLog}{d.qualityJson && `\n${d.qualityJson}`}</pre></details></Card>
        </div>
      </div>
      <FormDrawer open={!!fix} onClose={() => setFix(null)} title={`Correct: ${fix?.label}`} subtitle={d.needsApproval ? 'The Science Head must approve this before it counts.' : 'This takes effect at once and is recorded.'} onSubmit={save} submitting={busy} submitLabel={d.needsApproval ? 'Send for approval' : 'Save correction'}>
        {fix?.field.startsWith('Q') ? <fieldset><legend className="mb-2 text-xs font-semibold">What is marked on the paper? (choose none for blank)</legend><div className="flex gap-3">{['A', 'B', 'C', 'D'].map((o) => { const on = fix.value.includes(o); return <button key={o} type="button" aria-pressed={on} onClick={() => setFix({ ...fix, value: on ? fix.value.replace(o, '') : [...fix.value, o].sort().join('') })} className={cx('grid size-12 place-items-center rounded-full border-2 text-lg font-bold', on ? 'border-brand-600 bg-brand-600 text-white' : 'border-line')}>{o}</button>; })}</div></fieldset>
          : fix?.field === 'SET' ? <Field label="Paper set" htmlFor="fv"><Select id="fv" value={fix.value} onChange={(e) => setFix({ ...fix, value: e.target.value })}><option value="">Choose…</option>{d.setCodes.map((s) => <option key={s}>{s}</option>)}</Select></Field>
          : fix && <Field label={fix.label} htmlFor="fv"><Input id="fv" value={fix.value} onChange={(e) => setFix({ ...fix, value: e.target.value })} /></Field>}
        <Field label="Reason" htmlFor="fr" error={error}><Textarea id="fr" value={reason} onChange={(e) => setReason(e.target.value)} /></Field>
      </FormDrawer>
      <ConfirmDialog ask={ask} onClose={() => setAsk(null)} />
    </>
  );
}
export function Approvals() {
  const nav = useNavigate();
  return (
    <>
      <PageHeader title="Correction approvals" subtitle="Sheets with a correction that waits for you" crumbs={[{ label: 'Scanning' }]} />
      <DataTable<Sheet> url="/scanning/results" fixed={{ pendingReviews_from: '1' }} exportName="corrections" onRow={(r) => nav(`/scanning/review/${r.id}`)} emptyTitle="No correction is waiting" columns={[{ key: 'examCode', header: 'Exam', filter: 'text' }, { key: 'rollNumber', header: 'Roll no.' }, { key: 'studentName', header: 'Student' }, { key: 'sheetNo', header: 'Sheet ID' }, { key: 'pendingReviews', header: 'Waiting', align: 'right' }, { key: 'status', header: 'Status', render: (r) => <Badge value={r.status} /> }]} actions={(r) => <Button size="sm" icon={<ScanLine className="size-3.5" />} onClick={() => nav(`/scanning/review/${r.id}`)}>Open</Button>} />
    </>
  );
}
