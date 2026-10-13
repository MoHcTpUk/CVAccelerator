export type SummaryBlock = { kind: 'list'; ordered: boolean; items: string[] } | { kind: 'paragraph'; text: string }

const listItem = /^\s*(\d+[.)]|[-*•])\s+(.*)$/

/** Splits the agent's Markdown report into list items and paragraphs; an indented line continues the previous item. */
export function parseSummary(text: string): SummaryBlock[] {
  const blocks: SummaryBlock[] = []
  for (const line of text.split(/\r?\n/)) {
    const last = blocks.at(-1)
    const item = listItem.exec(line)
    if (item) {
      const ordered = /\d/.test(item[1])
      if (last?.kind === 'list' && last.ordered === ordered) last.items.push(item[2])
      else blocks.push({ kind: 'list', ordered, items: [item[2]] })
    } else if (!line.trim()) {
      blocks.push({ kind: 'paragraph', text: '' })
    } else if (last?.kind === 'list' && /^\s/.test(line)) {
      last.items[last.items.length - 1] += ` ${line.trim()}`
    } else if (last?.kind === 'paragraph' && last.text) {
      last.text += ` ${line.trim()}`
    } else {
      blocks.push({ kind: 'paragraph', text: line.trim() })
    }
  }
  return blocks.filter(b => b.kind === 'list' || b.text)
}
