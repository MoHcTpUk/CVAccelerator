interface Props {
  value: string
  onChange: (value: string) => void
}

export function VacancyInput({ value, onChange }: Props) {
  return (
    <div className="field">
      <label htmlFor="vacancy-text">Текст вакансии</label>
      <textarea
        id="vacancy-text"
        rows={12}
        value={value}
        placeholder="Вставьте описание вакансии"
        onChange={e => onChange(e.target.value)}
      />
      <div className="hint">
        Символов: {value.length}
        {value.trim() === '' && ' · без вакансии PDF соберётся из базового CV без адаптации'}
      </div>
    </div>
  )
}
