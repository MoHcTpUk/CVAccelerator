import type { ChangeEvent } from 'react'
import { writeStorage } from '../hooks/useLocalStorage'
import { validateCv, type CvValidation } from '../lib/cvValidation'

export const BASE_CV_STORAGE_KEY = 'cvacc.baseCv'

interface Props {
  value: string
  onChange: (value: string, validation: CvValidation) => void
}

/** JSON Resume from a `.json` file or pasted text; a valid CV is remembered in `localStorage`. */
export function BaseCvInput({ value, onChange }: Props) {
  const validation = validateCv(value)

  const update = (text: string) => {
    const result = validateCv(text)
    if (result.status === 'valid') writeStorage('localStorage', BASE_CV_STORAGE_KEY, text)
    onChange(text, result)
  }

  const loadFile = async (e: ChangeEvent<HTMLInputElement>) => {
    const input = e.currentTarget
    const file = input.files?.[0]
    if (!file) return
    update(await file.text())
    input.value = ''
  }

  return (
    <div className="field">
      <label htmlFor="base-cv-text">Базовое CV (JSON Resume)</label>
      <div className="file-row">
        <label className="button secondary file-button">
          Загрузить .json
          <input type="file" accept=".json,application/json" aria-label="Файл CV" onChange={loadFile} />
        </label>
        {validation.status === 'valid' && <span className="ok">JSON корректен</span>}
      </div>
      <textarea
        id="base-cv-text"
        rows={10}
        className="mono"
        value={value}
        spellCheck={false}
        placeholder='{ "basics": { "name": "…" }, "work": [ … ] }'
        aria-invalid={validation.status === 'invalid'}
        aria-describedby={validation.status === 'invalid' ? 'base-cv-error' : undefined}
        onChange={e => update(e.target.value)}
      />
      {validation.status === 'invalid' && (
        <div id="base-cv-error" role="alert" className="field-error">
          {validation.error}
        </div>
      )}
    </div>
  )
}
