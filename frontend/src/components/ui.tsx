import { useEffect, useId, useRef, useState, type ButtonHTMLAttributes, type InputHTMLAttributes, type ReactNode, type Ref, type SelectHTMLAttributes, type TextareaHTMLAttributes } from 'react';
import { createPortal } from 'react-dom';
import { Link } from 'react-router-dom';
import { AlertTriangle, ChevronRight, Home, Inbox, Loader2, X, type LucideIcon } from 'lucide-react';
import { cx, words } from '../lib/format';

/* ---------- buttons ---------- */
const VARIANT = {
  primary: 'bg-brand-600 text-white hover:bg-brand-700 shadow-sm',
  secondary: 'bg-surface text-ink border border-line hover:bg-soft',
  ghost: 'text-muted hover:bg-soft hover:text-ink',
  danger: 'bg-accent text-white hover:brightness-90',
};
interface BtnProps extends ButtonHTMLAttributes<HTMLButtonElement> { variant?: keyof typeof VARIANT; size?: 'sm' | 'md'; loading?: boolean; icon?: ReactNode }
export function Button({ variant = 'secondary', size = 'md', loading, icon, children, className, disabled, type = 'button', ...rest }: BtnProps) {
  return (
    <button type={type} disabled={disabled || loading} {...rest}
      className={cx('inline-flex items-center justify-center gap-2 rounded-lg font-medium whitespace-nowrap transition active:scale-[0.98] disabled:opacity-55 disabled:pointer-events-none', size === 'sm' ? 'h-8 px-2.5 text-xs' : 'h-9 px-3.5 text-sm', VARIANT[variant], className)}>
      {loading ? <Loader2 className="size-4 animate-spin" aria-hidden /> : icon}{children}
    </button>
  );
}

/* ---------- fields ---------- */
export const inputCls = 'h-9 w-full rounded-lg border border-line bg-surface px-3 text-sm text-ink placeholder:text-muted/70 transition focus:border-brand-500 focus:outline-none focus:ring-2 focus:ring-brand-400/30 disabled:opacity-60 aria-[invalid=true]:border-accent';
export function Field({ label, error, hint, optional, children, htmlFor, className }: { label: string; error?: string; hint?: string; optional?: boolean; children: ReactNode; htmlFor?: string; className?: string }) {
  return (
    <div className={cx('space-y-1.5', className)}>
      <label htmlFor={htmlFor} className="flex items-center gap-1.5 text-xs font-semibold">{label}{optional && <span className="font-normal text-muted">(optional)</span>}</label>
      {children}
      {hint && !error && <p className="text-xs text-muted">{hint}</p>}
      {error && <p role="alert" className="text-xs font-medium text-accent dark:text-red-400">{error}</p>}
    </div>
  );
}
type WithRef<T, E> = T & { ref?: Ref<E> };
export const Input = ({ className, ...p }: WithRef<InputHTMLAttributes<HTMLInputElement>, HTMLInputElement>) => <input className={cx(inputCls, className)} {...p} />;
export const Select = ({ className, ...p }: WithRef<SelectHTMLAttributes<HTMLSelectElement>, HTMLSelectElement>) => <select className={cx(inputCls, 'pr-8', className)} {...p} />;
export const Textarea = ({ className, ...p }: WithRef<TextareaHTMLAttributes<HTMLTextAreaElement>, HTMLTextAreaElement>) => <textarea className={cx(inputCls, 'h-auto min-h-20 py-2', className)} {...p} />;
export function Check({ label, className, ...p }: WithRef<InputHTMLAttributes<HTMLInputElement>, HTMLInputElement> & { label: ReactNode }) {
  return <label className={cx('inline-flex cursor-pointer items-center gap-2 text-sm', className)}><input type="checkbox" className="size-4 accent-brand-600" {...p} />{label}</label>;
}
export function MultiCheck({ options, value, onChange, label }: { options: { id: string; label: string }[]; value: string[]; onChange: (v: string[]) => void; label: string }) {
  if (options.length === 0) return <p className="text-xs text-muted">Nothing to choose yet.</p>;
  return (
    <div role="group" aria-label={label} className="scroll-thin flex max-h-40 flex-wrap gap-2 overflow-y-auto rounded-lg border border-line p-2">
      {options.map((o) => {
        const on = value.includes(o.id);
        return <label key={o.id} className={cx('cursor-pointer rounded-full border px-3 py-1 text-xs transition has-focus-visible:ring-2 has-focus-visible:ring-brand-400', on ? 'border-brand-600 bg-brand-600 text-white' : 'border-line hover:bg-soft')}><input type="checkbox" className="sr-only" checked={on} onChange={() => onChange(on ? value.filter((x) => x !== o.id) : [...value, o.id])} />{o.label}</label>;
      })}
    </div>
  );
}

