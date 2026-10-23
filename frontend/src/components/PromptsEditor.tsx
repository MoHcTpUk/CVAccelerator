import { useState } from 'react'
import { asApiError } from '../api/client'
import type { PromptDto } from '../api/types'
import { usePrompts, useResetPrompt, useSavePrompt } from '../hooks/usePrompts'
import { ErrorPanel } from './ErrorPanel'

/** The AI prompts the user can edit; a saved text is used by the adaptations started afterwards. */
export function PromptsEditor() {
  const prompts = usePrompts()

  return (
    <section className="panel prompts-panel" aria-label="Промпты">
      <div className="panel-header">
        <h2>Промпты для AI</h2>
        <span className="hint">Сохранённый текст применяется к следующим запускам адаптации</span>
      </div>
      <ErrorPanel apiError={asApiError(prompts.error)} />
      {prompts.isLoading ? (
        <div className="hint">Загрузка…</div>
      ) : (
        prompts.data?.map(p => <PromptEditor key={p.id} prompt={p} />)
      )}
    </section>
  )
}

/** One prompt: its text, the placeholders it may use, saving, undoing unsaved edits and a reset to the default. */
function PromptEditor({ prompt }: { prompt: PromptDto }) {
  const save = useSavePrompt()
  const reset = useResetPrompt()
  const [draft, setDraft] = useState(prompt.text)
  // The draft follows the text on the server when it changes there (saved, reset).
  const [serverText, setServerText] = useState(prompt.text)
  if (prompt.text !== serverText) {
    setServerText(prompt.text)
    setDraft(prompt.text)
  }

  const dirty = draft !== prompt.text
  const empty = draft.trim() === ''
  const busy = save.isPending || reset.isPending
  const textId = `prompt-text-${prompt.id}`
  const errorId = `prompt-error-${prompt.id}`

  const resetToDefault = () => {
    if (!window.confirm(`Сбросить промпт «${prompt.title}» к тексту по умолчанию? Ваши изменения будут потеряны.`)) return
    save.reset()
    if (prompt.isCustomized) reset.mutate(prompt.id)
    else setDraft(prompt.defaultText)
  }

  return (
    <article className="prompt-editor" aria-labelledby={`prompt-title-${prompt.id}`}>
      <div className="prompt-editor-header">
        <h3 id={`prompt-title-${prompt.id}`}>{prompt.title}</h3>
        <span className={`badge ${prompt.isCustomized ? 'prompt-custom' : 'prompt-default'}`}>
          {prompt.isCustomized ? 'Изменён' : 'По умолчанию'}
        </span>
        <span className="hint mono">{prompt.version}</span>
      </div>
      <p className="hint">{prompt.description}</p>
      <ErrorPanel apiError={asApiError(save.error) ?? asApiError(reset.error)} />
      <div className="field">
        <label htmlFor={textId}>Текст промпта</label>
        <textarea
          id={textId}
          rows={24}
          className="mono"
          value={draft}
          spellCheck={false}
          aria-invalid={empty}
          aria-describedby={empty ? errorId : undefined}
          onChange={e => setDraft(e.target.value)}
        />
        <div className="hint">
          Символов: {draft.length}
          {dirty && ' · есть несохранённые изменения'}
          {!dirty && save.isSuccess && ' · сохранено'}
        </div>
        {empty && (
          <div id={errorId} role="alert" className="field-error">
            Промпт не может быть пустым
          </div>
        )}
      </div>
      {prompt.placeholders.length > 0 && (
        <div className="prompt-placeholders">
          <div className="hint">При запуске плейсхолдеры заменяются именами файлов:</div>
          <ul>
            {prompt.placeholders.map(p => (
              <li key={p.name}>
                <code>{p.name}</code> → <code>{p.value}</code> — {p.description}
                {!draft.includes(p.name) && <span className="prompt-unused"> · нет в тексте</span>}
              </li>
            ))}
          </ul>
        </div>
      )}
      <div className="prompt-actions">
        <button
          type="button"
          className="button secondary"
          disabled={busy || (!prompt.isCustomized && draft === prompt.defaultText)}
          title="Вернуть встроенный текст промпта"
          onClick={resetToDefault}
        >
          Сбросить по умолчанию
        </button>
        <button type="button" className="button secondary" disabled={busy || !dirty} onClick={() => setDraft(prompt.text)}>
          Отменить изменения
        </button>
        <button
          type="button"
          className="button primary"
          disabled={busy || !dirty || empty}
          onClick={() => {
            reset.reset()
            save.mutate({ id: prompt.id, text: draft })
          }}
        >
          {save.isPending ? 'Сохранение…' : 'Сохранить'}
        </button>
      </div>
    </article>
  )
}
