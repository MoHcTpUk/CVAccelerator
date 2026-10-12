export type CvValidation =
  | { status: 'empty' }
  | { status: 'valid'; cv: Record<string, unknown> }
  | { status: 'invalid'; error: string }

/** Client-side check: the text parses as JSON and its root is an object. */
export function validateCv(text: string): CvValidation {
  if (text.trim() === '') return { status: 'empty' }
  let parsed: unknown
  try {
    parsed = JSON.parse(text)
  } catch (error) {
    const message = error instanceof Error ? `${error.name}: ${error.message}` : String(error)
    return { status: 'invalid', error: `Некорректный JSON — ${message}` }
  }
  if (typeof parsed !== 'object' || parsed === null || Array.isArray(parsed)) {
    return { status: 'invalid', error: 'Корень CV должен быть JSON-объектом' }
  }
  return { status: 'valid', cv: parsed as Record<string, unknown> }
}
