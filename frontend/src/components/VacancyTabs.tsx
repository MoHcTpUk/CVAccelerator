import type { KeyboardEvent } from 'react'
import type { JobDto } from '../api/types'
import { useCachedJob } from '../hooks/useJob'
import { jobIcons, jobLabels, stepIcons } from '../lib/pipeline'
import { vacancyLabel, vacancyPanelId, vacancyTabId, type VacancyTab } from '../lib/vacancyTabs'

interface Props {
  tabs: VacancyTab[]
  selected: number
  onSelect: (id: number) => void
  onAdd: () => void
  /** `job` — the vacancy's job as last fetched, if any. */
  onClose: (tab: VacancyTab, job: JobDto | undefined) => void
}

/**
 * One tab per vacancy with the status of its job, so the jobs running side by side are seen at a glance; «+» opens
 * a new vacancy. Arrows / Home / End move between the tabs (WAI-ARIA tabs pattern).
 */
export function VacancyTabs({ tabs, selected, onSelect, onAdd, onClose }: Props) {
  const move = (e: KeyboardEvent<HTMLDivElement>) => {
    const index = tabs.findIndex(t => t.id === selected)
    const next = { ArrowRight: index + 1, ArrowLeft: index - 1, Home: 0, End: tabs.length - 1 }[e.key]
    if (next === undefined) return
    e.preventDefault()
    const tab = tabs[(next + tabs.length) % tabs.length]
    onSelect(tab.id)
    document.getElementById(vacancyTabId(tab.id))?.focus()
  }

  return (
    <div className="vacancy-bar">
      <div className="vacancy-tabs" role="tablist" aria-label="Вакансии" onKeyDown={move}>
        {tabs.map(tab => (
          <VacancyTabButton
            key={tab.id}
            tab={tab}
            active={tab.id === selected}
            closable={tabs.length > 1}
            onSelect={onSelect}
            onClose={onClose}
          />
        ))}
      </div>
      <button type="button" className="vacancy-add" title="Новая вакансия" aria-label="Новая вакансия" onClick={onAdd}>
        +
      </button>
    </div>
  )
}

function VacancyTabButton({
  tab,
  active,
  closable,
  onSelect,
  onClose,
}: {
  tab: VacancyTab
  active: boolean
  closable: boolean
  onSelect: (id: number) => void
  onClose: (tab: VacancyTab, job: JobDto | undefined) => void
}) {
  const job = useCachedJob(tab.jobId)
  const status = job?.status
  const icon = status ? jobIcons[status] : stepIcons.Pending.icon
  const statusLabel = status ? jobLabels[status] : 'Не запущено'
  const label = vacancyLabel(tab)

  return (
    <div className={`vacancy-tab${active ? ' active' : ''}`} role="presentation">
      <button
        id={vacancyTabId(tab.id)}
        type="button"
        role="tab"
        aria-selected={active}
        aria-controls={vacancyPanelId(tab.id)}
        tabIndex={active ? 0 : -1}
        className="vacancy-tab-select"
        title={`${label} — ${statusLabel}`}
        onClick={() => onSelect(tab.id)}
      >
        <span className={`step-icon status-${(status ?? 'pending').toLowerCase()}`} role="img" aria-label={statusLabel}>
          {icon}
        </span>
        <span className="vacancy-tab-label">{label}</span>
      </button>
      {closable && (
        <button
          type="button"
          className="vacancy-tab-close"
          title="Закрыть вкладку"
          aria-label={`Закрыть «${label}»`}
          onClick={() => onClose(tab, job)}
        >
          ×
        </button>
      )}
    </div>
  )
}
