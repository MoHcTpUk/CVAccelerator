const labels: Record<string, string> = {
  adapt: 'Адаптация под вакансию',
  'copy-base-cv': 'Базовое CV без адаптации',
  review: 'Проверка изменений',
  'render-latex': 'Генерация LaTeX',
  'export-pdf': 'Сборка PDF (1 страница A4)',
}

/**
 * Human-readable step name; unknown names are shown as is. `onePage` — the job keeps the CV to one A4 page, which only
 * the PDF step names.
 */
export function stepLabel(name: string, onePage = true): string {
  if (name === 'export-pdf' && !onePage) return 'Сборка PDF (A4)'
  return labels[name] ?? name
}
