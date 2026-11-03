import { type ChangeEvent, useId } from 'react'
import type { AutosavedText } from '../hooks/useAutosavedText'
import { validateCv } from '../lib/cvValidation'
import { AutosaveHint } from './AutosaveHint'

/** JSON Resume from a `.json` file or pasted text; a valid CV is saved on the server as the user types. */
export function BaseCvInput({ text }: { text: AutosavedText }) {
  const validation = validateCv(text.value)
  const id = useId()

  const loadFile = async (e: ChangeEvent<HTMLInputElement>) => {
    const input = e.currentTarget
    const file = input.files?.[0]
    if (!file) return
    text.edit(await file.text())
    input.value = ''
  }

  const formatted = validation.status === 'valid' ? JSON.stringify(validation.cv, null, 2) : null
  const format = () => {
    if (formatted !== null) text.edit(formatted)
  }

  return (
    <div className="field">
      <label htmlFor={id}>Базовое CV (JSON Resume)</label>
      <div className="file-row">
        <label className="button secondary file-button">
          Загрузить .json
          <input
            type="file"
            accept=".json,application/json"
            aria-label="Файл CV"
            disabled={!text.ready}
            onChange={loadFile}
          />
        </label>
        <button
          type="button"
          className="button secondary"
          disabled={!text.ready || formatted === null || formatted === text.value}
          title="Отформатировать JSON с отступами"
          onClick={format}
        >
          Форматировать JSON
        </button>
        {validation.status === 'valid' && <span className="ok">JSON корректен</span>}
        <AutosaveHint text={text} />
      </div>
      <textarea
        id={id}
        rows={10}
        className="mono"
        value={text.value}
        spellCheck={false}
        disabled={!text.ready}
        placeholder={text.ready ? '{ "basics": { "name": "…" }, "work": [ … ] }' : 'Загрузка…'}
        aria-invalid={validation.status === 'invalid'}
        aria-describedby={validation.status === 'invalid' ? `${id}error` : undefined}
        onChange={e => text.edit(e.target.value)}
      />
      {validation.status === 'invalid' && (
        <div id={`${id}error`} role="alert" className="field-error">
          {validation.error} — CV не сохраняется, пока JSON некорректен
        </div>
      )}
    </div>
  )
}