/* ---------- overlays ---------- */
const FOCUSABLE = 'a[href],button:not([disabled]),input:not([disabled]),select:not([disabled]),textarea:not([disabled]),[tabindex]:not([tabindex="-1"])';
/** Escape closes it, Tab stays inside it, and focus returns where it was. */
export function Overlay({ open, onClose, labelId, children, side = 'right', wide }: { open: boolean; onClose: () => void; labelId: string; children: ReactNode; side?: 'right' | 'center'; wide?: boolean }) {
  const panel = useRef<HTMLDivElement>(null);
  const close = useRef(onClose);
  close.current = onClose;
  useEffect(() => {
    if (!open) return;
    const prev = document.activeElement as HTMLElement | null;
    document.body.style.overflow = 'hidden';
    (panel.current?.querySelector<HTMLElement>('[data-autofocus],input:not([type=hidden]):not([disabled]),select,textarea') ?? panel.current?.querySelector<HTMLElement>(FOCUSABLE))?.focus();
    const key = (e: KeyboardEvent) => {
      const top = [...document.querySelectorAll('[role=dialog]')].at(-1);
      if (top !== panel.current) return;
      if (e.key === 'Escape') { e.stopPropagation(); close.current(); return; }
      if (e.key !== 'Tab' || !panel.current) return;
      const els = [...panel.current.querySelectorAll<HTMLElement>(FOCUSABLE)].filter((x) => x.offsetParent !== null);
      if (!els.length) return;
      if (e.shiftKey && document.activeElement === els[0]) { e.preventDefault(); els.at(-1)!.focus(); }
      else if (!e.shiftKey && document.activeElement === els.at(-1)) { e.preventDefault(); els[0].focus(); }
    };
    document.addEventListener('keydown', key);
    return () => { document.removeEventListener('keydown', key); document.body.style.overflow = ''; prev?.focus(); };
  }, [open]);
  if (!open) return null;
  return createPortal(
    <div className={cx('fixed inset-0 z-50 flex', side === 'right' ? 'justify-end' : 'items-center justify-center p-4')}>
      <div className="absolute inset-0 animate-fade-in bg-slate-950/50" onClick={onClose} aria-hidden />
      <div ref={panel} role="dialog" aria-modal="true" aria-labelledby={labelId}
        className={side === 'right' ? cx('relative flex h-full w-full animate-slide-in flex-col bg-surface shadow-2xl', wide ? 'max-w-4xl' : 'max-w-xl') : cx('relative max-h-[90vh] w-full animate-pop overflow-y-auto rounded-xl bg-surface shadow-2xl', wide ? 'max-w-3xl' : 'max-w-md')}>{children}</div>
    </div>, document.body);
}
export function Drawer({ open, onClose, title, subtitle, children, footer, wide }: { open: boolean; onClose: () => void; title: string; subtitle?: string; children: ReactNode; footer?: ReactNode; wide?: boolean }) {
  const id = useId();
  return (
    <Overlay open={open} onClose={onClose} labelId={id} wide={wide}>
      <div className="flex items-start justify-between gap-4 border-b border-line px-6 py-4">
        <div className="min-w-0"><h2 id={id} className="truncate text-base font-semibold">{title}</h2>{subtitle && <p className="mt-0.5 text-xs text-muted">{subtitle}</p>}</div>
        <button type="button" onClick={onClose} aria-label="Close" className="-mr-2 rounded-lg p-2 text-muted hover:bg-soft"><X className="size-4" /></button>
      </div>
      <div className="scroll-thin flex-1 overflow-y-auto px-6 py-5">{children}</div>
      {footer && <div className="flex justify-end gap-2 border-t border-line bg-soft/60 px-6 py-3">{footer}</div>}
    </Overlay>
  );
}
export function FormDrawer({ open, onClose, title, subtitle, children, onSubmit, submitting, submitLabel = 'Save', wide, extra }: { open: boolean; onClose: () => void; title: string; subtitle?: string; children: ReactNode; onSubmit: () => void; submitting?: boolean; submitLabel?: string; wide?: boolean; extra?: ReactNode }) {
  const id = useId();
  return (
    <Drawer open={open} onClose={onClose} title={title} subtitle={subtitle} wide={wide}
      footer={<>{extra}<Button onClick={onClose}>Cancel</Button><Button type="submit" form={id} variant="primary" loading={submitting}>{submitLabel}</Button></>}>
      <form id={id} noValidate className="space-y-4" onSubmit={(e) => { e.preventDefault(); onSubmit(); }}>{children}</form>
    </Drawer>
  );
}
export interface Ask { title: string; message: string; confirm?: string; danger?: boolean; reason?: boolean; run: (reason: string) => Promise<unknown> }
/** Asks before an important action. It can also collect the reason that goes into the audit log. */
export function ConfirmDialog({ ask, onClose }: { ask: Ask | null; onClose: () => void }) {
  const id = useId();
  const [reason, setReason] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  useEffect(() => { setReason(''); setError(''); setBusy(false); }, [ask]);
  if (!ask) return null;
  const go = async () => {
    if (ask.reason && !reason.trim()) { setError('Give a reason.'); return; }
    setBusy(true); setError('');
    try { await ask.run(reason.trim()); onClose(); } catch (e) { setError((e as Error).message); setBusy(false); }
  };
  return (
    <Overlay open onClose={onClose} labelId={id} side="center">
      <div className="flex gap-4 p-6">
        <div className={cx('grid size-10 shrink-0 place-items-center rounded-full', ask.danger ? 'bg-red-100 text-accent dark:bg-red-950 dark:text-red-300' : 'bg-tint text-link')}><AlertTriangle className="size-5" aria-hidden /></div>
        <div className="min-w-0 flex-1">
          <h2 id={id} className="text-base font-semibold">{ask.title}</h2>
          <p className="mt-1 text-sm text-muted">{ask.message}</p>
          {ask.reason && <Field label="Reason" htmlFor={id + 'r'} className="mt-3"><Textarea id={id + 'r'} data-autofocus value={reason} onChange={(e) => setReason(e.target.value)} /></Field>}
          {error && <p role="alert" className="mt-2 text-sm font-medium text-accent dark:text-red-400">{error}</p>}
        </div>
      </div>
      <div className="flex justify-end gap-2 rounded-b-xl bg-soft px-6 py-3">
        <Button onClick={onClose}>Cancel</Button>
        <Button variant={ask.danger ? 'danger' : 'primary'} loading={busy} onClick={go}>{ask.confirm ?? 'Confirm'}</Button>
      </div>
    </Overlay>
  );
}

