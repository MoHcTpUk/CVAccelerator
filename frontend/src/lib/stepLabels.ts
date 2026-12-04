const labels: Record<string, string> = {
  'extract-keywords': 'Извлечение навыков вакансии',
  adapt: 'Адаптация под вакансию',
  'copy-base-cv': 'Базовое CV без адаптации',
  compress: 'Сжатие до лимита символов',
  review: 'Проверка изменений',
  'render-latex': 'Генерация LaTeX',
  'export-pdf': 'Сборка PDF (1 страница A4)',
}

/**
 * Human-readable step name; unknown names are shown as is. `onePage` — the job keeps the CV to one A4 page, which the
 * PDF and compression steps name; `lengthLimit` — the job's limit of visible characters (`JobDto.cvLengthLimit`).
 */
export function stepLabel(name: string, onePage = true, lengthLimit: number | null = null): string {
  if (name === 'export-pdf' && !onePage) return 'Сборка PDF (A4)'
  if (name === 'compress' && !onePage) return 'Сжатие (без лимита страницы)'
  if (name === 'compress' && lengthLimit !== null) return `Сжатие до ${lengthLimit} символов`
  return labels[name] ?? name
}
