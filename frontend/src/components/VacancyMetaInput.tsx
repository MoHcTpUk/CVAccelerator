import { MAX_VACANCY_URL_LENGTH } from '../lib/vacancyUrl'

interface Props {
  companyName: string
  vacancyUrl: string
  onCompanyNameChange: (value: string) => void
  onVacancyUrlChange: (value: string) => void
}

/** Optional company and vacancy link (free text: a URL, an email…); both go to the application history. */
export function VacancyMetaInput({ companyName, vacancyUrl, onCompanyNameChange, onVacancyUrlChange }: Props) {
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
