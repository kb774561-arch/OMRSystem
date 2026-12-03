import { lazy, Suspense, useState, type ReactNode } from 'react';
import { Link, Navigate, useNavigate, useSearchParams } from 'react-router-dom';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { motion } from 'framer-motion';
import { Atom as AtomIcon, Calculator, Dna, Eye, EyeOff, FlaskConical, GraduationCap, KeyRound, ScanLine, UserCog, type LucideIcon } from 'lucide-react';
import { toast } from 'sonner';
import { z } from 'zod';
import { api } from '../lib/api';
import { useSession } from '../lib/session';
import { Button, Field, Input } from '../components/ui';
import { applyServerErrors } from '../components/CrudPage';
import { cx } from '../lib/format';

const Atom = lazy(() => import('../components/Atom'));
const FLOAT: [LucideIcon, string, number][] = [[FlaskConical, 'left-[8%] top-[16%]', 0], [Dna, 'left-[40%] top-[10%]', 1.2], [Calculator, 'left-[12%] bottom-[20%]', 0.6], [AtomIcon, 'left-[46%] bottom-[14%]', 1.8]];

function Shell({ title, subtitle, children }: { title: string; subtitle: string; children: ReactNode }) {
  return (
    <div className="relative flex min-h-full items-center overflow-hidden bg-brand-900">
      <img src="/branding/campus.jpg" alt="School campus building" className="absolute inset-0 size-full object-cover" />
      <div className="absolute inset-0 bg-gradient-to-r from-[#06192c]/95 via-[#0b2a45]/75 to-[#0b2a45]/45" />
      {FLOAT.map(([Icon, pos, delay], i) => <motion.div key={i} aria-hidden className={cx('absolute hidden text-white/25 lg:block', pos)} animate={{ y: [0, -14, 0], rotate: [0, 6, 0] }} transition={{ duration: 6, delay, repeat: Infinity, ease: 'easeInOut' }}><Icon className="size-10" /></motion.div>)}
      <div className="relative z-10 mx-auto grid w-full max-w-6xl items-center gap-10 px-5 py-10 lg:grid-cols-2">
        <div className="text-white">
          <div className="flex items-center gap-4"><img src="/branding/logo.png" alt="School logo" className="size-16 rounded-xl bg-white p-1 shadow-lg" /><div><p className="text-2xl font-bold tracking-tight">Shree B.M. Patel School</p><p className="text-sm text-sky-100/90">Science Department</p></div></div>
          <div className="my-4 hidden h-64 lg:block"><Suspense fallback={null}><Atom /></Suspense></div>
          <p className="mt-6 text-3xl leading-tight font-semibold lg:mt-0">BM Patel Smart OMR</p>
          <p className="mt-2 max-w-md text-sky-100/90">Smart Examination. Accurate Evaluation. Better Results.</p>
        </div>
        <motion.div initial={{ opacity: 0, y: 24 }} animate={{ opacity: 1, y: 0 }} transition={{ duration: 0.45, ease: 'easeOut' }} className="w-full max-w-md justify-self-center rounded-2xl border border-white/25 bg-white/85 p-7 shadow-2xl backdrop-blur-xl lg:justify-self-end dark:border-white/10 dark:bg-slate-900/80">
          <h1 className="text-xl font-semibold">{title}</h1><p className="mt-1 mb-5 text-sm text-muted">{subtitle}</p>
          {children}
        </motion.div>
      </div>
    </div>
  );
}

