import { Fragment, memo } from 'react';
import katex from 'katex';
import 'katex/contrib/mhchem';

/** Shows text with formulas between $ signs. KaTeX escapes its input, and everything else is plain React text, so nothing can inject HTML. */
export const MathText = memo(function MathText({ text, className }: { text?: string | null; className?: string }) {
  if (!text) return null;
  return (
    <span className={className}>
      {text.split('$').map((part, i) => i % 2 === 0 ? <Fragment key={i}>{part}</Fragment>
        : <span key={i} dangerouslySetInnerHTML={{ __html: katex.renderToString(part, { throwOnError: false, output: 'html', trust: false }) }} />)}
    </span>
  );
});
