import type { ApplicationColor, ApplicationDto } from '../api/types'

const dateFormat = new Intl.DateTimeFormat('ru-RU', { dateStyle: 'short', timeStyle: 'short' })

/** Local date and time, e.g. «12.10.2026, 13:05». */
export function formatDate(iso: string): string {
  const date = new Date(iso)
  return Number.isNaN(date.getTime()) ? iso : dateFormat.format(date)
}

/** Case-insensitive company search (also for Cyrillic names); an empty query matches everything. */
export function filterApplications(items: ApplicationDto[], query: string): ApplicationDto[] {
  const q = query.trim().toLocaleLowerCase('ru-RU')
  return q === '' ? items : items.filter(a => (a.companyName ?? '').toLocaleLowerCase('ru-RU').includes(q))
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
  /** Neither answered nor rejected yet. */
  waiting: number
  rejected: number
  /** Answered and not rejected: the process is going on. */
  inProgress: number
}

/** Counts by outcome; a rejection wins over an answer, so the three buckets add up to the total. */
export function applicationStats(items: ApplicationDto[]): ApplicationStats {
  const rejected = items.filter(a => a.isRejected).length
  const inProgress = items.filter(a => a.isAnswered && !a.isRejected).length
  return { total: items.length, waiting: items.length - rejected - inProgress, rejected, inProgress }
}

/** An outcome bucket of {@link applicationStats}; 'all' matches every application. */
export type ApplicationOutcome = 'all' | 'waiting' | 'rejected' | 'inProgress'

export function outcomeOf(a: ApplicationDto): Exclude<ApplicationOutcome, 'all'> {
  return a.isRejected ? 'rejected' : a.isAnswered ? 'inProgress' : 'waiting'
}

export function filterByOutcome(items: ApplicationDto[], outcome: ApplicationOutcome): ApplicationDto[] {
  return outcome === 'all' ? items : items.filter(a => outcomeOf(a) === outcome)
}
