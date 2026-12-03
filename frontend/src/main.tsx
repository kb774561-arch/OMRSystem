import { Component, StrictMode, type ReactNode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { Toaster } from 'sonner';
import App from './App';
import { ApiError } from './lib/api';
import { SessionProvider } from './lib/session';
import './index.css';

const qc = new QueryClient({ defaultOptions: { queries: { staleTime: 10_000, retry: (n, e) => !(e instanceof ApiError && e.status < 500) && n < 2, refetchOnWindowFocus: false } } });

class Boundary extends Component<{ children: ReactNode }, { failed: boolean }> {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  render() { return this.state.failed ? <div className="grid h-full place-items-center p-8 text-center"><div><p className="text-lg font-semibold">Something went wrong on this page.</p><button type="button" className="mt-3 text-link underline" onClick={() => location.reload()}>Load the page again</button></div></div> : this.props.children; }
}
createRoot(document.getElementById('root')!).render(
  <StrictMode><Boundary><QueryClientProvider client={qc}><BrowserRouter><SessionProvider><App /><Toaster richColors position="top-right" /></SessionProvider></BrowserRouter></QueryClientProvider></Boundary></StrictMode>,
);
