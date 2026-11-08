const labels: Record<string, string> = {
  adapt: 'Адаптация под вакансию',
  'copy-base-cv': 'Базовое CV без адаптации',
  review: 'Проверка изменений',
  'ats-score': 'ATS score',
  'render-latex': 'Генерация LaTeX',
  'export-pdf': 'Сборка PDF (1 страница A4)',
}

/** Human-readable step name; unknown names are shown as is. */
export function stepLabel(name: string): string {
  return labels[name] ?? name
}
