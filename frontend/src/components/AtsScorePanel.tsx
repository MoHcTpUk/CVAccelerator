import type { AtsScoreDto } from '../api/types'

const format = (value: number | null) => (value === null ? 'не оценивается' : value.toFixed(1))

function KeywordList({ title, keywords }: { title: string; keywords: string[] }) {
  return keywords.length === 0 ? null : (
    <p>
      <strong>{title}:</strong> {keywords.join(', ')}
    </p>
  )
}

/** The ATS score of the job for the step header: base CV → current CV; the details open over the content, so the review diff keeps its height. */
export function AtsScorePanel({ score }: { score: AtsScoreDto }) {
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
        <KeywordList title="Нет в CV" keywords={score.missingKeywords} />
        <KeywordList title="Есть в базовом CV, но убрано" keywords={score.injectableKeywords} />
      </div>
    </details>
  )
}