/* ---------- page pieces ---------- */
export interface Crumb { label: string; to?: string }
export function PageHeader({ title, subtitle, crumbs = [], actions, badge }: { title: string; subtitle?: string; crumbs?: Crumb[]; actions?: ReactNode; badge?: ReactNode }) {
  const all = [{ label: 'Home', to: '/' }, ...crumbs, { label: title }] as Crumb[];
  return (
    <header className="mb-5 space-y-2">
      <nav aria-label="Breadcrumb"><ol className="flex flex-wrap items-center gap-1 text-xs text-muted">
        {all.map((c, i) => <li key={i} className="flex items-center gap-1">{i === 0 && <Home className="size-3" aria-hidden />}{c.to && i < all.length - 1 ? <Link to={c.to} className="hover:text-link">{c.label}</Link> : <span aria-current={i === all.length - 1 ? 'page' : undefined} className={cx(i === all.length - 1 && 'font-medium text-ink')}>{c.label}</span>}{i < all.length - 1 && <ChevronRight className="size-3 opacity-50" aria-hidden />}</li>)}
      </ol></nav>
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div><div className="flex flex-wrap items-center gap-2.5"><h1 className="text-xl font-semibold tracking-tight sm:text-2xl">{title}</h1>{badge}</div>{subtitle && <p className="mt-0.5 text-sm text-muted">{subtitle}</p>}</div>
        {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
      </div>
    </header>
  );
}
export const Card = ({ children, className }: { children: ReactNode; className?: string }) => <div className={cx('rounded-xl border border-line bg-surface shadow-[0_1px_2px_rgba(15,23,42,0.04)]', className)}>{children}</div>;
export const Skeleton = ({ className }: { className?: string }) => <div className={cx('skeleton', className)} aria-hidden />;
export function Empty({ title, message, action, icon: Icon = Inbox }: { title: string; message?: string; action?: ReactNode; icon?: LucideIcon }) {
  return <div className="flex flex-col items-center justify-center gap-2 px-6 py-12 text-center"><div className="grid size-12 place-items-center rounded-full bg-soft text-muted"><Icon className="size-6" aria-hidden /></div><p className="text-sm font-semibold">{title}</p>{message && <p className="max-w-sm text-sm text-muted">{message}</p>}{action}</div>;
}
export function ErrorBox({ error, retry }: { error: unknown; retry?: () => void }) {
  return <Card className="p-2"><Empty icon={AlertTriangle} title="This could not be loaded" message={(error as Error)?.message} action={retry && <Button size="sm" onClick={retry}>Try again</Button>} /></Card>;
}
export const Loading = () => <div className="space-y-3" aria-label="Loading" role="status"><Skeleton className="h-8 w-64" /><Skeleton className="h-40 w-full" /><Skeleton className="h-40 w-full" /></div>;

const TONE: Record<string, string> = {
  good: 'bg-emerald-100 text-emerald-800 dark:bg-emerald-950 dark:text-emerald-300', warn: 'bg-amber-100 text-amber-900 dark:bg-amber-950 dark:text-amber-300', bad: 'bg-red-100 text-red-800 dark:bg-red-950 dark:text-red-300',
  info: 'bg-sky-100 text-sky-900 dark:bg-sky-950 dark:text-sky-300', plain: 'bg-slate-200 text-slate-700 dark:bg-slate-700 dark:text-slate-200',
};
const STATUS: Record<string, keyof typeof TONE> = {
  Draft: 'plain', Submitted: 'warn', Reviewed: 'info', Approved: 'info', Available: 'good', Rejected: 'bad', Retired: 'plain', Locked: 'info', Scanning: 'warn', Evaluated: 'warn', Verified: 'info', Published: 'good', Cancelled: 'bad', Active: 'good', Inactive: 'plain',
  Open: 'info', Processing: 'warn', Completed: 'good', Closed: 'plain', Queued: 'plain', Done: 'good', Failed: 'bad', Duplicate: 'plain', Processed: 'good', NeedsReview: 'warn', Superseded: 'plain', Generated: 'plain', Printed: 'info', Scanned: 'good', Void: 'bad', PendingApproval: 'warn', Applied: 'good',
  Answered: 'good', Blank: 'plain', Multiple: 'bad', Ambiguous: 'warn', Correct: 'good', Incorrect: 'bad', Unanswered: 'plain', Bonus: 'info', Easy: 'good', Medium: 'info', Hard: 'warn', Yes: 'good', No: 'plain',
};
export const Badge = ({ value, tone }: { value: string; tone?: keyof typeof TONE }) => <span className={cx('inline-flex items-center rounded-full px-2 py-0.5 text-[11px] font-semibold whitespace-nowrap', TONE[tone ?? STATUS[value] ?? 'plain'])}>{words(value)}</span>;

export function Tabs<T extends string>({ value, onChange, tabs }: { value: T; onChange: (v: T) => void; tabs: { id: T; label: string; count?: number }[] }) {
  return (
    <div role="tablist" className="mb-4 flex gap-1 overflow-x-auto overflow-y-hidden border-b border-line">
      {tabs.map((t) => <button key={t.id} role="tab" type="button" aria-selected={value === t.id} onClick={() => onChange(t.id)} className={cx('-mb-px border-b-2 px-4 py-2 text-sm font-medium whitespace-nowrap transition', value === t.id ? 'border-brand-600 text-link dark:border-brand-400' : 'border-transparent text-muted hover:text-ink')}>{t.label}{t.count != null && <span className="ml-1.5 rounded-full bg-soft px-1.5 py-0.5 text-[10px]">{t.count}</span>}</button>)}
    </div>
  );
}
export function Stat({ label, value, icon: Icon, to, hint }: { label: string; value: ReactNode; icon?: LucideIcon; to?: string; hint?: string }) {
  const inner = (
    <Card className={cx('h-full animate-rise p-4 transition', to && 'hover:-translate-y-0.5 hover:border-brand-400 hover:shadow-md')}>
      <div className="flex items-start justify-between gap-2"><p className="text-[13px] font-medium text-muted">{label}</p>{Icon && <span className="grid size-8 shrink-0 place-items-center rounded-lg bg-tint text-link"><Icon className="size-4" aria-hidden /></span>}</div>
      <p className="num mt-2 text-2xl font-semibold tracking-tight">{value}</p>{hint && <p className="text-xs text-muted">{hint}</p>}
    </Card>
  );
  return to ? <Link to={to} className="block">{inner}</Link> : inner;
}
export const Dl = ({ items }: { items: [string, ReactNode][] }) => <dl className="grid grid-cols-2 gap-x-6 gap-y-3 text-sm">{items.map(([k, v]) => <div key={k}><dt className="text-xs text-muted">{k}</dt><dd className="mt-0.5 font-medium break-words">{v ?? '–'}</dd></div>)}</dl>;
export function Progress({ value, total, label }: { value: number; total: number; label: string }) {
  const pct = total ? Math.min(100, Math.round((value / total) * 100)) : 0;
  return <div><div className="mb-1 flex justify-between text-xs text-muted"><span>{label}</span><span className="num">{value} of {total} ({pct}%)</span></div><div role="progressbar" aria-label={label} aria-valuenow={pct} aria-valuemin={0} aria-valuemax={100} className="h-2 overflow-hidden rounded-full bg-soft"><div className="h-full rounded-full bg-brand-600 transition-all duration-500 dark:bg-brand-400" style={{ width: `${pct}%` }} /></div></div>;
}
