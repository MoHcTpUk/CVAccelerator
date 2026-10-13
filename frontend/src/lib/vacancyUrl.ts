/** The optional vacancy link: empty, or an absolute http(s) URL (the server checks the same). */
export function isValidVacancyUrl(text: string): boolean {
  const value = text.trim()
  if (value === '') return true
  try {
    const url = new URL(value)
    return url.protocol === 'http:' || url.protocol === 'https:'
  } catch {
    return false
  }
}
