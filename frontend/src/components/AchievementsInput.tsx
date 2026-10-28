import { useId } from 'react'
import type { AutosavedText } from '../hooks/useAutosavedText'
import { AutosaveHint } from './AutosaveHint'

/** The user's notes on achievements and completed tasks: the agent's source material for work highlights. */
export function AchievementsInput({ text }: { text: AutosavedText }) {
  const id = useId()
  return (
    <div className="field">
      <div className="file-row">
        <label htmlFor={id}>Достижения по работе</label>
        <AutosaveHint text={text} />
      </div>
      <textarea
        id={id}
        rows={8}
        value={text.value}
        disabled={!text.ready}
        placeholder={
          text.ready
            ? 'Navi Group:\n- перевёл генерацию отчётов на Hangfire, отчёты строятся в 3 раза быстрее\n- …\nMYRTEX:\n- …'
            : 'Загрузка…'
        }
        onChange={e => text.edit(e.target.value)}
      />
      <div className="hint">
        Необязательно. Агент берёт их за основу пунктов опыта: группируйте по компаниям, без компании — относятся к
        последнему месту работы. Текст хранится на сервере и сохраняется автоматически.
      </div>
    </div>
  )
}
