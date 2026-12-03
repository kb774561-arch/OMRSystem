import { useEffect, useState, type ReactNode } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useSearchParams } from 'react-router-dom';
import { ArrowDown, ArrowUp, ArrowUpDown, ChevronLeft, ChevronRight, Download, Filter, Search, X } from 'lucide-react';
import { toast } from 'sonner';
import { api, download, listQuery, type ListState, type Paged } from '../lib/api';
import { cx } from '../lib/format';
import { Button, Card, Check, Empty, ErrorBox, Select, Skeleton, inputCls } from './ui';

export interface Column<T> { key: string; header: string; render?: (r: T) => ReactNode; sort?: boolean; align?: 'right'; filter?: 'text' | 'number' | 'date' }
export interface FilterDef { key: string; label: string; options: { value: string; label: string }[] }
interface Props<T> {
  url: string; columns: Column<T>[]; filters?: FilterDef[]; searchHint?: string; exportName?: string; exportUrl?: string; defaultSort?: string; fixed?: Record<string, string>; rowKey?: (r: T) => string;
  onRow?: (r: T) => void; actions?: (r: T) => ReactNode; toolbar?: ReactNode; emptyTitle?: string; emptyMessage?: string; selectable?: boolean; selected?: string[]; onSelect?: (ids: string[]) => void; refetchMs?: number | false; inUrl?: boolean; pageSize?: number;
}

