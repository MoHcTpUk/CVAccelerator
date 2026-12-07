import { useEffect, useState } from 'react'
import type { JobDto } from './api/types'
import { ApplicationsHistory } from './components/ApplicationsHistory'
import { HealthBanner } from './components/HealthBanner'
import { PromptsEditor } from './components/PromptsEditor'
import { SourcesList } from './components/SourcesList'
import { VacancyTabs } from './components/VacancyTabs'
import { type SharedInput, VacancyWorkspace } from './components/VacancyWorkspace'
import { useAutosavedText } from './hooks/useAutosavedText'
import { useCancelJob } from './hooks/useCancelJob'
import { useLlmSelection } from './hooks/useLlmSelection'
import { useLocalStorage } from './hooks/useLocalStorage'
import { useProfile, useSaveBaseCv } from './hooks/useProfile'
import { useProviders } from './hooks/useProviders'
import { useVacancyTabs } from './hooks/useVacancyTabs'
import { validateCv } from './lib/cvValidation'
import { isJobActive } from './lib/pipeline'
import { vacancyLabel, type VacancyTab } from './lib/vacancyTabs'
import './App.css'

const REVIEW_STORAGE_KEY = 'cvacc.review'
const ONE_PAGE_STORAGE_KEY = 'cvacc.onePage'
const COMPRESS_STORAGE_KEY = 'cvacc.compress'
const SELECT_SKILLS_STORAGE_KEY = 'cvacc.selectSkills'
const INVENT_SKILLS_STORAGE_KEY = 'cvacc.inventSkills'
const INVENT_METRICS_STORAGE_KEY = 'cvacc.inventMetrics'
const INVENT_ACHIEVEMENTS_STORAGE_KEY = 'cvacc.inventAchievements'
const VIEW_STORAGE_KEY = 'cvacc.view'
const APP_TITLE = 'CV Accelerator'

const isValidCv = (text: string) => validateCv(text).status === 'valid'

