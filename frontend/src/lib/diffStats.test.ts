import { describe, expect, it } from 'vitest'
import { diffStats } from './diffStats'

const base = ['{', '  "name": "A",', '  "label": "Dev",', '  "email": "a@b.c"', '}'].join('\n')

describe('diffStats', () => {
  it('is zero for identical texts', () => {
    expect(diffStats(base, base)).toEqual({ added: 0, removed: 0 })
  })

  it('counts a changed line as one removed and one added', () => {
    expect(diffStats(base, base.replace('"Dev"', '"Senior Dev"'))).toEqual({ added: 1, removed: 1 })
  })

  it('counts inserted and deleted lines', () => {
    const inserted = base.replace('  "email"', '  "phone": "1",\n  "url": "x",\n  "email"')
    expect(diffStats(base, inserted)).toEqual({ added: 2, removed: 0 })
    expect(diffStats(inserted, base)).toEqual({ added: 0, removed: 2 })
  })
})
