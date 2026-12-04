import { useState } from 'react'
import type { JobDto } from '../api/types'
import { useSelectSkills } from '../hooks/useReview'

interface Props {
  job: JobDto
}

/** The pause after the vacancy skills are extracted: the user marks the skills to claim in the CV and goes on. */
export function SkillSelectionPanel({ job }: Props) {
  const keywords = job.jobKeywords
  const groups = keywords
    ? [
        { title: 'Обязательные', terms: keywords.requiredSkills },
        { title: 'Желательные', terms: keywords.preferredSkills },
        { title: 'Ключевые слова', terms: keywords.keywords },
      ].filter(g => g.terms.length > 0)
    : []
  const all = groups.flatMap(g => g.terms)
  // Everything is selected at first.
  const [unselected, setUnselected] = useState<ReadonlySet<string>>(() => new Set())
  const confirm = useSelectSkills(job.id)

  const toggle = (term: string, checked: boolean) =>
    setUnselected(previous => {
      const next = new Set(previous)
      if (checked) next.delete(term)
      else next.add(term)
      return next
    })

  if (groups.length === 0) return <p className="hint">Навыки вакансии не извлечены.</p>

  const selected = all.filter(t => !unselected.has(t))
  return (
    <section className="skill-selection" aria-label="Выбор навыков вакансии">
      <p className="hint">
        Отмеченные навыки обязательно попадут в CV, даже если их нет в базовом CV.{' '}
        {job.invention.skills
          ? 'Неотмеченные агент может использовать, если хватит места.'
          : 'Неотмеченные не попадут в CV, даже если они есть в базовом CV.'}
      </p>
      <div className="skill-selection-actions">
        <button type="button" className="link-button" onClick={() => setUnselected(new Set())}>
          Отметить все
        </button>
        <button type="button" className="link-button" onClick={() => setUnselected(new Set(all))}>
          Снять все
        </button>
        <span className="hint">
          Отмечено {selected.length} из {all.length}
        </span>
      </div>
      {groups.map(group => (
        <fieldset key={group.title} className="skill-group">
          <legend>{group.title}</legend>
          {group.terms.map(term => (
            <label key={term} className="checkbox">
              <input
                type="checkbox"
                checked={!unselected.has(term)}
                disabled={confirm.isPending}
                onChange={e => toggle(term, e.target.checked)}
              />
              {term}
            </label>
          ))}
        </fieldset>
      ))}
      {confirm.error && (
        <div role="alert" className="field-error">
          Не удалось подтвердить выбор: {confirm.error.message}
        </div>
      )}
      <div className="review-actions">
        <button
          type="button"
          className="button primary"
          disabled={confirm.isPending}
          onClick={() => confirm.mutate(selected)}
        >
          {confirm.isPending ? 'Отправка…' : 'Продолжить'}
        </button>
      </div>
    </section>
  )
}
