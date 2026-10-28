import { Fragment, useDeferredValue, useId } from 'react'
import { useApplications } from '../hooks/useApplications'
import { formatDate, MIN_COMPANY_MATCH_LENGTH, sentBefore } from '../lib/applications'
import { MAX_VACANCY_URL_LENGTH } from '../lib/vacancyUrl'

/** More matches are only counted. */
const MAX_SHOWN_MATCHES = 3

interface Props {
  companyName: string
  vacancyUrl: string
  /** The current job: its own application is not reported as sent before. */
  jobId: string | null
  onCompanyNameChange: (value: string) => void
  onVacancyUrlChange: (value: string) => void
  /** Shows an application from the «Уже отправляли» notice in the history. */
  onOpenApplication: (id: number) => void
}

/** Optional company and vacancy link (free text: a URL, an email…); both go to the application history. */
export function VacancyMetaInput({
  companyName,
  vacancyUrl,
  jobId,
  onCompanyNameChange,
  onVacancyUrlChange,
  onOpenApplication,
}: Props) {
  const id = useId()
  return (
    <div className="field-row">
      <div className="field">
        <label htmlFor={`${id}company`}>Компания</label>
        <input
          id={`${id}company`}
          type="text"
          maxLength={200}
          value={companyName}
          placeholder="Необязательно"
          onChange={e => onCompanyNameChange(e.target.value)}
        />
        <SentBeforeNotice companyName={companyName} jobId={jobId} onOpen={onOpenApplication} />
      </div>
      <div className="field">
        <label htmlFor={`${id}url`}>Ссылка на вакансию</label>
        <input
          id={`${id}url`}
          type="text"
          maxLength={MAX_VACANCY_URL_LENGTH}
          value={vacancyUrl}
          placeholder="https://…, email или заметка (необязательно)"
          onChange={e => onVacancyUrlChange(e.target.value)}
        />
      </div>
    </div>
  )
}

/**
 * Warns while typing that the company (a partial or a longer name is enough) is already in the application history;
 * a click on an application shows it there.
 */
function SentBeforeNotice({
  companyName,
  jobId,
  onOpen,
}: {
  companyName: string
  jobId: string | null
  onOpen: (id: number) => void
}) {
  // The search runs behind typing; the history is loaded once a name is long enough, a failed load shows nothing.
  const name = useDeferredValue(companyName)
  const applications = useApplications(name.trim().length >= MIN_COMPANY_MATCH_LENGTH)
  const matches = sentBefore(applications.data ?? [], name, jobId)
  if (matches.length === 0) return null

  const shown = matches.slice(0, MAX_SHOWN_MATCHES)
  return (
    <div className="sent-before" role="status">
      Уже отправляли{matches.length > 1 && ` (${matches.length})`}:{' '}
      {shown.map((a, i) => (
        <Fragment key={a.id}>
          {i > 0 && '; '}
          <button type="button" className="sent-before-link" title="Показать в истории" onClick={() => onOpen(a.id)}>
            «{a.companyName}» — {formatDate(a.submittedAt)}
          </button>
        </Fragment>
      ))}
      {matches.length > shown.length && ` и ещё ${matches.length - shown.length}`}
    </div>
  )
}
