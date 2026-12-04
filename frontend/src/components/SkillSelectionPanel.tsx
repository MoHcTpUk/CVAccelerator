import { useState } from 'react'
import type { JobDto } from '../api/types'
import { useSelectSkills } from '../hooks/useReview'

interface Props {
  job: JobDto
}

/** What the user wants for a vacancy skill: claim it, leave it to the agent, or keep it out of the CV. */
type Choice = 'selected' | 'unselected' | 'excluded'

/**
 * The pause after the vacancy skills are extracted: the user marks the skills to claim in the CV, excludes the ones
 * that must not be in it, and goes on.
 */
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
  // Everything is selected at first; only the other choices are kept.
  const [choices, setChoices] = useState<ReadonlyMap<string, Choice>>(() => new Map())
  const confirm = useSelectSkills(job.id)

  const choiceOf = (term: string): Choice => choices.get(term) ?? 'selected'
  const choose = (term: string, choice: Choice) =>
    setChoices(previous => {
      const next = new Map(previous)
      if (choice === 'selected') next.delete(term)
      else next.set(term, choice)
      return next
    })
  // "Снять все" keeps the exclusions: they are a deliberate choice.
  const unselectAll = () =>
    setChoices(previous => new Map(all.map(t => [t, previous.get(t) === 'excluded' ? 'excluded' : 'unselected'])))

  if (groups.length === 0) return <p className="hint">Навыки вакансии не извлечены.</p>

  const selected = all.filter(t => choiceOf(t) === 'selected')
  const excluded = all.filter(t => choiceOf(t) === 'excluded')
  return (
    <section className="skill-selection" aria-label="Выбор навыков вакансии">
      <p className="hint">
        Отмеченные навыки обязательно попадут в CV, даже если их нет в базовом CV.{' '}
        {job.invention.skills
          ? 'Неотмеченные агент может использовать, если хватит места.'
          : 'Неотмеченные не попадут в CV, даже если они есть в базовом CV.'}{' '}
        Исключённые (✕) не попадут в CV ни при каких настройках, даже если они есть в базовом CV.
      </p>
      <div className="skill-selection-actions">
        <button type="button" className="link-button" onClick={() => setChoices(new Map())}>
          Отметить все
        </button>
        <button type="button" className="link-button" onClick={unselectAll}>
          Снять все
        </button>
        <span className="hint">
          Отмечено {selected.length} из {all.length}
          {excluded.length > 0 && `, исключено ${excluded.length}`}
        </span>
      </div>
      {groups.map(group => (
        <fieldset key={group.title} className="skill-group">
          <legend>{group.title}</legend>
          {group.terms.map(term => {
            const choice = choiceOf(term)
            const isExcluded = choice === 'excluded'
            return (
              <span key={term} className={isExcluded ? 'skill-term excluded' : 'skill-term'}>
                <label className="checkbox">
                  <input
                    type="checkbox"
                    checked={choice === 'selected'}
                    disabled={confirm.isPending}
                    onChange={e => choose(term, e.target.checked ? 'selected' : 'unselected')}
                  />
                  {term}
                </label>
                <button
                  type="button"
                  className="skill-exclude"
                  aria-pressed={isExcluded}
                  disabled={confirm.isPending}
                  title={isExcluded ? 'Вернуть навык' : 'Исключить: навык не попадёт в CV'}
                  aria-label={isExcluded ? `Вернуть навык ${term}` : `Исключить навык ${term}`}
                  onClick={() => choose(term, isExcluded ? 'unselected' : 'excluded')}
                >
                  ✕
                </button>
              </span>
            )
          })}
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
          onClick={() => confirm.mutate({ selected, excluded })}
        >
          {confirm.isPending ? 'Отправка…' : 'Продолжить'}
        </button>
      </div>
    </section>
  )
}
