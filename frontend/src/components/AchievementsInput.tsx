export const ACHIEVEMENTS_STORAGE_KEY = 'cvacc.achievements'

interface Props {
  value: string
  /** The server's default file (`Achievements:DefaultFile`); empty when none is configured or not loaded yet. */
  defaultText: string
  /** The user changed the text: it no longer follows the default file. */
  edited: boolean
  onChange: (value: string) => void
  onUseDefault: () => void
}

/** The user's notes on achievements and completed tasks: the agent's source material for work highlights. */
export function AchievementsInput({ value, defaultText, edited, onChange, onUseDefault }: Props) {
  const useDefault = () => {
    if (!window.confirm('Заменить текст достижений содержимым файла по умолчанию? Ваши изменения будут потеряны.')) return
    onUseDefault()
  }

  return (
    <div className="field">
      <label htmlFor="achievements-text">Достижения по работе</label>
      {defaultText !== '' && (
        <div className="file-row">
          <button type="button" className="button secondary" disabled={!edited} onClick={useDefault}>
            Взять из файла
          </button>
          <span className="hint">{edited ? 'Изменено вами' : 'Из файла Achievements:DefaultFile'}</span>
        </div>
      )}
      <textarea
        id="achievements-text"
        rows={8}
        value={value}
        placeholder={'Navi Group:\n- перевёл генерацию отчётов на Hangfire, отчёты строятся в 3 раза быстрее\n- …\nMYRTEX:\n- …'}
        onChange={e => onChange(e.target.value)}
      />
      <div className="hint">
        Необязательно. Агент берёт их за основу пунктов опыта: группируйте по компаниям, без компании — относятся к
        последнему месту работы. Поле заполняется из файла Achievements:DefaultFile, если он задан; ваши правки
        запоминаются в браузере. Пустое поле — агент получит этот файл.
      </div>
    </div>
  )
}
