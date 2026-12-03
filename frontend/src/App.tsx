import { lazy, Suspense, type ComponentType, type ReactNode } from 'react';
import { Link, Navigate, Route, Routes, useLocation } from 'react-router-dom';
import { Lock, SearchX } from 'lucide-react';
import { AppShell } from './components/AppShell';
import { Button, Empty, Loading } from './components/ui';
import { useSession } from './lib/session';
import { ChangePassword, Forgot, Login, Reset } from './pages/Auth';

// Pages load when they are first opened, so the first screen stays small.
const page = <M,>(load: () => Promise<M>, name: keyof M) => lazy(async () => ({ default: (await load())[name] as ComponentType }));
const M = () => import('./pages/Masters'), Q = () => import('./pages/Questions'), X = () => import('./pages/Exams'), S = () => import('./pages/Scanning'), R = () => import('./pages/Results'), A = () => import('./pages/Admin'), D = () => import('./pages/Dashboard');
const PAGES: [string, ComponentType, string[]][] = [
  ['/', page(D, 'default'), ['dashboard.view']], ['/calendar', page(D, 'CalendarPage'), ['exams.view']],
  ['/masters/academic-years', page(M, 'AcademicYears'), ['masters.view', 'masters.manage']], ['/masters/classes', page(M, 'Classes'), ['masters.view', 'masters.manage']], ['/masters/divisions', page(M, 'Divisions'), ['masters.view', 'masters.manage']], ['/masters/batches', page(M, 'Batches'), ['masters.view', 'masters.manage']],
  ['/masters/subjects', page(M, 'Subjects'), ['masters.view', 'masters.manage']], ['/masters/chapters', page(M, 'Chapters'), ['masters.view', 'masters.manage']], ['/masters/topics', page(M, 'Topics'), ['masters.view', 'masters.manage']], ['/masters/exam-types', page(M, 'ExamTypes'), ['masters.view', 'patterns.manage']], ['/masters/exam-patterns', page(M, 'Patterns'), ['masters.view', 'patterns.manage']],
  ['/masters/students', page(M, 'Students'), ['students.view', 'students.manage']], ['/masters/teachers', page(M, 'Teachers'), ['teachers.view', 'teachers.manage']], ['/masters/scanners', page(M, 'Scanners'), ['scan.view', 'scan.config']],
  ['/questions', page(Q, 'QuestionList'), ['questions.view']], ['/questions/new', page(Q, 'QuestionEdit'), ['questions.create']], ['/questions/:id/edit', page(Q, 'QuestionEdit'), ['questions.create']],
  ['/exams', page(X, 'ExamList'), ['exams.view']], ['/exams/new', page(X, 'ExamEdit'), ['exams.create']], ['/exams/:id/edit', page(X, 'ExamEdit'), ['exams.create']], ['/exams/:id', lazy(() => import('./pages/ExamDetail')), ['exams.view']],
  ['/omr-templates', lazy(() => import('./pages/Omr')), ['omr.templates']],
  ['/scanning', page(S, 'ScanBatches'), ['scan.view']], ['/scanning/batches/:id', page(S, 'BatchDetail'), ['scan.view']], ['/scanning/sheets', page(S, 'ScannedSheets'), ['scan.view']], ['/scanning/review/:id', page(S, 'Review'), ['scan.view']], ['/scanning/approvals', page(S, 'Approvals'), ['scan.approve']],
  ['/results', page(R, 'ResultExams'), ['results.view']], ['/results/series', page(R, 'SeriesResult'), ['results.view']], ['/results/:examId', page(R, 'ResultDetail'), ['results.view']], ['/analytics', page(R, 'AnalyticsPage'), ['analytics.view']], ['/my-results', page(R, 'MyResults'), ['self.results']], ['/profile', page(R, 'Profile'), ['self.results']],
  ['/admin/users', page(A, 'Users'), ['users.manage']], ['/admin/roles', page(A, 'Roles'), ['roles.manage']], ['/admin/permissions', page(A, 'Permissions'), ['roles.manage']], ['/admin/audit', page(A, 'AuditLog'), ['audit.view']], ['/admin/settings', page(A, 'Settings'), ['settings.manage']],
];
function Guard({ perms, children }: { perms: string[]; children: ReactNode }) {
  const { can } = useSession();
  return can(...perms) ? <>{children}</> : <Empty icon={Lock} title="You do not have access to this page" action={<Link to="/"><Button>Go to the dashboard</Button></Link>} />;
}
function Private() {
  const { me, ready } = useSession();
  const loc = useLocation();
  if (!ready) return <div className="p-10"><Loading /></div>;
  if (!me) return <Navigate to={`/login${loc.pathname !== '/' ? `?back=${encodeURIComponent(loc.pathname + loc.search)}` : ''}`} replace />;
  if (me.mustChangePassword) return <Navigate to="/change-password" replace />;
  return <AppShell />;
}
/** A new address gets a fresh page, so state of one record never shows on another. */
function Keyed({ children }: { children: ReactNode }) { const { pathname } = useLocation(); return <div key={pathname}>{children}</div>; }
export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<Login />} /><Route path="/forgot-password" element={<Forgot />} /><Route path="/reset-password" element={<Reset />} /><Route path="/change-password" element={<ChangePassword />} />
      <Route element={<Private />}>
        {PAGES.map(([path, C, perms]) => <Route key={path} path={path} element={<Guard perms={perms}><Suspense fallback={<Loading />}><Keyed><C /></Keyed></Suspense></Guard>} />)}
        <Route path="*" element={<Empty icon={SearchX} title="This page does not exist" action={<Link to="/"><Button>Go to the dashboard</Button></Link>} />} />
      </Route>
    </Routes>
  );
}
