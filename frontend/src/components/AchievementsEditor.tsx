import { type KeyboardEvent, useId, useState } from 'react'
import type { AutosavedText } from '../hooks/useAutosavedText'
import {
  achievementsTabLabel,
  type JobAchievements,
  parseAchievements,
  serializeAchievements,
} from '../lib/achievements'
import { AutosaveHint } from './AutosaveHint'

/**
 * The user's achievements, one tab per job: the agent's source material for work highlights. «+» adds a job; all of
 * them are joined into one text for the adaptation prompt. Saved on the server as the user types.
 */
export function AchievementsEditor({ text }: { text: AutosavedText }) {
  const scope = useId()
  const entries = parseAchievements(text.value)
  const [selectedIndex, setSelectedIndex] = useState(0)
  const selected = Math.min(selectedIndex, entries.length - 1)
  const entry = entries[selected]

  const save = (next: JobAchievements[]) => text.edit(serializeAchievements(next))
  const update = (changes: Partial<JobAchievements>) =>
    save(entries.map((e, i) => (i === selected ? { ...e, ...changes } : e)))
  const add = () => {
    save([...entries, { job: '', text: '' }])
    setSelectedIndex(entries.length)
  }
  const remove = (index: number) => {
    const e = entries[index]
    const filled = e.job.trim() !== '' || e.text.trim() !== ''
    if (filled && !window.confirm(`Удалить «${achievementsTabLabel(e, index)}» и её достижения?`)) return
    save(entries.filter((_, i) => i !== index))
    if (selected >= index && selected > 0) setSelectedIndex(selected - 1)
  }

  const tabId = (index: number) => `${scope}job-tab-${index}`
  const panelId = `${scope}job-panel`
  const move = (e: KeyboardEvent<HTMLDivElement>) => {
    const next = { ArrowRight: selected + 1, ArrowLeft: selected - 1, Home: 0, End: entries.length - 1 }[e.key]
    if (next === undefined) return
    e.preventDefault()
    const index = (next + entries.length) % entries.length
    setSelectedIndex(index)
    document.getElementById(tabId(index))?.focus()
  }

  return (
    <div className="form">
      <div className="file-row">
        <span className="hint">
          Необязательно. Агент берёт их за основу пунктов опыта у соответствующего места работы. Все вкладки
          объединяются в один текст для промпта. Хранится на сервере и сохраняется автоматически.
        </span>
        <AutosaveHint text={text} />
      </div>
      <div className="vacancy-bar">
        <div className="vacancy-tabs" role="tablist" aria-label="Места работы" onKeyDown={move}>
          {entries.map((e, index) => {
            const active = index === selected
            const label = achievementsTabLabel(e, index)
            return (
              <div key={index} className={`vacancy-tab${active ? ' active' : ''}`} role="presentation">
                <button
                  id={tabId(index)}
                  type="button"
                  role="tab"
                  aria-selected={active}
                  aria-controls={active ? panelId : undefined}
                  tabIndex={active ? 0 : -1}
                  className="vacancy-tab-select"
                  title={label}
                  onClick={() => setSelectedIndex(index)}
                >
                  <span className="vacancy-tab-label">{label}</span>
                </button>
                {entries.length > 1 && (
                  <button
                    type="button"
                    className="vacancy-tab-close"
                    title="Удалить работу"
                    aria-label={`Удалить «${label}»`}
                    disabled={!text.ready}
                    onClick={() => remove(index)}
                  >
                    ×
                  </button>
                )}
              </div>
            )
          })}
        </div>
        <button
          type="button"
          className="vacancy-add"
          title="Добавить работу"
          aria-label="Добавить работу"
          disabled={!text.ready}
          onClick={add}
        >
          +
        </button>
      </div>
      <div className="form" role="tabpanel" id={panelId} aria-labelledby={tabId(selected)}>
        <div className="field">
          <label htmlFor={`${scope}job`}>Название работы</label>
          <input
            id={`${scope}job`}
            type="text"
            value={entry.job}
            disabled={!text.ready}
            placeholder={text.ready ? 'Navi Group, Senior .NET Developer' : 'Загрузка…'}
            onChange={e => update({ job: e.target.value })}
          />
          <div className="hint">Компания (и должность), как в базовом CV. Без названия — последнее место работы.</div>
        </div>
        <div className="field">
          <label htmlFor={`${scope}text`}>Достижения</label>
          <textarea
            id={`${scope}text`}
            rows={12}
            value={entry.text}
            disabled={!text.ready}
            placeholder={
              text.ready
                ? '- перевёл генерацию отчётов на Hangfire, отчёты строятся в 3 раза быстрее\n- …'
                : 'Загрузка…'
            }
            onChange={e => update({ text: e.target.value })}
          />
        </div>
      </div>
    </div>
  )
}
