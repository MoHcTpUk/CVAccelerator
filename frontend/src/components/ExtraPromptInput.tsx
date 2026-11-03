/** Matches JobsEndpoints.MaxExtraPromptLength on the server. */
export const MAX_EXTRA_PROMPT_LENGTH = 4000

interface Props {
  value: string
  onChange: (value: string) => void
}

/** The user's instructions for this vacancy: appended to the main adaptation prompt. */
export function ExtraPromptInput({ value, onChange }: Props) {
  return (
    <div className="field">
      {/* The tab heading names the field. */}
      <textarea
        aria-label="Дополнительные инструкции для агента"
        rows={5}
        value={value}
        maxLength={MAX_EXTRA_PROMPT_LENGTH}
        placeholder="Например: сделай упор на опыт с Kubernetes, не упоминай PHP"
        onChange={e => onChange(e.target.value)}
      />
      <div className="hint">
        Необязательно. Добавляется к основному промпту при адаптации. Символов: {value.length} из{' '}
        {MAX_EXTRA_PROMPT_LENGTH}
      </div>
    </div>
  )
}