export default function App() {
  const [view, setView] = useLocalStorage(VIEW_STORAGE_KEY)
  const showHistory = view === 'history'
  const showPrompts = view === 'prompts'
  const showSources = view === 'sources'
  const showVacancies = !showHistory && !showPrompts && !showSources
  // Once opened, the prompts stay mounted (hidden) so that unsaved edits survive a switch to another view.
  const [promptsOpened, setPromptsOpened] = useState(showPrompts)
  if (showPrompts && !promptsOpened) setPromptsOpened(true)
  // An application picked in the «Уже отправляли» notice; the history scrolls to it and highlights it.
  const [highlightedApplication, setHighlightedApplication] = useState<number | null>(null)
  const openHistory = (applicationId: number | null) => {
    setHighlightedApplication(applicationId)
    setView('history')
  }

  // Shared by all vacancies; «Сброс» of a vacancy drops only an unsaved (invalid) CV.
  const profile = useProfile()
  const savedBaseCv = profile.data && (profile.data.baseCv ?? '')
  const baseCv = useAutosavedText(savedBaseCv, useSaveBaseCv(), isValidCv)

  const providers = useProviders()
  const llm = useLlmSelection(providers.data)
  const [reviewSetting, setReviewSetting] = useLocalStorage(REVIEW_STORAGE_KEY)
  const [onePageSetting, setOnePageSetting] = useLocalStorage(ONE_PAGE_STORAGE_KEY)
  const [compressSetting, setCompressSetting] = useLocalStorage(COMPRESS_STORAGE_KEY)
  const [selectSkillsSetting, setSelectSkillsSetting] = useLocalStorage(SELECT_SKILLS_STORAGE_KEY)
  const [inventSkills, setInventSkills] = useLocalStorage(INVENT_SKILLS_STORAGE_KEY)
  const [inventMetrics, setInventMetrics] = useLocalStorage(INVENT_METRICS_STORAGE_KEY)
  const [inventAchievements, setInventAchievements] = useLocalStorage(INVENT_ACHIEVEMENTS_STORAGE_KEY)

  const shared: SharedInput = {
    baseCv,
    savedBaseCv,
    profileError: profile.error,
    providers: providers.data,
    providersError: providers.error,
    llm,
    review: reviewSetting !== 'false',
    onReviewChange: review => setReviewSetting(String(review)),
    onePage: onePageSetting !== 'false',
    onOnePageChange: onePage => setOnePageSetting(String(onePage)),
    compress: compressSetting !== 'false',
    onCompressChange: compress => setCompressSetting(String(compress)),
    // Off by default: the job runs without the pause, as before the choice existed.
    selectSkills: selectSkillsSetting === 'true',
    onSelectSkillsChange: selectSkills => setSelectSkillsSetting(String(selectSkills)),
    invention: {
      skills: inventSkills !== 'false',
      metrics: inventMetrics !== 'false',
      achievements: inventAchievements === 'true',
    },
    onInventionChange: ({ skills, metrics, achievements }) => {
      if (skills !== undefined) setInventSkills(String(skills))
      if (metrics !== undefined) setInventMetrics(String(metrics))
      if (achievements !== undefined) setInventAchievements(String(achievements))
    },
  }

  // Each vacancy runs its own job, so several agents work side by side (up to the server's Jobs:MaxConcurrency).
  const vacancies = useVacancyTabs()
  const cancelJob = useCancelJob()

  // The browser tab is named after the open vacancy, as its tab is labelled («Вакансия N» until the company is entered).
  const activeVacancy = vacancies.tabs.find(t => t.id === vacancies.activeId)
  const title = !showVacancies || !activeVacancy ? APP_TITLE : vacancyLabel(activeVacancy)
  useEffect(() => {
    document.title = title
  }, [title])

  // A job in progress is cancelled with its tab; a CV marked as sent is in the history, so it closes without asking.
  const closeVacancy = (tab: VacancyTab, job: JobDto | undefined) => {
    const label = vacancyLabel(tab)
    const active = job && isJobActive(job.status)
    const entered = tab.vacancyText !== '' || tab.companyName !== '' || tab.vacancyUrl !== '' || tab.comment !== ''
    const ask = active || (job ? job.applicationId === null : entered)
    const question = active
      ? `Адаптация «${label}» ещё не завершена. Отменить её и закрыть вкладку?`
      : `Закрыть «${label}»? Введённые данные${job ? ' и результат адаптации' : ''} будут потеряны.`
    if (ask && !window.confirm(question)) return
    if (active) cancelJob.mutate(job.id)
    vacancies.close(tab.id)
  }

  return (
    <div className="app">
      <header className="app-header">
        <h1>CV Accelerator</h1>
        <nav className="view-switch" aria-label="Раздел">
          <button type="button" aria-pressed={showVacancies} onClick={() => setView(null)}>
            Адаптация
          </button>
          <button type="button" aria-pressed={showHistory} onClick={() => openHistory(null)}>
            История
          </button>
          <button type="button" aria-pressed={showPrompts} onClick={() => setView('prompts')}>
            Промпты
          </button>
          <button type="button" aria-pressed={showSources} onClick={() => setView('sources')}>
            Источники
          </button>
        </nav>
      </header>
      <HealthBanner providerIds={providers.data?.map(p => p.id) ?? []} selectedProviderId={llm.providerId} />
      {promptsOpened && (
        <main className="prompts" hidden={!showPrompts}>
          <PromptsEditor />
        </main>
      )}
      {showHistory && (
        <main className="history">
          <ApplicationsHistory highlightId={highlightedApplication} />
        </main>
      )}
      {showSources && (
        <main className="sources">
          <SourcesList />
        </main>
      )}
      {/* Stays mounted under the other views: the jobs keep polling and the unsent edits stay. */}
      <div className="vacancies" hidden={!showVacancies}>
        <VacancyTabs
          tabs={vacancies.tabs}
          selected={vacancies.activeId}
          onSelect={vacancies.select}
          onAdd={vacancies.add}
          onClose={closeVacancy}
        />
        {vacancies.tabs.map(tab => (
          <VacancyWorkspace
            key={tab.id}
            tab={tab}
            hidden={tab.id !== vacancies.activeId}
            onChange={changes => vacancies.update(tab.id, changes)}
            shared={shared}
            onOpenApplication={openHistory}
          />
        ))}
      </div>
    </div>
  )
}
