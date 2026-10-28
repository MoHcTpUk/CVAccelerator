import type { AutosavedText } from '../hooks/useAutosavedText'

/** What happened to the last edit of a field saved on the server as the user types. */
export function AutosaveHint({ text }: { text: AutosavedText }) {
  switch (text.status) {
    case 'saving':
      return <span className="hint">Сохранение…</span>
    case 'saved':
      return <span className="ok">Сохранено</span>
    case 'unsaved':
      return <span className="hint">Не сохранено</span>
    case 'error':
      return (
        <span className="field-error" role="alert">
          Не сохранено: {text.error?.message}
        </span>
      )
    default:
      return null
  }
}
