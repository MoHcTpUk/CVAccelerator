import { useEffect, useId, useRef, useState } from 'react'
import type { InventionPolicy } from '../api/types'

const INVENTION: { key: keyof InventionPolicy; label: string }[] = [
  { key: 'skills', label: 'Навыки' },
  { key: 'metrics', label: 'Метрики' },
  { key: 'achievements', label: 'Достижения' },
]

export interface RunOptionsValue {
  review: boolean
  selectSkills: boolean
  onePage: boolean
  compress: boolean
  invention: InventionPolicy
}

interface Props {
  value: RunOptionsValue
  onReviewChange: (review: boolean) => void
  onSelectSkillsChange: (selectSkills: boolean) => void
  onOnePageChange: (onePage: boolean) => void
  onCompressChange: (compress: boolean) => void
  onInventionChange: (changes: Partial<InventionPolicy>) => void
}

/** What is on, in a few words, for the closed control. */
function runOptionsSummary({ review, selectSkills, onePage, compress, invention }: RunOptionsValue): string {
  const parts: string[] = []
  if (review) parts.push('проверка')
  if (selectSkills) parts.push('выбор навыков')
  if (onePage) parts.push(compress ? '1 стр. + сжатие' : '1 стр.')
  const invented = INVENTION.filter(c => invention[c.key]).map(c => c.label.toLowerCase())
  if (invented.length > 0) parts.push(`придумывать: ${invented.length === INVENTION.length ? 'всё' : invented.join(', ')}`)
  return parts.length === 0 ? 'Всё выключено' : parts.join(' · ')
}

/**
 * The job's toggles in one dropdown, so the footer stays compact. Stays open while ticking, so several toggles flip in
 * one go; a click outside or Esc closes it.
 */
export function RunOptions(props: Props) {
  const { value } = props
  const [open, setOpen] = useState(false)
  const root = useRef<HTMLDetailsElement>(null)
  const id = useId()
  const captionId = `${id}caption`
  const valueId = `${id}value`
  const inventionId = `${id}invention`

  useEffect(() => {
    if (!open) return
    const onPointerDown = (e: PointerEvent) => {
      if (!root.current?.contains(e.target as Node)) setOpen(false)
    }
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key !== 'Escape') return
      setOpen(false)
      root.current?.querySelector('summary')?.focus()
    }
    document.addEventListener('pointerdown', onPointerDown)
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('pointerdown', onPointerDown)
      document.removeEventListener('keydown', onKeyDown)
    }
  }, [open])

  const summary = runOptionsSummary(value)

  return (
    <div className="field options-field">
      <label id={captionId}>Параметры</label>
      <details ref={root} className="options-select" open={open} onToggle={e => setOpen(e.currentTarget.open)}>
        <summary aria-labelledby={`${captionId} ${valueId}`} title={summary}>
          <span id={valueId} className="options-select-value">
            {summary}
          </span>
        </summary>
        <div className="options-select-panel" role="group" aria-labelledby={captionId}>
          <label className="checkbox">
            <input type="checkbox" checked={value.review} onChange={e => props.onReviewChange(e.target.checked)} />
            Проверить изменения
          </label>
          <label
            className="checkbox"
            title="После извлечения навыков из вакансии задача остановится: отметьте, какие навыки заявлять в CV. Отмеченные обязательно попадут в CV."
          >
            <input
              type="checkbox"
              checked={value.selectSkills}
              onChange={e => props.onSelectSkillsChange(e.target.checked)}
            />
            Выбрать навыки вакансии
          </label>
          <label
            className="checkbox"
            title="Агент держит CV в пределах одной страницы A4, а PDF уплотняется, пока не поместится. Без галочки PDF может занять несколько страниц. Правило из отредактированного промпта действует в любом случае."
          >
            <input type="checkbox" checked={value.onePage} onChange={e => props.onOnePageChange(e.target.checked)} />
            Уместить на 1 страницу
          </label>
          <label
            className="checkbox options-nested"
            title="Если CV длиннее лимита видимых символов, отдельный вызов LLM сокращает его. Без галочки шаг пропускается: CV идёт в PDF как есть, а уплотнение вёрстки остаётся."
          >
            <input
              type="checkbox"
              checked={value.compress}
              disabled={!value.onePage}
              onChange={e => props.onCompressChange(e.target.checked)}
            />
            Сжать до лимита символов
          </label>
          <div className="options-group" role="group" aria-labelledby={inventionId}>
            <span id={inventionId} className="options-group-caption">
              Придумывать
            </span>
            {INVENTION.map(({ key, label }) => (
              <label key={key} className="checkbox">
                <input
                  type="checkbox"
                  checked={value.invention[key]}
                  onChange={e => props.onInventionChange({ [key]: e.target.checked })}
                />
                {label}
              </label>
            ))}
          </div>
        </div>
      </details>
    </div>
  )
}
