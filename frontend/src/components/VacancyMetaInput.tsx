import { isValidVacancyUrl } from '../lib/vacancyUrl'

interface Props {
  companyName: string
  vacancyUrl: string
  onCompanyNameChange: (value: string) => void
  onVacancyUrlChange: (value: string) => void
}

/** Optional company and vacancy link; both go to the application history. */
export function VacancyMetaInput({ companyName, vacancyUrl, onCompanyNameChange, onVacancyUrlChange }: Props) {
  const urlValid = isValidVacancyUrl(vacancyUrl)
  return (
    <div className="field-row">
      <div className="field">
        <label htmlFor="company-name">Компания</label>
        <input
          id="company-name"
          type="text"
          maxLength={200}
          value={companyName}
          placeholder="Необязательно"
          onChange={e => onCompanyNameChange(e.target.value)}
        />
      </div>
      <div className="field">
        <label htmlFor="vacancy-url">Ссылка на вакансию</label>
        <input
          id="vacancy-url"
          type="url"
          value={vacancyUrl}
          placeholder="https://… (необязательно)"
          aria-invalid={!urlValid}
          aria-describedby={urlValid ? undefined : 'vacancy-url-error'}
          onChange={e => onVacancyUrlChange(e.target.value)}
        />
        {!urlValid && (
          <div id="vacancy-url-error" role="alert" className="field-error">
            Ссылка должна начинаться с http:// или https://
          </div>
        )}
      </div>
    </div>
  )
}
