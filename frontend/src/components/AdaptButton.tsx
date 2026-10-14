import { canAdapt, hasVacancy, type AdaptConditions } from '../lib/adaptConditions'

interface Props extends AdaptConditions {
  onClick: () => void
}

export function AdaptButton({ onClick, ...conditions }: Props) {
  const busy = conditions.submitting || conditions.jobStatus === 'Queued' || conditions.jobStatus === 'Running'
  const label = hasVacancy(conditions) ? 'Адаптировать' : 'Сгенерировать без адаптации'
  return (
    <button
      type="button"
      className="button primary"
      disabled={!canAdapt(conditions)}
      title={conditions.alreadyGenerated ? 'Исходные данные не менялись после последней генерации' : undefined}
      onClick={onClick}
    >
      {busy ? `${label}…` : label}
    </button>
  )
}
