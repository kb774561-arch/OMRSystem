import { useEffect, useState } from 'react';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus, Unlock } from 'lucide-react';
import { toast } from 'sonner';
import { z } from 'zod';
import { api, type Paged } from '../lib/api';
import { fmtTime } from '../lib/format';
import { CrudPage, activeCol, activeFilter, useOptions, type Row } from '../components/CrudPage';
import { DataTable } from '../components/DataTable';
import { Badge, Button, Card, Check, ErrorBox, Field, FormDrawer, Input, Loading, PageHeader, Select, Textarea, ConfirmDialog, type Ask } from '../components/ui';

export function Users() {
  const qc = useQueryClient();
  const roles = useQuery({ queryKey: ['role-options'], queryFn: () => api.get<{ id: string; code: string; name: string }[]>('/roles/options') });
  const teachers = useOptions('/teachers'), students = useOptions('/students?f_isActive=true', (s) => `${s.rollNumber} ${s.fullName}`, 'rollNumber');
  const code = (v: Record<string, unknown>) => roles.data?.find((r) => r.id === v.roleId)?.code;
  const roleOpts = (roles.data ?? []).map((r) => ({ value: r.id, label: r.name }));
  return (
    <CrudPage title="Users" singular="User" url="/users" crumbs={[{ label: 'Administration' }]} exportName="users" manage={['users.manage']} filters={[{ key: 'roleId', label: 'Role', options: roleOpts }, activeFilter]} defaults={{ userName: '', fullName: '', email: '', phone: '', roleId: '', teacherId: '', studentId: '', password: '', isActive: true }}
      schema={z.object({ userName: z.string().regex(/^[A-Za-z0-9._-]{3,50}$/, 'Use 3 to 50 letters, numbers, . _ or -'), fullName: z.string().trim().min(1, 'Enter the name'), email: z.union([z.literal(''), z.email('Enter a valid email')]).nullish(), phone: z.string().nullish(), roleId: z.string().min(1, 'Select a role'), teacherId: z.string().nullish(), studentId: z.string().nullish(), isActive: z.boolean(), password: z.union([z.literal(''), z.string().min(8, 'Use at least 8 characters').regex(/[A-Z]/, 'Add a capital letter').regex(/[a-z]/, 'Add a small letter').regex(/[0-9]/, 'Add a number')]).nullish() }) as never}
      columns={[{ key: 'userName', header: 'User name', filter: 'text', render: (r) => <b>{String(r.userName)}</b> }, { key: 'fullName', header: 'Name', filter: 'text' }, { key: 'roleName', header: 'Role' }, { key: 'email', header: 'Email', filter: 'text' }, { key: 'lastLoginAt', header: 'Last sign-in', render: (r) => fmtTime(r.lastLoginAt as string) }, { key: 'isLocked', header: 'Locked', sort: false, render: (r) => r.isLocked ? <Badge value="Locked" tone="bad" /> : '–' }, activeCol]}
      rowActions={(r: Row) => r.isLocked ? <Button size="sm" variant="ghost" aria-label="Unlock" title="Unlock" onClick={async () => { await api.post(`/users/${r.id}/unlock`); toast.success('Unlocked'); await qc.invalidateQueries(); }}><Unlock className="size-4" /></Button> : null}
      fields={[{ name: 'userName', label: 'User name', half: true }, { name: 'fullName', label: 'Full name', half: true }, { name: 'email', label: 'Email', half: true, optional: true, hint: 'Needed for “Forgot password”' }, { name: 'phone', label: 'Phone', half: true, optional: true }, { name: 'roleId', label: 'Role', type: 'select', options: roleOpts }, { name: 'teacherId', label: 'Teacher record', type: 'select', options: teachers.options, show: (v) => code(v) === 'TEACHER' }, { name: 'studentId', label: 'Student record', type: 'select', options: students.options, show: (v) => code(v) === 'STUDENT' }, { name: 'password', label: 'Password', type: 'password', hint: 'Fill in for a new user, or to reset the password. The user must change it at the next sign-in.' }, { name: 'isActive', label: 'Active', type: 'check' }]} />
  );
}

