import { type KeyboardEvent, useState } from 'react'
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
        prompts.data && prompts.data.length > 0 && <PromptTabs prompts={prompts.data} />
      )}
    </section>
  )
}

/** Vertical tabs on the left, one per prompt; all editors stay mounted so unsaved drafts survive a tab switch. */
function PromptTabs({ prompts }: { prompts: PromptDto[] }) {
  const [selectedId, setSelectedId] = useState(prompts[0].id)
  const selected = prompts.some(p => p.id === selectedId) ? selectedId : prompts[0].id

  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    const index = prompts.findIndex(p => p.id === selected)
    let next: number | null = null
    if (e.key === 'ArrowDown') next = (index + 1) % prompts.length
    else if (e.key === 'ArrowUp') next = (index - 1 + prompts.length) % prompts.length
    else if (e.key === 'Home') next = 0
    else if (e.key === 'End') next = prompts.length - 1
    if (next === null) return
    e.preventDefault()
    setSelectedId(prompts[next].id)
    document.getElementById(`prompt-tab-${prompts[next].id}`)?.focus()
  }

  return (
    <div className="prompts-layout">
      <div className="prompt-tabs" role="tablist" aria-orientation="vertical" aria-label="Промпты" onKeyDown={onKeyDown}>
        {prompts.map(p => (
          <button
            key={p.id}
            id={`prompt-tab-${p.id}`}
            type="button"
            role="tab"
            className="prompt-tab"
            aria-selected={p.id === selected}
            aria-controls={`prompt-tabpanel-${p.id}`}
            tabIndex={p.id === selected ? 0 : -1}
            onClick={() => setSelectedId(p.id)}
          >
            <span className="prompt-tab-label">{p.title}</span>
            <span className={`prompt-tab-state ${p.isCustomized ? 'prompt-custom' : 'prompt-default'}`}>
              {p.isCustomized ? 'Изменён' : 'По умолчанию'}
            </span>
          </button>
        ))}
      </div>
      {prompts.map(p => (
        <div
          key={p.id}
          id={`prompt-tabpanel-${p.id}`}
          role="tabpanel"
          className="prompt-tabpanel"
          aria-labelledby={`prompt-tab-${p.id}`}
          hidden={p.id !== selected}
        >
          <PromptEditor prompt={p} />
        </div>
      ))}
    </div>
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
