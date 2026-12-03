export { clsx as cx } from 'clsx';
export const fmtDate = (s?: string | null) => (s ? new Date(s.length === 10 ? s + 'T00:00:00' : s).toLocaleDateString('en-IN', { day: '2-digit', month: 'short', year: 'numeric' }) : '–');
export const fmtTime = (s?: string | null) => (s ? new Date(s).toLocaleString('en-IN', { day: '2-digit', month: 'short', hour: '2-digit', minute: '2-digit' }) : '–');
export const fmtNum = (n?: number | null, d = 2) => (n == null ? '–' : n.toLocaleString('en-IN', { maximumFractionDigits: d }));
/** "NeedsReview" → "Needs review" */
export const words = (s: string) => { const t = s.replace(/([a-z])([A-Z])/g, '$1 $2').toLowerCase(); return t.charAt(0).toUpperCase() + t.slice(1); };
