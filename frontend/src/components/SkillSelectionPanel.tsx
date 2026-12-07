import { useState } from 'react'
import type { JobDto } from '../api/types'
import { useSelectSkills } from '../hooks/useReview'

/** What the user wants for a vacancy skill: claim it, leave it to the agent, or keep it out of the CV. */
type Choice = 'selected' | 'unselected' | 'excluded'

/** The choice to send: the selected and the excluded terms, the rest is left to the agent. */
export interface SkillChoice {
  selected: string[]
  excluded: string[]
}

/** Regeneration of the CV with an edited choice, once the job is past the pause (or never paused). */
export interface SkillRegeneration {
  /** Starts a new job with the job's terms and this choice. */
  onRegenerate: (choice: SkillChoice) => void
  /** Why a new job cannot be started now (e.g. the job is still running); null — it can. */
  disabledReason: string | null
  pending: boolean
  /** Whether the new job may use unselected skills: the skill invention chosen in the footer. */
  inventSkills: boolean
}

interface Props {
  job: JobDto
  /** Set once the job no longer waits for the choice: the panel shows the choice made and offers to regenerate. */
  regeneration?: SkillRegeneration
}

/**
 * The job's choice as toggles: unselected terms are left out of the map. Without a choice yet, while the job waits for
 * it (`preselect`), the terms found in the base CV start as selected; a job that ran without a choice shows none.
 */
function initialChoices(job: JobDto, preselect: boolean): Map<string, Choice> {
  const selection = job.skillSelection
  if (!selection) {
    if (!preselect) return new Map()
    return new Map<string, Choice>((job.jobKeywords?.inCv ?? []).map(m => [m.term, 'selected'] as const))
  }
  return new Map<string, Choice>([
    ...selection.selected.map(t => [t, 'selected'] as const),
    ...(selection.excluded ?? []).map(t => [t, 'excluded'] as const),
  ])
}

/**
 * The vacancy skills with a three-way toggle each — claim it in the CV, leave it to the agent, or exclude it. While the
 * job waits for the choice, the user confirms it and the job goes on. Afterwards the panel shows the choice the CV was
 * made with, and an edited choice starts a new job with the same terms (`regeneration`).
 */
export function SkillSelectionPanel({ job, regeneration }: Props) {
  const keywords = job.jobKeywords
  const groups = keywords
    ? [
        { title: 'Обязательные', terms: keywords.requiredSkills },
        { title: 'Желательные', terms: keywords.preferredSkills },
        { title: 'Ключевые слова', terms: keywords.keywords },
      ].filter(g => g.terms.length > 0)
    : []
  const all = groups.flatMap(g => g.terms)
  // Where the base CV has each term: a hint next to it, in the pause and afterwards.
  const evidence = new Map((keywords?.inCv ?? []).map(m => [m.term, m.evidence] as const))
  // The terms found in the base CV are claimed at first, the rest left to the agent (or as the job's choice); only the
  // choices other than "on discretion" are kept.
  const [choices, setChoices] = useState<ReadonlyMap<string, Choice>>(() => initialChoices(job, !regeneration))
  const confirm = useSelectSkills(job.id)
  const pending = regeneration ? regeneration.pending : confirm.isPending
  const inventSkills = regeneration ? regeneration.inventSkills : job.invention.skills

  // Terms compare case-insensitively on the server; the job's choice keeps the extracted spelling.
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
  const resetToJob = () => setChoices(initialChoices(job, !regeneration))

  if (groups.length === 0) return <p className="hint">Навыки вакансии не извлечены.</p>

  const options: readonly { choice: Choice; icon: string; title: string }[] = [
    { choice: 'selected', icon: '✓', title: 'В CV: навык обязательно попадёт в CV' },
    {
      choice: 'unselected',
      icon: '~',
      title: inventSkills
        ? 'На усмотрение агента: использует, если хватит места'
        : 'На усмотрение агента: без придумывания навыков не попадёт в CV',
    },
    { choice: 'excluded', icon: '✕', title: 'Исключить: навык не попадёт в CV' },
  ]
  const selected = all.filter(t => choiceOf(t) === 'selected')
  const excluded = all.filter(t => choiceOf(t) === 'excluded')
  const initial = initialChoices(job, !regeneration)
  const changed = all.some(t => (initial.get(t) ?? 'unselected') !== choiceOf(t))
  return (
    <section className="skill-selection" aria-label="Выбор навыков вакансии">
      {regeneration && (
        <p className="hint">
          {job.skillSelection
            ? 'С этим выбором навыков сделано CV.'
            : 'Навыки не выбирались: все были на усмотрение агента.'}{' '}
          Измените выбор и перегенерируйте CV: запустится новая адаптация с текущими настройками, без повторного
          извлечения навыков.
        </p>
      )}
      <p className="hint">
        «В CV» (✓) — навык обязательно попадёт в CV, даже если его нет в базовом CV.{' '}
        {inventSkills
          ? '«На усмотрение» (~) — агент может использовать навык, если хватит места.'
          : '«На усмотрение» (~) — навык не попадёт в CV, даже если он есть в базовом CV.'}{' '}
        «Исключить» (✕) — навык не попадёт в CV ни при каких настройках, даже если он есть в базовом CV.
        {!regeneration && evidence.size > 0 && ' Навыки, найденные в базовом CV (метка «в CV»), уже отмечены «В CV».'}
      </p>
      <div className="skill-selection-actions">
        <button type="button" className="link-button" onClick={selectAll}>
          Все в CV
        </button>
        <button type="button" className="link-button" onClick={unselectAll}>
          Все на усмотрение
        </button>
        {regeneration && changed && (
          <button type="button" className="link-button" onClick={resetToJob}>
            Вернуть выбор задачи
          </button>
        )}
        <span className="hint">
          В CV {selected.length} из {all.length}
          {excluded.length > 0 && `, исключено ${excluded.length}`}
          {regeneration && changed && ' · выбор изменён'}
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
                      disabled={pending}
                      title={option.title}
                      aria-label={option.title}
                      onClick={() => choose(term, option.choice)}
                    >
                      {option.icon}
                    </button>
                  ))}
                </span>
                <span className="skill-term-name">{term}</span>
                {evidence.has(term) && (
                  <span className="skill-in-cv" title={`В базовом CV: «${evidence.get(term)}»`}>
                    в CV
                  </span>
                )}
              </span>
            )
          })}
        </fieldset>
      ))}
      {!regeneration && confirm.error && (
        <div role="alert" className="field-error">
          Не удалось подтвердить выбор: {confirm.error.message}
        </div>
      )}
      <div className="review-actions">
        {regeneration ? (
          <>
            {regeneration.disabledReason && <span className="hint">{regeneration.disabledReason}</span>}
            <button
              type="button"
              className="button primary"
              disabled={pending || regeneration.disabledReason !== null}
              onClick={() => regeneration.onRegenerate({ selected, excluded })}
            >
              {pending ? 'Запуск…' : 'Перегенерировать с этим выбором'}
            </button>
          </>
        ) : (
          <button
            type="button"
            className="button primary"
            disabled={pending}
            onClick={() => confirm.mutate({ selected, excluded })}
          >
            {pending ? 'Отправка…' : 'Продолжить'}
          </button>
        )}
      </div>
    </section>
  )
}
