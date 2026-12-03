import { useState, type ReactNode } from 'react';
import { Bar, BarChart, CartesianGrid, Cell, LabelList, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { BarChart3, Table2 } from 'lucide-react';
import { useSession } from '../lib/session';
import { series, subjectColor } from '../lib/chart';
import { cx, fmtNum } from '../lib/format';
import { Card, Empty, Skeleton } from './ui';

export interface Pt { label: string; value: number; value2?: number | null; color?: string | null }
const axis = { stroke: 'var(--muted)', fontSize: 11, tickLine: false, axisLine: false } as const;
const tip = { contentStyle: { background: 'var(--surface)', border: '1px solid var(--line)', borderRadius: 8, color: 'var(--ink)', fontSize: 12 }, itemStyle: { color: 'var(--ink)' }, labelStyle: { color: 'var(--muted)' }, cursor: { fill: 'var(--soft)' } };

/** Every chart has a table view, so the numbers are readable without the picture. */
export function ChartCard({ title, subtitle, rows, names, loading, children, className, height = 250 }: { title: string; subtitle?: string; rows: Pt[]; names: [string, string?]; loading?: boolean; children: ReactNode; className?: string; height?: number }) {
  const [table, setTable] = useState(false);
  return (
    <Card className={cx('p-4', className)}>
      <div className="mb-3 flex items-start justify-between gap-3">
        <div><h3 className="text-sm font-semibold">{title}</h3>{subtitle && <p className="text-xs text-muted">{subtitle}</p>}</div>
        {rows.length > 0 && <button type="button" onClick={() => setTable(!table)} aria-label={table ? 'Show chart' : 'Show table'} title={table ? 'Show chart' : 'Show table'} className="rounded-lg p-1.5 text-muted hover:bg-soft">{table ? <BarChart3 className="size-4" /> : <Table2 className="size-4" />}</button>}
      </div>
      <div style={{ height }} className={cx(table && 'scroll-thin overflow-auto')} role="figure" aria-label={title}>
        {loading ? <Skeleton className="h-full w-full" /> : rows.length === 0 ? <Empty title="No data yet" /> : table
          ? <table className="w-full text-sm"><thead><tr className="text-left text-xs text-muted"><th className="py-1" /><th className="text-right">{names[0]}</th>{names[1] && <th className="text-right">{names[1]}</th>}</tr></thead><tbody>{rows.map((r) => <tr key={r.label} className="border-t border-line"><td className="py-1.5">{r.label}</td><td className="num text-right">{fmtNum(r.value)}</td>{names[1] && <td className="num text-right">{fmtNum(r.value2)}</td>}</tr>)}</tbody></table>
          : children}
      </div>
    </Card>
  );
}
/** Horizontal bars: good for long names. The value is written at the end of each bar. */
export function HBars({ rows, unit = '', bySubject, max }: { rows: Pt[]; unit?: string; bySubject?: boolean; max?: number }) {
  const { dark } = useSession();
  const one = series(dark)[0];
  return (
    <ResponsiveContainer width="100%" height="100%">
      <BarChart data={rows} layout="vertical" margin={{ left: 8, right: 44, top: 4, bottom: 4 }}>
        <XAxis type="number" hide domain={[(m: number) => Math.min(0, m), max ?? 'auto']} /><YAxis type="category" dataKey="label" width={125} {...axis} />
        <Tooltip {...tip} formatter={(v) => [fmtNum(Number(v)) + unit, '']} separator="" />
        <Bar dataKey="value" radius={[0, 4, 4, 0]} maxBarSize={18} isAnimationActive={false}>
          {rows.map((r) => <Cell key={r.label} fill={bySubject ? subjectColor(r.color, dark) : one} />)}
          <LabelList dataKey="value" position="right" formatter={(v) => fmtNum(Number(v), 1) + unit} fill="var(--ink)" fontSize={11} />
        </Bar>
      </BarChart>
    </ResponsiveContainer>
  );
}
export function VBars({ rows, name }: { rows: Pt[]; name: string }) {
  const { dark } = useSession();
  return (
    <ResponsiveContainer width="100%" height="100%">
      <BarChart data={rows} margin={{ left: -18, right: 8, top: 8 }}>
        <CartesianGrid vertical={false} stroke="var(--line)" /><XAxis dataKey="label" {...axis} interval="preserveStartEnd" /><YAxis allowDecimals={false} {...axis} />
        <Tooltip {...tip} formatter={(v) => [fmtNum(Number(v)), name]} /><Bar dataKey="value" fill={series(dark)[0]} radius={[4, 4, 0, 0]} maxBarSize={30} isAnimationActive={false} />
      </BarChart>
    </ResponsiveContainer>
  );
}
export function Lines({ rows, names, unit = '%' }: { rows: Pt[]; names: [string, string?]; unit?: string }) {
  const { dark } = useSession();
  const c = series(dark);
  return (
    <ResponsiveContainer width="100%" height="100%">
      <LineChart data={rows} margin={{ left: -14, right: 16, top: 8 }}>
        <CartesianGrid vertical={false} stroke="var(--line)" /><XAxis dataKey="label" {...axis} interval="preserveStartEnd" tickFormatter={(v: string) => v.length > 14 ? v.slice(0, 13) + '…' : v} /><YAxis {...axis} unit={unit} domain={[(m: number) => Math.min(0, Math.floor(m)), 100]} />
        <Tooltip {...tip} cursor={{ stroke: 'var(--muted)' }} formatter={(v, n) => [fmtNum(Number(v)) + unit, n]} />
        {names[1] && <Legend wrapperStyle={{ fontSize: 12 }} formatter={(v) => <span style={{ color: 'var(--ink)' }}>{v}</span>} />}
        <Line dataKey="value" name={names[0]} stroke={c[0]} strokeWidth={2} dot={{ r: 4, fill: c[0], stroke: 'var(--surface)', strokeWidth: 2 }} isAnimationActive={false} />
        {names[1] && <Line dataKey="value2" name={names[1]} stroke={c[1]} strokeWidth={2} strokeDasharray="5 4" dot={{ r: 4, strokeDasharray: '0', fill: c[1], stroke: 'var(--surface)', strokeWidth: 2 }} isAnimationActive={false} />}
      </LineChart>
    </ResponsiveContainer>
  );
}
