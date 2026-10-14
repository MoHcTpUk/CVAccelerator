/** Max length of the vacancy link field (the server checks the same). */
export const MAX_VACANCY_URL_LENGTH = 1000

const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/

/**
 * The vacancy "link" is free text: usually an http(s) URL, sometimes an email or a note.
 * Returns an href for a URL or an email, or null when the text is shown as is.
 */
export function vacancyLinkHref(text: string): string | null {
  const value = text.trim()
  if (EMAIL.test(value)) return `mailto:${value}`
  try {
    const url = new URL(value)
    return url.protocol === 'http:' || url.protocol === 'https:' ? url.href : null
  } catch {
    return null
  }
}
