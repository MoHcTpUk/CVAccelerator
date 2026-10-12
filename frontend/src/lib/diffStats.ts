import { Chunk } from '@codemirror/merge'
import { Text } from '@codemirror/state'

export interface DiffStats {
  added: number
  removed: number
}

/** Lines covered by a chunk range: `to` is one past the end of its last line (possibly past the document end). */
function linesIn(doc: Text, from: number, to: number): number {
  return to > from ? doc.lineAt(Math.min(to - 1, doc.length)).number - doc.lineAt(from).number + 1 : 0
}

/** Changed lines between `original` and `current`, counted like `git diff --stat`. */
export function diffStats(original: string, current: string): DiffStats {
  const a = Text.of(original.split('\n'))
  const b = Text.of(current.split('\n'))
  let added = 0
  let removed = 0
  for (const chunk of Chunk.build(a, b)) {
    removed += linesIn(a, chunk.fromA, chunk.toA)
    added += linesIn(b, chunk.fromB, chunk.toB)
  }
  return { added, removed }
}
