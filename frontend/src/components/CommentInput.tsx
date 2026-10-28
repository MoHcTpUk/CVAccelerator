import { useId } from 'react'
import { MAX_COMMENT_LENGTH } from '../lib/applications'

interface Props {
  value: string
  onChange: (value: string) => void
  /** Set once the job's CV is recorded in the history together with the comment. */
  applicationId: number | null
  onOpenApplication: (applicationId: number) => void
}

/** The note to the application; it is saved in the history when «Отправлено» is pressed. */
export function CommentInput({ value, onChange, applicationId, onOpenApplication }: Props) {
  const submitted = applicationId !== null
  const id = useId()
  return (
    <div className="field">
      <label htmlFor={id}>Комментарий к подаче</label>
      <textarea
        id={id}
        rows={6}
        value={value}
        maxLength={MAX_COMMENT_LENGTH}
        readOnly={submitted}
        placeholder="Например: откликнулся через рекрутера, зарплатная вилка, контакты"
        onChange={e => onChange(e.target.value)}
      />
      <div className="hint">
        {submitted ? (
          <>
            Сохранён в истории вместе с подачей. Изменить можно в{' '}
            <button type="button" className="sent-before-link" onClick={() => onOpenApplication(applicationId)}>
              «Истории»
            </button>
            .
          </>
        ) : (
          `Необязательно. Сохранится в истории при нажатии «Отправлено». Символов: ${value.length} из ${MAX_COMMENT_LENGTH}`
        )}
      </div>
    </div>
  )
}
