import type { ReactNode } from 'react'
import { parseSummary } from '../lib/summary'

interface Props {
  text: string
}

/** `**bold**` and `` `code` `` only; everything else stays plain text (no HTML is injected). */
function inline(text: string): ReactNode[] {
  return text.split(/(\*\*[^*]+\*\*|`[^`]+`)/).map((part, i) => {
    if (part.startsWith('**') && part.endsWith('**') && part.length > 4) return <strong key={i}>{part.slice(2, -2)}</strong>
    if (part.startsWith('`') && part.endsWith('`') && part.length > 2) return <code key={i}>{part.slice(1, -1)}</code>
    return part
  })
}

/** The step's report of what it did, e.g. the adaptation agent's summary of changes. */
export function StepSummary({ text }: Props) {
  return (
    <section className="step-summary" aria-label="Что сделано">
      <h3>Что сделано</h3>
      {parseSummary(text).map((block, i) => {
        if (block.kind === 'paragraph') return <p key={i}>{inline(block.text)}</p>
        const List = block.ordered ? 'ol' : 'ul'
        return (
          <List key={i}>
            {block.items.map((item, j) => <li key={j}>{inline(item)}</li>)}
          </List>
        )
      })}
    </section>
  )
}
