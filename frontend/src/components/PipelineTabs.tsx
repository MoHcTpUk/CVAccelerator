import type { KeyboardEvent, ReactNode } from 'react'
import type { StepStatus } from '../api/types'
import { panelId, stepIcons, tabId } from '../lib/pipeline'

export interface PipelineTab {
  id: string
  label: string
  status: StepStatus
  /** Overrides the status name read out for the icon. */
  statusLabel?: string
  /** Short second line, e.g. the step duration. */
  hint?: string | null
}

interface Props {
  /** Prefix of the tab and panel ids (see `tabId`). */
  scope: string
  tabs: PipelineTab[]
  selected: string
  onSelect: (id: string) => void
  /** Job summary above the tabs. */
  header?: ReactNode
}

/** Vertical tabs, one per pipeline step; arrows / Home / End move between them (WAI-ARIA tabs pattern). */
export function PipelineTabs({ scope, tabs, selected, onSelect, header }: Props) {
  const move = (e: KeyboardEvent<HTMLDivElement>) => {
    const index = tabs.findIndex(t => t.id === selected)
    const next = { ArrowDown: index + 1, ArrowUp: index - 1, Home: 0, End: tabs.length - 1 }[e.key]
    if (next === undefined) return
    e.preventDefault()
    const tab = tabs[(next + tabs.length) % tabs.length]
    onSelect(tab.id)
    document.getElementById(tabId(scope, tab.id))?.focus()
  }

  return (
    <nav className="pipeline-nav" aria-label="Шаги обработки">
      {header}
      <div className="pipeline-tabs" role="tablist" aria-orientation="vertical" onKeyDown={move}>
        {tabs.map((tab, index) => {
          const { icon, label } = stepIcons[tab.status]
          const active = tab.id === selected
          return (
            <button
              key={tab.id}
              id={tabId(scope, tab.id)}
              type="button"
              role="tab"
              aria-selected={active}
              aria-controls={active ? panelId(scope, tab.id) : undefined}
              tabIndex={active ? 0 : -1}
              className={`pipeline-tab status-${tab.status.toLowerCase()}`}
              onClick={() => onSelect(tab.id)}
            >
              <span className="step-icon" role="img" aria-label={tab.statusLabel ?? label} title={tab.statusLabel ?? label}>
                {icon}
              </span>
              <span className="pipeline-tab-body">
                <span className="pipeline-tab-index">Шаг {index + 1}</span>
                <span className="pipeline-tab-label">{tab.label}</span>
                {tab.hint && <span className="hint">{tab.hint}</span>}
              </span>
            </button>
          )
        })}
      </div>
    </nav>
  )
}
