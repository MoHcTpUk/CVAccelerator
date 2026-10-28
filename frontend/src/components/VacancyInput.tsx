import { useId } from 'react'

interface Props {
  value: string
  onChange: (value: string) => void
}

export function VacancyInput({ value, onChange }: Props) {
  const id = useId()
  return (
    <div className="field">
      <label htmlFor={id}>Текст вакансии</label>
      <textarea
        id={id}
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
