import { useEffect, useState } from 'react'
import { emptyVacancy, type VacancyChanges, type VacancyTab } from '../lib/vacancyTabs'
import { readStorage, writeStorage } from './useLocalStorage'

const TABS_STORAGE_KEY = 'cvacc.vacancies'
const ACTIVE_STORAGE_KEY = 'cvacc.activeVacancy'

function readTabs(): VacancyTab[] {
  try {
    const tabs: unknown = JSON.parse(readStorage('sessionStorage', TABS_STORAGE_KEY) ?? 'null')
    if (Array.isArray(tabs) && tabs.length > 0) return tabs as VacancyTab[]
  } catch {
    // A broken value starts over with one empty vacancy.
  }
  return [emptyVacancy(1)]
}

/**
 * The open vacancies and the selected one. They survive a page reload (same tab) with their input and jobs, so the
 * progress keeps showing.
 */
export function useVacancyTabs() {
  const [tabs, setTabs] = useState(readTabs)
  const [selected, setSelected] = useState(() => Number(readStorage('sessionStorage', ACTIVE_STORAGE_KEY)))
  const activeId = tabs.some(t => t.id === selected) ? selected : tabs[0].id

  useEffect(() => writeStorage('sessionStorage', TABS_STORAGE_KEY, JSON.stringify(tabs)), [tabs])
  useEffect(() => writeStorage('sessionStorage', ACTIVE_STORAGE_KEY, String(activeId)), [activeId])

  const add = () => {
    const id = Math.max(...tabs.map(t => t.id)) + 1
    setTabs([...tabs, emptyVacancy(id)])
    setSelected(id)
  }

  /** The selection moves to the neighbour on the right, or on the left for the last tab. */
  const close = (id: number) => {
    const index = tabs.findIndex(t => t.id === id)
    const rest = tabs.filter(t => t.id !== id)
    if (rest.length === 0) return
    if (id === activeId) setSelected(rest[Math.min(index, rest.length - 1)].id)
    setTabs(rest)
  }

  // Functional: a job callback may change a vacancy after other changes.
  const update = (id: number, changes: VacancyChanges) =>
    setTabs(current => current.map(t => (t.id === id ? { ...t, ...changes } : t)))

  return { tabs, activeId, select: setSelected, add, close, update }
}
