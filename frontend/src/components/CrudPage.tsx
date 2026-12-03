import { useState, type ReactNode } from 'react';
import { Controller, useForm, type FieldValues } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Eye, Pencil, Plus, Trash2 } from 'lucide-react';
import { toast } from 'sonner';
import type { ZodType } from 'zod';
import { api, ApiError, type Paged } from '../lib/api';
import { useSession } from '../lib/session';
import { DataTable, type Column, type FilterDef } from './DataTable';
import { Badge, Button, Check, ConfirmDialog, Dl, Drawer, Field, FormDrawer, Input, MultiCheck, PageHeader, Select, Textarea, type Ask, type Crumb } from './ui';

export interface Opt { value: string; label: string }
export interface FieldDef {
  name: string; label: string; type?: 'text' | 'number' | 'date' | 'select' | 'check' | 'textarea' | 'multi' | 'password' | 'color'; options?: Opt[]; hint?: string; optional?: boolean; half?: boolean;
  /** Options that depend on other answers in the form. */
  optionsFor?: (v: FieldValues) => Opt[]; show?: (v: FieldValues) => boolean;
}
export interface Row { id: string; version: number; [k: string]: unknown }
interface Props {
  title: string; singular: string; subtitle?: string; url: string; crumbs?: Crumb[]; columns: Column<Row>[]; fields: FieldDef[]; schema: ZodType<FieldValues, FieldValues>; defaults: FieldValues; filters?: FilterDef[]; manage: string[]; exportName: string;
  searchHint?: string; toInput?: (v: FieldValues) => unknown; fromRow?: (r: Row) => FieldValues; toolbar?: ReactNode; rowActions?: (r: Row) => ReactNode; details?: (r: Row) => [string, ReactNode][]; detailExtra?: (r: Row) => ReactNode; noDelete?: (r: Row) => boolean; noEdit?: (r: Row) => boolean;
}

/** Puts the server's messages under the right fields. Returns true when every message found a place. */
export function applyServerErrors(e: unknown, setError: (n: string, e: { message: string }) => void, known: string[]): boolean {
  if (!(e instanceof ApiError) || !e.errors) return false;
  let all = true;
  for (const [k, m] of Object.entries(e.errors)) { if (known.includes(k)) setError(k, { message: m[0] }); else { all = false; toast.error(m[0]); } }
  return all || Object.keys(e.errors).length > 0;
}

