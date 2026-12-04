import type { JobDto, SkillViolationDto } from '../api/types'

/** Fields the PDF does not print: a term there is not a violation (as the server's check). */
const HIDDEN_KEYS = new Set(['meta', '$schema', 'url', 'image'])

const escapeRegExp = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')

/**
 * Matches any of `terms` as a whole word, case-insensitively, like the server's `TermMatcher`; null without terms.
 * Letters, digits and `_` count as word characters.
 */
export function termsPattern(terms: string[]): RegExp | null {
  const parts = terms.map(t => t.trim()).filter(Boolean).map(escapeRegExp)
  if (parts.length === 0) return null
  // Longer terms first, so "Spring Boot" is matched whole rather than as "Spring".
  parts.sort((a, b) => b.length - a.length)
  return new RegExp(`(?<![\\p{L}\\p{N}_])(?:${parts.join('|')})(?![\\p{L}\\p{N}_])`, 'giu')
}

/** The terms that must not be in the CV: the excluded ones, and the unselected ones unless the job allows them. */
export function forbiddenTerms(job: Pick<JobDto, 'skillSelection'>): string[] {
  const selection = job.skillSelection
  if (!selection) return []
  const excluded = selection.excluded ?? []
  return selection.unselectedAllowed ? excluded : [...excluded, ...selection.unselected]
}

/**
 * Unselected terms in the CV text, with the JSON path of each field, as the server counts them on approval. A rough
 * client copy for the hint while the user edits: `meta`, URLs and images are skipped; the server stays authoritative.
 * Null when the text is not valid JSON.
 */
export function findViolations(cvText: string, terms: string[]): SkillViolationDto[] | null {
  let cv: unknown
  try {
    cv = JSON.parse(cvText)
  } catch {
    return null
  }

  const found: SkillViolationDto[] = []
  const visit = (value: unknown, path: string) => {
    if (typeof value === 'string') {
      for (const term of terms) {
        const pattern = termsPattern([term])
        if (pattern?.test(value)) found.push({ term, path })
      }
    } else if (Array.isArray(value)) {
      value.forEach((item, i) => visit(item, `${path}[${i}]`))
    } else if (value && typeof value === 'object') {
      for (const [key, item] of Object.entries(value)) {
        if (!HIDDEN_KEYS.has(key)) visit(item, path ? `${path}.${key}` : key)
      }
    }
  }
  visit(cv, '')
  // In the order of the terms, as the server lists them.
  return terms.flatMap(term => found.filter(v => v.term === term))
}

/** "Kubernetes (work[0].highlights[1]), Docker (basics.summary)". */
export const describeViolations = (violations: SkillViolationDto[]) =>
  violations.map(v => `${v.term} (${v.path})`).join(', ')
