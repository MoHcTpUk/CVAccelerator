import type { ApplicationColor, ApplicationDto } from '../api/types'

const dateFormat = new Intl.DateTimeFormat('ru-RU', { dateStyle: 'short', timeStyle: 'short' })

/** Local date and time, e.g. «12.10.2026, 13:05». */
export function formatDate(iso: string): string {
  const date = new Date(iso)
  return Number.isNaN(date.getTime()) ? iso : dateFormat.format(date)
}

/** A company name for case-insensitive comparison (also for Cyrillic names). */
function companyKey(name: string | null): string {
  return (name ?? '').trim().toLocaleLowerCase('ru-RU')
}

/** Case-insensitive company search (also for Cyrillic names); an empty query matches everything. */
export function filterApplications(items: ApplicationDto[], query: string): ApplicationDto[] {
  const q = companyKey(query)
  return q === '' ? items : items.filter(a => companyKey(a.companyName).includes(q))
}

/** Shorter names would match almost every company. */
export const MIN_COMPANY_MATCH_LENGTH = 2

/**
 * Applications to the same company, newest first: one name contains the other, case-insensitively, so both
 * «Янд» and «ООО Яндекс» find «Яндекс». Names shorter than {@link MIN_COMPANY_MATCH_LENGTH} match nothing.
 * The application of `currentJobId` is left out: sending the current CV is not a repeat.
 */
export function sentBefore(items: ApplicationDto[], companyName: string, currentJobId: string | null): ApplicationDto[] {
  const typed = companyKey(companyName)
  if (typed.length < MIN_COMPANY_MATCH_LENGTH) return []
  return items
    .filter(a => {
      const sent = companyKey(a.companyName)
      return sent.length >= MIN_COMPANY_MATCH_LENGTH && (sent.includes(typed) || typed.includes(sent))
    })
    .filter(a => a.jobId !== currentJobId)
    .sort((a, b) => Date.parse(b.submittedAt) - Date.parse(a.submittedAt))
}

/** Favorites first; otherwise the server's order (newest first) is kept. */
export function sortApplications(items: ApplicationDto[]): ApplicationDto[] {
  return [...items.filter(a => a.isFavorite), ...items.filter(a => !a.isFavorite)]
}

export const applicationColors: { value: ApplicationColor; label: string }[] = [
  { value: 'red', label: 'Красный' },
  { value: 'orange', label: 'Оранжевый' },
  { value: 'yellow', label: 'Жёлтый' },
  { value: 'green', label: 'Зелёный' },
  { value: 'blue', label: 'Синий' },
  { value: 'purple', label: 'Фиолетовый' },
]

export const MAX_COMMENT_LENGTH = 4000

export interface ApplicationStats {
  total: number
  /** Neither answered nor rejected yet, and not ignored. */
  waiting: number
  /** No reply for too long («Проигнорировали»). */
  ignored: number
  rejected: number
  /** Answered and not rejected: the process is going on. */
  inProgress: number
}

/** An outcome bucket of {@link applicationStats}; 'all' matches every application. */
export type ApplicationOutcome = 'all' | 'waiting' | 'ignored' | 'rejected' | 'inProgress'

/** A rejection wins over an answer, an answer over the ignored mark. */
export function outcomeOf(a: ApplicationDto): Exclude<ApplicationOutcome, 'all'> {
  return a.isRejected ? 'rejected' : a.isAnswered ? 'inProgress' : a.isIgnored ? 'ignored' : 'waiting'
}

/** Counts by outcome ({@link outcomeOf}), so the buckets add up to the total. */
export function applicationStats(items: ApplicationDto[]): ApplicationStats {
  const count = (outcome: ApplicationOutcome) => items.filter(a => outcomeOf(a) === outcome).length
  return {
    total: items.length,
    waiting: count('waiting'),
    ignored: count('ignored'),
    rejected: count('rejected'),
    inProgress: count('inProgress'),
  }
}

export function filterByOutcome(items: ApplicationDto[], outcome: ApplicationOutcome): ApplicationDto[] {
  return outcome === 'all' ? items : items.filter(a => outcomeOf(a) === outcome)
}
