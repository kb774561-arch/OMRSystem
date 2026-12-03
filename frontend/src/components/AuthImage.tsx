import { useEffect, useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { api } from '../lib/api';
import { cx } from '../lib/format';
import { Skeleton } from './ui';

/** Images need the sign-in token, so they are fetched first and then shown. */
export function useAuthImage(url: string | null) {
  const q = useQuery({ queryKey: ['image', url], queryFn: async () => (await api.blob(url!)).blob, enabled: !!url, staleTime: 5 * 60_000, retry: false });
  const [src, setSrc] = useState<string>();
  useEffect(() => { if (!q.data) { setSrc(undefined); return; } const u = URL.createObjectURL(q.data); setSrc(u); return () => URL.revokeObjectURL(u); }, [q.data]);
  return { src, error: q.isError };
}
export function AuthImage({ url, alt, className }: { url: string; alt: string; className?: string }) {
  const { src, error } = useAuthImage(url);
  if (error) return <span className="text-xs text-muted">Image not available</span>;
  return src ? <img src={src} alt={alt} className={className} /> : <Skeleton className={cx('h-24 w-24', className)} />;
}
