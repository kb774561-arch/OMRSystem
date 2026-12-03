/** Subject colours, checked for colour-blind safety on both backgrounds (dataviz validator, 2026-12-02). */
const DARK: Record<string, string> = { '#1769AA': '#4A9BE0', '#C84646': '#E06A6A', '#7C5CBF': '#9B7FDD', '#1E8E6A': '#2FA57E' };
export const subjectColor = (hex: string | null | undefined, dark: boolean) => { const h = (hex ?? '#1769AA').toUpperCase(); return dark ? DARK[h] ?? h : h; };
export const series = (dark: boolean) => (dark ? ['#4A9BE0', '#E06A6A'] : ['#1769AA', '#C84646']);
