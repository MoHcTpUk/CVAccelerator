import type { ChangeEvent } from 'react'
import type { AutosavedText } from '../hooks/useAutosavedText'
import { validateCv } from '../lib/cvValidation'
import { AutosaveHint } from './AutosaveHint'

/** JSON Resume from a `.json` file or pasted text; a valid CV is saved on the server as the user types. */
export function BaseCvInput({ text }: { text: AutosavedText }) {
  const validation = validateCv(text.value)

  const loadFile = async (e: ChangeEvent<HTMLInputElement>) => {
    const input = e.currentTarget
    const file = input.files?.[0]
    if (!file) return
    text.edit(await file.text())
    input.value = ''
  }

  return (
    <div className="field">
      <label htmlFor="base-cv-text">Базовое CV (JSON Resume)</label>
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
        {validation.status === 'valid' && <span className="ok">JSON корректен</span>}
        <AutosaveHint text={text} />
      </div>
      <textarea
        id="base-cv-text"
        rows={10}
        className="mono"
        value={text.value}
        spellCheck={false}
        disabled={!text.ready}
        placeholder={text.ready ? '{ "basics": { "name": "…" }, "work": [ … ] }' : 'Загрузка…'}
        aria-invalid={validation.status === 'invalid'}
        aria-describedby={validation.status === 'invalid' ? 'base-cv-error' : undefined}
        onChange={e => text.edit(e.target.value)}
      />
      {validation.status === 'invalid' && (
        <div id="base-cv-error" role="alert" className="field-error">
          {validation.error} — CV не сохраняется, пока JSON некорректен
        </div>
      )}
    </div>
  )
}