/** One screen for every master: list, view, add, edit, delete and export. */
export function CrudPage(p: Props) {
  const { can } = useSession();
  const qc = useQueryClient();
  const [editing, setEditing] = useState<Row | 'new' | null>(null);
  const [viewing, setViewing] = useState<Row | null>(null);
  const [ask, setAsk] = useState<Ask | null>(null);
  const [saving, setSaving] = useState(false);
  const f = useForm<FieldValues>({ resolver: zodResolver(p.schema), defaultValues: p.defaults });
  const values = f.watch();
  const write = can(...p.manage);
  const open = (r: Row | 'new') => {
    setViewing(null);
    const base: FieldValues = {};
    if (r !== 'new') for (const k of Object.keys(p.defaults)) base[k] = r[k] ?? p.defaults[k];
    f.reset(r === 'new' ? p.defaults : p.fromRow ? { ...base, ...p.fromRow(r) } : base);
    setEditing(r);
  };
  const save = f.handleSubmit(async (v) => {
    setSaving(true);
    // Empty choices are sent as "no value".
    const clean = Object.fromEntries(Object.entries(v).map(([k, x]) => [k, x === '' ? null : x]));
    const input = { ...((p.toInput ? p.toInput(clean) : clean) as object), ...(editing !== 'new' && editing ? { version: editing.version } : {}) };
    try {
      if (editing === 'new') await api.post(p.url, input); else await api.put(`${p.url}/${editing!.id}`, input);
      toast.success(`${p.singular} saved`); setEditing(null);
      await qc.invalidateQueries();
    } catch (e) { if (!applyServerErrors(e, f.setError, p.fields.map((x) => x.name))) toast.error((e as Error).message); } finally { setSaving(false); }
  });
  const remove = (r: Row) => setAsk({ title: `Delete this ${p.singular.toLowerCase()}?`, message: `"${r.name ?? r.fullName ?? r.code}" will be removed from all lists.`, confirm: 'Delete', danger: true, run: async () => { await api.del(`${p.url}/${r.id}`); toast.success('Deleted'); setViewing(null); await qc.invalidateQueries(); } });
  const err = (n: string) => f.formState.errors[n]?.message as string | undefined;
  return (
    <>
      <PageHeader title={p.title} subtitle={p.subtitle} crumbs={p.crumbs ?? [{ label: 'Masters' }]} actions={<>{p.toolbar}{write && <Button variant="primary" icon={<Plus className="size-4" />} onClick={() => open('new')}>Add {p.singular.toLowerCase()}</Button>}</>} />
      <DataTable<Row> url={p.url} columns={p.columns} filters={p.filters} exportName={p.exportName} searchHint={p.searchHint} onRow={setViewing} inUrl
        actions={(r) => <>
          {p.rowActions?.(r)}
          <Button size="sm" variant="ghost" aria-label="View" title="View" onClick={() => setViewing(r)}><Eye className="size-4" /></Button>
          {write && !p.noEdit?.(r) && <Button size="sm" variant="ghost" aria-label="Edit" title="Edit" onClick={() => open(r)}><Pencil className="size-4" /></Button>}
          {write && !p.noDelete?.(r) && <Button size="sm" variant="ghost" aria-label="Delete" title="Delete" onClick={() => remove(r)}><Trash2 className="size-4" /></Button>}
        </>} />
      <Drawer open={!!viewing} onClose={() => setViewing(null)} title={String(viewing?.name ?? viewing?.fullName ?? '')} subtitle={p.singular}
        footer={viewing && write && !p.noEdit?.(viewing) ? <Button variant="primary" icon={<Pencil className="size-4" />} onClick={() => open(viewing)}>Edit</Button> : undefined}>
        {viewing && <><Dl items={p.details ? p.details(viewing) : p.columns.map((c) => [c.header, c.render ? c.render(viewing) : String(viewing[c.key] ?? '–')])} />{p.detailExtra?.(viewing)}</>}
      </Drawer>
      <FormDrawer open={!!editing} onClose={() => setEditing(null)} title={`${editing === 'new' ? 'Add' : 'Edit'} ${p.singular.toLowerCase()}`} onSubmit={save} submitting={saving}>
        <div className="grid grid-cols-2 gap-4">
          {p.fields.filter((x) => !x.show || x.show(values)).map((x) => {
            const id = 'f-' + x.name, opts = x.optionsFor ? x.optionsFor(values) : x.options ?? [], invalid = !!err(x.name);
            return (
              <Field key={x.name} label={x.type === 'check' ? '' : x.label} htmlFor={id} error={err(x.name)} hint={x.hint} optional={x.optional} className={x.half ? 'col-span-1' : 'col-span-2'}>
                {x.type === 'select' ? <Controller control={f.control} name={x.name} render={({ field }) => <Select id={id} aria-invalid={invalid} {...field} value={field.value ?? ''}><option value="">Choose…</option>{opts.map((o) => <option key={o.value} value={o.value}>{o.label}</option>)}</Select>} />
                  : x.type === 'multi' ? <Controller control={f.control} name={x.name} render={({ field }) => <MultiCheck label={x.label} options={opts.map((o) => ({ id: o.value, label: o.label }))} value={field.value ?? []} onChange={field.onChange} />} />
                  : x.type === 'check' ? <Check id={id} label={x.label} {...f.register(x.name)} />
                  : x.type === 'textarea' ? <Textarea id={id} aria-invalid={invalid} {...f.register(x.name)} />
                  : <Input id={id} aria-invalid={invalid} type={x.type ?? 'text'} step={x.type === 'number' ? 'any' : undefined} autoComplete={x.type === 'password' ? 'new-password' : 'off'} {...f.register(x.name)} />}
              </Field>
            );
          })}
        </div>
      </FormDrawer>
      <ConfirmDialog ask={ask} onClose={() => setAsk(null)} />
    </>
  );
}
/** Loads every record of a master as a drop-down list. */
export function useOptions(url: string, label: (r: Row) => string = (r) => String(r.name), sort = ''): { rows: Row[]; options: Opt[] } {
  const q = useQuery({ queryKey: ['options', url, sort], queryFn: () => api.get<Paged<Row>>(`${url}${url.includes('?') ? '&' : '?'}pageSize=200${sort ? `&sort=${sort}` : ''}`), staleTime: 60_000 });
  const rows = q.data?.items ?? [];
  return { rows, options: rows.filter((r) => r.isActive !== false).map((r) => ({ value: r.id, label: label(r) })) };
}
export const activeCol: Column<Row> = { key: 'isActive', header: 'Status', render: (r) => <Badge value={r.isActive ? 'Active' : 'Inactive'} /> };
export const activeFilter: FilterDef = { key: 'isActive', label: 'Status', options: [{ value: 'true', label: 'Active' }, { value: 'false', label: 'Inactive' }] };
