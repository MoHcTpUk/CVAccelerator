import { useState } from 'react'
import type { JobDto } from '../api/types'
import { useSelectSkills } from '../hooks/useReview'

interface Props {
  job: JobDto
}

/** What the user wants for a vacancy skill: claim it, leave it to the agent, or keep it out of the CV. */
type Choice = 'selected' | 'unselected' | 'excluded'

/**
 * The pause after the vacancy skills are extracted: for each skill the user picks a three-way toggle —
 * claim it in the CV, leave it to the agent, or exclude it — and goes on.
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
  // Everything is left to the agent at first; only the other choices are kept.
  const [choices, setChoices] = useState<ReadonlyMap<string, Choice>>(() => new Map())
  const confirm = useSelectSkills(job.id)

  const choiceOf = (term: string): Choice => choices.get(term) ?? 'unselected'
  const choose = (term: string, choice: Choice) =>
    setChoices(previous => {
      const next = new Map(previous)
      if (choice === 'unselected') next.delete(term)
      else next.set(term, choice)
      return next
    })
  const selectAll = () => setChoices(new Map(all.map(t => [t, 'selected'])))
  // "Все на усмотрение" keeps the exclusions: they are a deliberate choice.
  const unselectAll = () =>
    setChoices(previous => new Map([...previous].filter(([, choice]) => choice === 'excluded')))

  if (groups.length === 0) return <p className="hint">Навыки вакансии не извлечены.</p>

  const options: readonly { choice: Choice; icon: string; title: string }[] = [
    { choice: 'selected', icon: '✓', title: 'В CV: навык обязательно попадёт в CV' },
    {
      choice: 'unselected',
      icon: '~',
      title: job.invention.skills
        ? 'На усмотрение агента: использует, если хватит места'
        : 'На усмотрение агента: без придумывания навыков не попадёт в CV',
    },
    { choice: 'excluded', icon: '✕', title: 'Исключить: навык не попадёт в CV' },
  ]
  const selected = all.filter(t => choiceOf(t) === 'selected')
  const excluded = all.filter(t => choiceOf(t) === 'excluded')
  return (
    <section className="skill-selection" aria-label="Выбор навыков вакансии">
      <p className="hint">
        «В CV» (✓) — навык обязательно попадёт в CV, даже если его нет в базовом CV.{' '}
        {job.invention.skills
          ? '«На усмотрение» (~) — агент может использовать навык, если хватит места.'
          : '«На усмотрение» (~) — навык не попадёт в CV, даже если он есть в базовом CV.'}{' '}
        «Исключить» (✕) — навык не попадёт в CV ни при каких настройках, даже если он есть в базовом CV.
      </p>
      <div className="skill-selection-actions">
        <button type="button" className="link-button" onClick={selectAll}>
          Все в CV
        </button>
        <button type="button" className="link-button" onClick={unselectAll}>
          Все на усмотрение
        </button>
        <span className="hint">
          В CV {selected.length} из {all.length}
          {excluded.length > 0 && `, исключено ${excluded.length}`}
        </span>
      </div>
      {groups.map(group => (
        <fieldset key={group.title} className="skill-group">
          <legend>{group.title}</legend>
          {group.terms.map(term => {
            const choice = choiceOf(term)
            return (
              <span key={term} className={`skill-term ${choice}`}>
                <span className="skill-toggle" role="radiogroup" aria-label={`Навык ${term}`}>
                  {options.map(option => (
                    <button
                      key={option.choice}
                      type="button"
                      role="radio"
                      className={`skill-toggle-option ${option.choice}`}
                      aria-checked={choice === option.choice}
                      disabled={confirm.isPending}
                      title={option.title}
                      aria-label={option.title}
                      onClick={() => choose(term, option.choice)}
                    >
                      {option.icon}
                    </button>
                  ))}
                </span>
                <span className="skill-term-name">{term}</span>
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
