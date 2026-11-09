import { useEffect, useId, useRef, useState } from 'react'
import type { InventionPolicy } from '../api/types'

const CATEGORIES: { key: keyof InventionPolicy; label: string }[] = [
  { key: 'skills', label: 'Навыки' },
  { key: 'metrics', label: 'Метрики' },
  { key: 'achievements', label: 'Достижения' },
]

interface Props {
  value: InventionPolicy
  onChange: (changes: Partial<InventionPolicy>) => void
}

/** A select with checkboxes: what the agent may invent. Stays open while ticking; a click outside or Esc closes it. */
export function InventionSelect({ value, onChange }: Props) {
  const [open, setOpen] = useState(false)
  const root = useRef<HTMLDetailsElement>(null)
  const id = useId()
  const captionId = `${id}caption`
  const valueId = `${id}value`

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

  const selected = CATEGORIES.filter(c => value[c.key]).map(c => c.label)
  const summary = selected.length === 0 ? 'Ничего' : selected.length === CATEGORIES.length ? 'Всё' : selected.join(', ')

  return (
    <div className="field invention-field">
      <label id={captionId}>Придумывать</label>
      <details
        ref={root}
        className="invention-select"
        open={open}
        onToggle={e => setOpen(e.currentTarget.open)}
      >
        <summary aria-labelledby={`${captionId} ${valueId}`}>
          <span id={valueId} className="invention-select-value">
            {summary}
          </span>
        </summary>
        <div className="invention-select-options" role="group" aria-labelledby={captionId}>
          {CATEGORIES.map(({ key, label }) => (
            <label key={key} className="checkbox">
              <input
                type="checkbox"
                checked={value[key]}
                onChange={e => onChange({ [key]: e.target.checked })}
              />
              {label}
            </label>
          ))}
        </div>
      </details>
    </div>
  )
}
