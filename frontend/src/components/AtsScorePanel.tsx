import type { AtsScoreDto } from '../api/types'

const format = (value: number | null) => (value === null ? 'не оценивается' : value.toFixed(1))

function KeywordList({ title, keywords }: { title: string; keywords: string[] }) {
  return keywords.length === 0 ? null : (
    <p>
      <strong>{title}:</strong> {keywords.join(', ')}
    </p>
  )
}

/** Keywords to add to the CV on the next refinement by an agent. */
export interface KeywordPicks {
  selected: string[]
  onChange: (selected: string[]) => void
}

function KeywordChecklist({ keywords, picks }: { keywords: string[]; picks: KeywordPicks }) {
  if (keywords.length === 0) return null
  const { selected, onChange } = picks
  const allSelected = keywords.every(k => selected.includes(k))
  const toggle = (keyword: string, checked: boolean) =>
    onChange(checked ? [...selected, keyword] : selected.filter(k => k !== keyword))
  return (
    <fieldset className="ats-keyword-picks">
      <legend>
        <strong>Нет в CV</strong>{' '}
        <button type="button" className="link-button" onClick={() => onChange(allSelected ? [] : keywords)}>
          {allSelected ? 'снять все' : 'выбрать все'}
        </button>
      </legend>
      {keywords.map(keyword => (
        <label key={keyword} className="ats-keyword-pick">
          <input type="checkbox" checked={selected.includes(keyword)} onChange={e => toggle(keyword, e.target.checked)} />
          {keyword}
        </label>
      ))}
      <div className="hint">
        {selected.length === 0
          ? 'Отметьте навыки — агент добавит их в CV при доработке.'
          : `Выбрано: ${selected.length}. Нажмите «Доработать агентом» под редактором.`}
      </div>
    </fieldset>
  )
}

/**
 * The ATS score of the job for the step header: base CV → current CV; the details open over the content, so the review
 * diff keeps its height. With `picks` (the CV can still be refined), the missing keywords can be picked for the agent.
 */
export function AtsScorePanel({ score, picks }: { score: AtsScoreDto; picks?: KeywordPicks }) {
  const { subScores } = score
  const rows: [string, number | null][] = [
    ['Ключевые слова (40%)', subScores.keywordMatch],
    ['Навыки (20%)', subScores.skillsCoverage],
    ['Название должности (15%)', subScores.titleMatch],
    ['Полнота разделов (15%)', subScores.sectionCompleteness],
    ['Единый формат дат (10%)', subScores.dateConsistency],
  ]
  return (
    <details className="ats-score">
      <summary className="ats-score-total">
        ATS score: {score.baseOverall.toFixed(1)} → {score.overall.toFixed(1)} из 100
        {picks && picks.selected.length > 0 && <span className="hint"> · выбрано {picks.selected.length}</span>}
      </summary>
      <div className="step-summary ats-score-details">
        <table className="ats-score-table">
          <tbody>
            {rows.map(([label, value]) => (
              <tr key={label}>
                <th scope="row">{label}</th>
                <td>{format(value)}</td>
              </tr>
            ))}
          </tbody>
        </table>
        {picks ? (
          <KeywordChecklist keywords={score.missingKeywords} picks={picks} />
        ) : (
          <KeywordList title="Нет в CV" keywords={score.missingKeywords} />
        )}
        <KeywordList title="Есть в базовом CV, но убрано" keywords={score.injectableKeywords} />
      </div>
    </details>
  )
}