interface Perm { code: string; module: string; name: string }
interface Role { id: string; version: number; code: string; name: string; description?: string; isSystem: boolean; isActive: boolean; userCount: number; permissions: string[] }
const usePerms = () => useQuery({ queryKey: ['perms'], queryFn: () => api.get<Perm[]>('/permissions') });
/** The permission matrix: one row per permission, one column per role. */
export function Roles() {
  const qc = useQueryClient();
  const perms = usePerms(), roles = useQuery({ queryKey: ['roles'], queryFn: async () => (await api.get<Paged<Role>>('/roles?pageSize=100')).items });
  const [draft, setDraft] = useState<Record<string, string[]>>({});
  const [busy, setBusy] = useState(false);
  const [open, setOpen] = useState<Role | 'new' | null>(null);
  const [v, setV] = useState({ code: '', name: '', description: '' });
  const [error, setError] = useState('');
  const [ask, setAsk] = useState<Ask | null>(null);
  useEffect(() => { if (roles.data) setDraft(Object.fromEntries(roles.data.map((r) => [r.id, r.permissions]))); }, [roles.data]);
  if (perms.isError || roles.isError) return <ErrorBox error={perms.error ?? roles.error} />;
  if (!perms.data || !roles.data) return <Loading />;
  const list = [...roles.data].sort((a, b) => ['OWNER', 'HEAD', 'TEACHER', 'HELPER', 'STUDENT'].indexOf(a.code) - ['OWNER', 'HEAD', 'TEACHER', 'HELPER', 'STUDENT'].indexOf(b.code));
  const changed = list.filter((r) => [...(draft[r.id] ?? [])].sort().join() !== [...r.permissions].sort().join());
  const save = async () => { setBusy(true); try { for (const r of changed) await api.put(`/roles/${r.id}`, { code: r.code, name: r.name, description: r.description, isActive: r.isActive, permissions: draft[r.id], version: r.version }); toast.success('Permissions saved'); } catch (e) { toast.error((e as Error).message); } finally { setBusy(false); await qc.invalidateQueries(); } };
  const saveRole = async () => { try { if (open === 'new') await api.post('/roles', { ...v, isActive: true, permissions: ['dashboard.view'] }); else { const r = open as Role; await api.put(`/roles/${r.id}`, { ...v, isActive: r.isActive, permissions: r.permissions, version: r.version }); } setOpen(null); await qc.invalidateQueries(); } catch (e) { const er = (e as { errors?: Record<string, string[]> }).errors; setError(er ? Object.values(er)[0][0] : (e as Error).message); } };
  const modules = [...new Set(perms.data.map((p) => p.module))];
  const edit = (r: Role | 'new') => { setError(''); setV(r === 'new' ? { code: '', name: '', description: '' } : { code: r.code, name: r.name, description: r.description ?? '' }); setOpen(r); };
  return (
    <>
      <PageHeader title="Roles and permissions" subtitle="The server checks these on every request. Changes work at once." crumbs={[{ label: 'Administration' }]} actions={<><Button icon={<Plus className="size-4" />} onClick={() => edit('new')}>Add role</Button><Button variant="primary" loading={busy} disabled={!changed.length} onClick={save}>Save changes{changed.length > 0 && ` (${changed.length})`}</Button></>} />
      <Card className="scroll-thin max-h-[75vh] overflow-auto"><table className="w-full min-w-[900px] border-separate border-spacing-0 text-sm" aria-label="Permission matrix">
        <thead><tr><th className="sticky top-0 left-0 z-20 border-b border-line bg-soft px-4 py-2 text-left text-xs text-muted uppercase">Permission</th>{list.map((r) => <th key={r.id} className="sticky top-0 z-10 border-b border-line bg-soft px-3 py-2 text-xs"><button type="button" className="font-semibold hover:text-link" onClick={() => edit(r)}>{r.name}</button><span className="block font-normal text-muted">{r.userCount} user(s)</span>{!r.isSystem && <button type="button" className="text-accent hover:underline dark:text-red-400" onClick={() => setAsk({ title: 'Delete this role?', message: r.name, danger: true, confirm: 'Delete', run: async () => { await api.del(`/roles/${r.id}`); await qc.invalidateQueries(); } })}>delete</button>}</th>)}</tr></thead>
        {modules.map((m) => <tbody key={m}><tr><th colSpan={list.length + 1} className="bg-tint px-4 py-1.5 text-left text-xs font-semibold">{m}</th></tr>{perms.data.filter((p) => p.module === m).map((p) => <tr key={p.code} className="hover:bg-soft/60"><th scope="row" className="sticky left-0 border-b border-line/60 bg-surface px-4 py-1.5 text-left font-normal">{p.name}<span className="ml-2 font-mono text-[10px] text-muted">{p.code}</span></th>{list.map((r) => <td key={r.id} className="border-b border-line/60 text-center"><Check label="" aria-label={`${r.name}: ${p.name}`} disabled={r.code === 'OWNER'} checked={draft[r.id]?.includes(p.code) ?? false} onChange={(e) => setDraft({ ...draft, [r.id]: e.target.checked ? [...draft[r.id], p.code] : draft[r.id].filter((x) => x !== p.code) })} /></td>)}</tr>)}</tbody>)}
      </table></Card>
      <FormDrawer open={!!open} onClose={() => setOpen(null)} title={open === 'new' ? 'Add role' : 'Edit role'} onSubmit={saveRole}>
        <Field label="Code" htmlFor="rc" error={error}><Input id="rc" value={v.code} disabled={open !== 'new'} onChange={(e) => setV({ ...v, code: e.target.value })} /></Field><Field label="Name" htmlFor="rn"><Input id="rn" value={v.name} onChange={(e) => setV({ ...v, name: e.target.value })} /></Field><Field label="Description" htmlFor="rd" optional><Textarea id="rd" value={v.description} onChange={(e) => setV({ ...v, description: e.target.value })} /></Field>
      </FormDrawer>
      <ConfirmDialog ask={ask} onClose={() => setAsk(null)} />
    </>
  );
}
export function Permissions() {
  const q = usePerms();
  const [s, setS] = useState('');
  if (q.isError) return <ErrorBox error={q.error} />;
  if (!q.data) return <Loading />;
  const list = q.data.filter((p) => `${p.code} ${p.module} ${p.name}`.toLowerCase().includes(s.toLowerCase()));
  return <><PageHeader title="Permission list" subtitle="These are built into the program. Give them to roles on the Roles page." crumbs={[{ label: 'Administration' }]} /><Input className="mb-3 !w-72" placeholder="Search…" aria-label="Search permissions" value={s} onChange={(e) => setS(e.target.value)} /><Card className="overflow-x-auto"><table className="w-full text-sm"><thead className="bg-soft text-left text-xs text-muted uppercase"><tr><th className="px-4 py-2.5">Module</th><th>Permission</th><th>Code</th></tr></thead><tbody>{list.map((p) => <tr key={p.code} className="border-t border-line"><td className="px-4 py-2">{p.module}</td><td>{p.name}</td><td className="font-mono text-xs">{p.code}</td></tr>)}</tbody></table></Card></>;
}
interface Audit { id: string; at: string; userName: string; action: string; entityType: string; entityId?: string; summary?: string; changes?: string; ipAddress?: string }
export function AuditLog() {
  const [v, setV] = useState<Audit | null>(null);
  return (
    <>
      <PageHeader title="Audit log" subtitle="Who did what, and when. It cannot be edited here." crumbs={[{ label: 'Administration' }]} />
      <DataTable<Audit> url="/audit-logs" inUrl exportName="audit-log" onRow={setV} pageSize={50} searchHint="User, action or summary" columns={[{ key: 'at', header: 'Time', filter: 'date', render: (r) => <span className="whitespace-nowrap">{fmtTime(r.at)}</span> }, { key: 'userName', header: 'User', filter: 'text' }, { key: 'action', header: 'Action', filter: 'text', render: (r) => <Badge value={r.action} tone="info" /> }, { key: 'entityType', header: 'Record', filter: 'text' }, { key: 'summary', header: 'Summary', sort: false, render: (r) => <span className="line-clamp-2 block max-w-xl">{r.summary ?? '–'}</span> }, { key: 'ipAddress', header: 'IP address' }]} />
      <FormDrawer open={!!v} onClose={() => setV(null)} onSubmit={() => setV(null)} submitLabel="Close" title={v?.action ?? ''} subtitle={v ? `${v.userName}, ${fmtTime(v.at)}` : undefined}>{v && <><p className="text-sm">{v.summary}</p><p className="text-xs text-muted">{v.entityType} {v.entityId}</p>{v.changes && <pre className="overflow-x-auto rounded-lg bg-soft p-3 text-xs whitespace-pre-wrap">{JSON.stringify(JSON.parse(v.changes), null, 2)}</pre>}</>}</FormDrawer>
    </>
  );
}
interface Setting { id: string; key: string; value: string; group: string; label: string; dataType: string; version: number }
export function Settings() {
  const qc = useQueryClient();
  const q = useQuery({ queryKey: ['settings'], queryFn: () => api.get<Setting[]>('/settings') });
  const [v, setV] = useState<Record<string, string>>({});
  const [busy, setBusy] = useState(false);
  if (q.isError) return <ErrorBox error={q.error} />;
  if (!q.data) return <Loading />;
  const changed = q.data.filter((s) => v[s.id] !== undefined && v[s.id] !== s.value);
  const save = async () => { setBusy(true); try { for (const s of changed) await api.put(`/settings/${s.id}`, { value: v[s.id], version: s.version }); toast.success('Settings saved'); setV({}); } catch (e) { toast.error((e as Error).message); } finally { setBusy(false); await qc.invalidateQueries(); } };
  return (
    <>
      <PageHeader title="Settings" crumbs={[{ label: 'Administration' }]} actions={<Button variant="primary" loading={busy} disabled={!changed.length} onClick={save}>Save changes</Button>} />
      <div className="grid gap-4 lg:grid-cols-2">{[...new Set(q.data.map((s) => s.group))].map((g) => <Card key={g} className="space-y-4 p-5"><h2 className="text-sm font-semibold">{g}</h2>{q.data.filter((s) => s.group === g).map((s) => { const val = v[s.id] ?? s.value, set = (x: string) => setV({ ...v, [s.id]: x }); return <Field key={s.id} label={s.label} htmlFor={s.id}>{s.dataType === 'bool' ? <Select id={s.id} value={val} onChange={(e) => set(e.target.value)}><option value="true">Yes</option><option value="false">No</option></Select> : s.dataType === 'text' ? <Textarea id={s.id} rows={5} value={val} onChange={(e) => set(e.target.value)} /> : <Input id={s.id} type={s.dataType === 'int' ? 'number' : 'text'} value={val} onChange={(e) => set(e.target.value)} />}</Field>; })}</Card>)}</div>
    </>
  );
}
