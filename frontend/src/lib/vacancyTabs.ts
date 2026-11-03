/** One vacancy being adapted: its input and the job started for it. */
export interface VacancyTab {
  /** Sequence number: «Вакансия N» until the company is entered. */
  id: number
  jobId: string | null
  vacancyText: string
  companyName: string
  vacancyUrl: string
  comment: string
  /** Appended to the adaptation prompt; missing in tabs saved before the field existed. */
  extraPrompt?: string
}

export type VacancyChanges = Partial<Omit<VacancyTab, 'id'>>

export const emptyVacancy = (id: number): VacancyTab => ({
  id,
  jobId: null,
  vacancyText: '',
  companyName: '',
  vacancyUrl: '',
  comment: '',
  extraPrompt: '',
})

export const vacancyLabel = (tab: VacancyTab) => tab.companyName.trim() || `Вакансия ${tab.id}`

export const vacancyTabId = (id: number) => `vacancy-tab-${id}`
export const vacancyPanelId = (id: number) => `vacancy-panel-${id}`
