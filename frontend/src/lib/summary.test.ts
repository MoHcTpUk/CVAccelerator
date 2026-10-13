import { describe, expect, it } from 'vitest'
import { parseSummary } from './summary'

describe('parseSummary', () => {
  it('groups numbered items and joins wrapped lines', () => {
    expect(parseSummary('Done:\n\n1. **A** — x\n   continued\n2. B\n\nJSON validation: passed')).toEqual([
      { kind: 'paragraph', text: 'Done:' },
      { kind: 'list', ordered: true, items: ['**A** — x continued', 'B'] },
      { kind: 'paragraph', text: 'JSON validation: passed' },
    ])
  })

  it('keeps bullet lists apart from numbered ones', () => {
    expect(parseSummary('- a\n* b\n1) c')).toEqual([
      { kind: 'list', ordered: false, items: ['a', 'b'] },
      { kind: 'list', ordered: true, items: ['c'] },
    ])
  })

  it('treats plain text as paragraphs', () => {
    expect(parseSummary('Rewrote the summary.\nReordered skills.')).toEqual([
      { kind: 'paragraph', text: 'Rewrote the summary. Reordered skills.' },
    ])
  })
})
