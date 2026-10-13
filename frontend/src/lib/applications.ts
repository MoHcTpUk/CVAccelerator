import type { ApplicationDto } from '../api/types'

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