/** Server-side list: search, sort, column filters, paging and Excel export. The state can live in the address bar, so links and Back work. */
export function DataTable<T>({ url, columns, filters = [], searchHint = 'Search…', exportName, exportUrl, defaultSort = '', fixed, rowKey = (r) => (r as { id: string }).id, onRow, actions, toolbar, emptyTitle = 'Nothing here yet', emptyMessage, selectable, selected = [], onSelect, refetchMs = false, inUrl = false, pageSize: firstSize = 20 }: Props<T>) {
  const [params, setParams] = useSearchParams();
  const initial = (): ListState => {
    const f: Record<string, string> = {};
    if (inUrl) for (const [k, v] of params) if (!['page', 'q', 'sort', 'tab'].includes(k)) f[k] = v;
    return { page: inUrl ? Number(params.get('page') ?? 1) || 1 : 1, pageSize: firstSize, search: inUrl ? params.get('q') ?? '' : '', sort: inUrl ? params.get('sort') ?? defaultSort : defaultSort, filters: f };
  };
  const [s, setS] = useState<ListState>(initial);
  const [text, setText] = useState(s.search);
  const [showCols, setShowCols] = useState(() => columns.some((c) => c.filter && s.filters[c.key]));
  const set = (p: Partial<ListState>) => setS((o) => ({ ...o, page: 1, ...p }));
  useEffect(() => { const t = setTimeout(() => { if (text !== s.search) set({ search: text }); }, 350); return () => clearTimeout(t); }, [text]); // eslint-disable-line
  useEffect(() => {
    if (!inUrl) return;
    const p = new URLSearchParams();
    if (s.page > 1) p.set('page', String(s.page));
    if (s.search) p.set('q', s.search);
    if (s.sort && s.sort !== defaultSort) p.set('sort', s.sort);
    for (const [k, v] of Object.entries(s.filters)) if (v) p.set(k, v);
    if (p.toString() !== params.toString()) setParams(p, { replace: true });
  }, [s]); // eslint-disable-line
  const query = listQuery({ ...s, filters: { ...s.filters, ...fixed } });
  const full = `${url}${url.includes('?') ? '&' : '?'}${query}`;
  const q = useQuery({ queryKey: ['list', url, query], queryFn: () => api.get<Paged<T>>(full), placeholderData: keepPreviousData, refetchInterval: refetchMs });
  const rows = q.data?.items ?? [], total = q.data?.total ?? 0, pages = Math.max(1, Math.ceil(total / s.pageSize));
  const active = Object.values(s.filters).filter(Boolean).length + (s.search ? 1 : 0);
  const clear = () => { setText(''); set({ search: '', filters: {} }); };
  const [exporting, setExporting] = useState(false);
  const doExport = async () => {
    setExporting(true);
    try { const base = exportUrl ?? url + '/export'; await download(`${base}${base.includes('?') ? '&' : '?'}${query}`, exportName + '.xlsx'); } catch (e) { toast.error((e as Error).message); } finally { setExporting(false); }
  };
  const colCount = columns.length + (actions ? 1 : 0) + (selectable ? 1 : 0);
  const ids = rows.map(rowKey), allOn = ids.length > 0 && ids.every((i) => selected.includes(i));
  const hasColFilter = columns.some((c) => c.filter);
  return (
    <Card className="overflow-hidden">
      <div className="flex flex-wrap items-center gap-2 border-b border-line px-4 py-3">
        <div className="relative w-full sm:w-64"><Search className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted" aria-hidden /><input type="search" aria-label="Search" value={text} onChange={(e) => setText(e.target.value)} placeholder={searchHint} className={cx(inputCls, 'pl-9')} /></div>
        {filters.map((f) => <Select key={f.key} aria-label={f.label} value={s.filters[f.key] ?? ''} onChange={(e) => set({ filters: { ...s.filters, [f.key]: e.target.value } })} className="!w-auto max-w-52"><option value="">{f.label}: all</option>{f.options.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select>)}
        {hasColFilter && <Button size="sm" variant="ghost" aria-pressed={showCols} icon={<Filter className="size-3.5" />} onClick={() => setShowCols(!showCols)}>Columns</Button>}
        {active > 0 && <Button size="sm" variant="ghost" icon={<X className="size-3.5" />} onClick={clear}>Clear</Button>}
        <div className="ml-auto flex flex-wrap items-center gap-2">{toolbar}{exportName && <Button size="sm" loading={exporting} icon={<Download className="size-3.5" />} onClick={doExport}>Excel</Button>}</div>
      </div>
      {q.isError && !q.data ? <ErrorBox error={q.error} retry={() => q.refetch()} /> : (
        <div className="scroll-thin overflow-auto" style={{ maxHeight: '66vh' }}>
          <table className="w-full min-w-max border-separate border-spacing-0 text-sm" aria-busy={q.isFetching}>
            <thead>
              <tr>
                {selectable && <th className="sticky top-0 z-10 w-10 border-b border-line bg-soft px-4"><Check label="" aria-label="Select all on this page" checked={allOn} onChange={() => onSelect?.(allOn ? selected.filter((x) => !ids.includes(x)) : [...new Set([...selected, ...ids])])} /></th>}
                {columns.map((c) => {
                  const on = s.sort === c.key || s.sort === '-' + c.key;
                  const next = s.sort === c.key ? '-' + c.key : s.sort === '-' + c.key ? '' : c.key;
                  return (
                    <th key={c.key} scope="col" aria-sort={on ? (s.sort[0] === '-' ? 'descending' : 'ascending') : undefined} className={cx('sticky top-0 z-10 border-b border-line bg-soft px-4 py-2.5 text-[11px] font-semibold tracking-wide text-muted uppercase', c.align === 'right' ? 'text-right' : 'text-left')}>
                      {c.sort === false ? c.header : <button type="button" onClick={() => set({ sort: next })} className="inline-flex items-center gap-1 tracking-wide uppercase hover:text-ink">{c.header}{on ? (s.sort[0] === '-' ? <ArrowDown className="size-3" aria-hidden /> : <ArrowUp className="size-3" aria-hidden />) : <ArrowUpDown className="size-3 opacity-40" aria-hidden />}</button>}
                    </th>
                  );
                })}
                {actions && <th className="sticky top-0 right-0 z-20 border-b border-line bg-soft px-4 text-right text-[11px] font-semibold tracking-wide text-muted uppercase">Actions</th>}
              </tr>
              {showCols && (
                <tr>{selectable && <td className="border-b border-line" />}{columns.map((c) => <td key={c.key} className="border-b border-line px-2 py-1.5">{c.filter && <ColFilter type={c.filter} name={c.key} label={c.header} values={s.filters} onChange={(f) => set({ filters: { ...s.filters, ...f } })} />}</td>)}{actions && <td className="border-b border-line" />}</tr>
              )}
            </thead>
            <tbody>
              {q.isPending ? Array.from({ length: 8 }, (_, i) => <tr key={i}>{Array.from({ length: colCount }, (_, j) => <td key={j} className="border-b border-line/60 px-4 py-3.5"><Skeleton className="h-4 w-24" /></td>)}</tr>)
                : rows.map((r) => {
                  const id = rowKey(r);
                  return (
                    <tr key={id} tabIndex={onRow ? 0 : undefined} onClick={onRow && (() => onRow(r))} onKeyDown={onRow && ((e) => { if (e.key === 'Enter' && e.target === e.currentTarget) onRow(r); })} className={cx('group', onRow && 'cursor-pointer hover:bg-tint/60')}>
                      {selectable && <td className="border-b border-line/60 px-4" onClick={(e) => e.stopPropagation()}><Check label="" aria-label="Select row" checked={selected.includes(id)} onChange={() => onSelect?.(selected.includes(id) ? selected.filter((x) => x !== id) : [...selected, id])} /></td>}
                      {columns.map((c) => <td key={c.key} className={cx('border-b border-line/60 px-4 py-2.5 align-middle', c.align === 'right' && 'num text-right')}>{c.render ? c.render(r) : String((r as Record<string, unknown>)[c.key] ?? '–')}</td>)}
                      {actions && <td className="sticky right-0 border-b border-line/60 bg-surface px-3 text-right group-hover:bg-soft" onClick={(e) => e.stopPropagation()}><div className="inline-flex gap-1">{actions(r)}</div></td>}
                    </tr>
                  );
                })}
            </tbody>
          </table>
          {!q.isPending && rows.length === 0 && <Empty title={active ? 'No match' : emptyTitle} message={active ? 'Nothing matches the search and filters.' : emptyMessage} action={active ? <Button size="sm" onClick={clear}>Clear filters</Button> : undefined} />}
        </div>
      )}
      <div className="flex flex-wrap items-center justify-between gap-2 border-t border-line px-4 py-2 text-xs text-muted">
        <span aria-live="polite">{total ? `${(s.page - 1) * s.pageSize + 1}–${Math.min(total, s.page * s.pageSize)} of ${total}` : '0 records'}{selected.length > 0 && ` · ${selected.length} selected`}</span>
        <div className="flex items-center gap-2">
          <label className="flex items-center gap-1">Rows<Select aria-label="Rows per page" value={s.pageSize} onChange={(e) => set({ pageSize: Number(e.target.value) })} className="!h-7 !w-auto !px-1.5 !py-0 !pr-6 text-xs">{[10, 20, 50, 100].map((n) => <option key={n}>{n}</option>)}</Select></label>
          <button type="button" aria-label="Previous page" disabled={s.page <= 1} onClick={() => setS({ ...s, page: s.page - 1 })} className="rounded-md p-1.5 hover:bg-soft disabled:opacity-30"><ChevronLeft className="size-4" /></button>
          <span className="num font-medium text-ink">Page {s.page} of {pages}</span>
          <button type="button" aria-label="Next page" disabled={s.page >= pages} onClick={() => setS({ ...s, page: s.page + 1 })} className="rounded-md p-1.5 hover:bg-soft disabled:opacity-30"><ChevronRight className="size-4" /></button>
        </div>
      </div>
    </Card>
  );
}
function ColFilter({ type, name, label, values, onChange }: { type: 'text' | 'number' | 'date'; name: string; label: string; values: Record<string, string>; onChange: (f: Record<string, string>) => void }) {
  const cls = cx(inputCls, '!h-7 !px-2 text-xs');
  if (type === 'text') return <Debounced label={`Filter ${label}`} value={values[name] ?? ''} onChange={(v) => onChange({ [name]: v })} className={cls} />;
  return <div className="flex gap-1">{(['from', 'to'] as const).map((e) => <Debounced key={e} type={type} label={`${label} ${e}`} placeholder={e} value={values[`${name}_${e}`] ?? ''} onChange={(v) => onChange({ [`${name}_${e}`]: v })} className={cx(cls, type === 'date' ? '!w-32' : '!w-16')} />)}</div>;
}
function Debounced({ value, onChange, label, ...p }: { value: string; onChange: (v: string) => void; label: string; type?: string; placeholder?: string; className?: string }) {
  const [v, setV] = useState(value);
  useEffect(() => setV(value), [value]);
  useEffect(() => { if (v === value) return; const t = setTimeout(() => onChange(v), 400); return () => clearTimeout(t); }, [v]); // eslint-disable-line
  return <input aria-label={label} value={v} onChange={(e) => setV(e.target.value)} {...p} />;
}