const ROLES: { id: string; label: string; icon: LucideIcon; hint: string }[] = [
  { id: 'admin', label: 'Owner / Head', icon: UserCog, hint: 'Your user name' }, { id: 'teacher', label: 'Teacher', icon: GraduationCap, hint: 'Your teacher user name' },
  { id: 'helper', label: 'Helper', icon: ScanLine, hint: 'Your staff user name' }, { id: 'student', label: 'Student', icon: KeyRound, hint: 'Your student user name' },
];
const loginSchema = z.object({ userName: z.string().trim().min(1, 'Enter your user name'), password: z.string().min(1, 'Enter your password') });
export function Login() {
  const { me, signIn, offline } = useSession();
  const nav = useNavigate();
  const [params] = useSearchParams();
  const [role, setRole] = useState('admin');
  const [show, setShow] = useState(false);
  const f = useForm({ resolver: zodResolver(loginSchema), defaultValues: { userName: '', password: '' } });
  const back = params.get('back');
  const target = back?.startsWith('/') && !back.startsWith('//') ? back : '/';
  if (me) return <Navigate to={me.mustChangePassword ? '/change-password' : target} replace />;
  const submit = f.handleSubmit(async (v) => { try { const m = await signIn(v.userName, v.password); nav(m.mustChangePassword ? '/change-password' : target, { replace: true }); } catch (e) { f.setError('root', { message: (e as Error).message }); } });
  const r = ROLES.find((x) => x.id === role)!;
  return (
    <Shell title="Sign in" subtitle="Choose who you are, then enter your account.">
      <div role="radiogroup" aria-label="I am" className="mb-5 grid grid-cols-4 gap-2">
        {ROLES.map(({ id, label, icon: Icon }) => <button key={id} type="button" role="radio" aria-checked={role === id} onClick={() => setRole(id)} className={cx('flex flex-col items-center gap-1 rounded-lg border px-1 py-2 text-[11px] font-medium transition', role === id ? 'border-brand-600 bg-brand-600 text-white' : 'border-line bg-surface/70 text-muted hover:bg-soft')}><Icon className="size-4" aria-hidden />{label}</button>)}
      </div>
      <form onSubmit={submit} noValidate className="space-y-4">
        {offline && <p role="alert" className="rounded-lg bg-amber-100 px-3 py-2 text-sm text-amber-900">The server could not be reached.</p>}
        <Field label="User name" htmlFor="u" error={f.formState.errors.userName?.message}><Input id="u" autoFocus autoComplete="username" placeholder={r.hint} {...f.register('userName')} /></Field>
        <Field label="Password" htmlFor="p" error={f.formState.errors.password?.message}>
          <div className="relative"><Input id="p" type={show ? 'text' : 'password'} autoComplete="current-password" className="pr-10" {...f.register('password')} /><button type="button" onClick={() => setShow(!show)} aria-label={show ? 'Hide password' : 'Show password'} className="absolute top-1/2 right-2 -translate-y-1/2 rounded p-1 text-muted">{show ? <EyeOff className="size-4" /> : <Eye className="size-4" />}</button></div>
        </Field>
        {f.formState.errors.root && <p role="alert" className="text-sm font-medium text-accent dark:text-red-400">{f.formState.errors.root.message}</p>}
        <Button type="submit" variant="primary" className="h-10 w-full" loading={f.formState.isSubmitting}>Sign in</Button>
        <p className="text-center text-sm"><Link to="/forgot-password" className="text-link hover:underline">Forgot password?</Link></p>
      </form>
    </Shell>
  );
}
export function Forgot() {
  const [done, setDone] = useState('');
  const f = useForm({ resolver: zodResolver(z.object({ userName: z.string().trim().min(1, 'Enter your user name or email') })), defaultValues: { userName: '' } });
  const submit = f.handleSubmit(async (v) => { try { setDone((await api.post<{ message: string }>('/auth/forgot-password', v)).message); } catch (e) { f.setError('userName', { message: (e as Error).message }); } });
  return (
    <Shell title="Forgot password" subtitle="We will send a reset link to the email address of your account.">
      {done ? <p role="status" className="rounded-lg bg-emerald-100 p-3 text-sm text-emerald-900">{done}</p> : (
        <form onSubmit={submit} noValidate className="space-y-4"><Field label="User name or email" htmlFor="u" error={f.formState.errors.userName?.message}><Input id="u" autoFocus {...f.register('userName')} /></Field><Button type="submit" variant="primary" className="w-full" loading={f.formState.isSubmitting}>Send reset link</Button></form>
      )}
      <p className="mt-4 text-center text-sm"><Link to="/login" className="text-link hover:underline">Back to sign in</Link></p>
    </Shell>
  );
}
const strong = z.string().min(8, 'Use at least 8 characters').regex(/[A-Z]/, 'Add a capital letter').regex(/[a-z]/, 'Add a small letter').regex(/[0-9]/, 'Add a number');
export function Reset() {
  const [params] = useSearchParams();
  const nav = useNavigate();
  const f = useForm({ resolver: zodResolver(z.object({ newPassword: strong, again: z.string() }).refine((v) => v.newPassword === v.again, { path: ['again'], message: 'The passwords are not the same' })), defaultValues: { newPassword: '', again: '' } });
  const submit = f.handleSubmit(async (v) => { try { await api.post('/auth/reset-password', { token: params.get('token') ?? '', newPassword: v.newPassword }); toast.success('Password changed. Sign in with the new one.'); nav('/login'); } catch (e) { f.setError('newPassword', { message: (e as Error).message === 'Please correct the highlighted fields.' ? 'This reset link is invalid or has expired. Ask for a new one.' : (e as Error).message }); } });
  return (
    <Shell title="Choose a new password" subtitle="At least 8 characters, with a capital letter, a small letter and a number.">
      <form onSubmit={submit} noValidate className="space-y-4">
        <Field label="New password" htmlFor="a" error={f.formState.errors.newPassword?.message}><Input id="a" type="password" autoComplete="new-password" {...f.register('newPassword')} /></Field>
        <Field label="Same password again" htmlFor="b" error={f.formState.errors.again?.message}><Input id="b" type="password" autoComplete="new-password" {...f.register('again')} /></Field>
        <Button type="submit" variant="primary" className="w-full" loading={f.formState.isSubmitting}>Save password</Button>
      </form>
    </Shell>
  );
}
export function ChangePassword() {
  const { me, signOut } = useSession();
  const nav = useNavigate();
  const f = useForm({ resolver: zodResolver(z.object({ currentPassword: z.string().min(1, 'Enter your current password'), newPassword: strong, again: z.string() }).refine((v) => v.newPassword === v.again, { path: ['again'], message: 'The passwords are not the same' })), defaultValues: { currentPassword: '', newPassword: '', again: '' } });
  if (!me) return <Navigate to="/login" replace />;
  const submit = f.handleSubmit(async (v) => {
    try { await api.post('/auth/change-password', v); toast.success('Password changed. Please sign in again.'); await signOut(); nav('/login'); }
    catch (e) { if (!applyServerErrors(e, (n, m) => f.setError(n as 'newPassword', m), ['currentPassword', 'newPassword'])) toast.error((e as Error).message); }
  });
  return (
    <Shell title="Change password" subtitle={me.mustChangePassword ? 'Your password was set by an administrator. Choose your own to continue.' : 'All your devices will be signed out.'}>
      <form onSubmit={submit} noValidate className="space-y-4">
        {([['currentPassword', 'Current password', 'current-password'], ['newPassword', 'New password', 'new-password'], ['again', 'New password again', 'new-password']] as const).map(([n, l, a]) => <Field key={n} label={l} htmlFor={n} error={f.formState.errors[n]?.message}><Input id={n} type="password" autoComplete={a} {...f.register(n)} /></Field>)}
        <div className="flex gap-2">{!me.mustChangePassword && <Button className="flex-1" onClick={() => nav(-1)}>Cancel</Button>}<Button type="submit" variant="primary" className="flex-1" loading={f.formState.isSubmitting}>Save password</Button></div>
      </form>
    </Shell>
  );
}
