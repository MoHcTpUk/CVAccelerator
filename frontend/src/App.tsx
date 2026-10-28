import { lazy, Suspense, useState } from 'react'
import { asApiError } from './api/client'
import type { CreateJobRequest, JobStepDto } from './api/types'
import { ACHIEVEMENTS_STORAGE_KEY, AchievementsInput } from './components/AchievementsInput'
import { AdaptButton } from './components/AdaptButton'
import { ApplicationsHistory } from './components/ApplicationsHistory'
import { BASE_CV_STORAGE_KEY, BaseCvInput } from './components/BaseCvInput'
import { CancelButton } from './components/CancelButton'
import { CommentInput } from './components/CommentInput'
import { ErrorPanel } from './components/ErrorPanel'
import { HealthBanner } from './components/HealthBanner'
import { LlmSelector } from './components/LlmSelector'
import { PdfPreview } from './components/PdfPreview'
import { PipelineTabs, type PipelineTab } from './components/PipelineTabs'
import { PromptsEditor } from './components/PromptsEditor'
import { ResetButton } from './components/ResetButton'
import { StepPanel } from './components/StepPanel'
import { SubmittedButton } from './components/SubmittedButton'
import { VacancyInput } from './components/VacancyInput'
import { VacancyMetaInput } from './components/VacancyMetaInput'
import { useSubmitApplication } from './hooks/useApplications'
import { useCancelJob } from './hooks/useCancelJob'
import { useCompletionSound } from './hooks/useCompletionSound'
import { useCreateJob } from './hooks/useCreateJob'
import { useDefaultAchievements } from './hooks/useDefaultAchievements'
import { isNotFound, useJob } from './hooks/useJob'
import { useLlmSelection } from './hooks/useLlmSelection'
import { readStorage, useLocalStorage, writeStorage } from './hooks/useLocalStorage'
import { useNow } from './hooks/useNow'
import { usePdfBlob } from './hooks/usePdfBlob'
import { useProviders } from './hooks/useProviders'
import { validateCv } from './lib/cvValidation'
import { primeSounds } from './lib/sounds'
import { formatDuration } from './lib/format'
import { COMMENT_TAB, focusStep, INPUT_TAB, jobLabels, panelId, plannedSteps, tabId } from './lib/pipeline'
import { stepLabel } from './lib/stepLabels'
import './App.css'

// CodeMirror is loaded only when a review is shown.
const CvReviewPanel = lazy(() => import('./components/CvReviewPanel'))

const JOB_ID_STORAGE_KEY = 'cvacc.jobId'
const REVIEW_STORAGE_KEY = 'cvacc.review'
const VIEW_STORAGE_KEY = 'cvacc.view'

export default function App() {
  const [view, setView] = useLocalStorage(VIEW_STORAGE_KEY)
  const showHistory = view === 'history'
  const showPrompts = view === 'prompts'
  // Once opened, the prompts stay mounted (hidden) so that unsaved edits survive a switch to another view.
  const [promptsOpened, setPromptsOpened] = useState(showPrompts)
  if (showPrompts && !promptsOpened) setPromptsOpened(true)
  // An application picked in the «Уже отправляли» notice; the history scrolls to it and highlights it.
  const [highlightedApplication, setHighlightedApplication] = useState<number | null>(null)
  const openHistory = (applicationId: number | null) => {
    setHighlightedApplication(applicationId)
    setView('history')
  }
  const [vacancyText, setVacancyText] = useState('')
  const [companyName, setCompanyName] = useState('')
  const [vacancyUrl, setVacancyUrl] = useState('')
  const [comment, setComment] = useState('')
  const [cvText, setCvText] = useState(() => readStorage('localStorage', BASE_CV_STORAGE_KEY) ?? '')
  const cv = validateCv(cvText)
  // Like the base CV, the achievements belong to the candidate, not to a vacancy: «Сбросить» keeps them.
  // Until the user changes them they follow the server's default file; only the user's text is stored.
  const defaultAchievements = useDefaultAchievements().data?.text ?? ''
  const [savedAchievements, setSavedAchievements] = useLocalStorage(ACHIEVEMENTS_STORAGE_KEY)
  const achievements = savedAchievements ?? defaultAchievements

  const providers = useProviders()
  const llm = useLlmSelection(providers.data)
  const [reviewSetting, setReviewSetting] = useLocalStorage(REVIEW_STORAGE_KEY)
  const review = reviewSetting !== 'false'

  // The current job survives a page reload (same tab) so its progress keeps showing.
  const [jobId, setJobIdState] = useState(() => readStorage('sessionStorage', JOB_ID_STORAGE_KEY))
  const setJobId = (id: string | null) => {
    setJobIdState(id)
    writeStorage('sessionStorage', JOB_ID_STORAGE_KEY, id)
  }

  const createJob = useCreateJob()
  const cancelJob = useCancelJob()
  const submitApplication = useSubmitApplication()
  // A saved job that no longer exists (expired after Jobs:Ttl) is forgotten and not shown.
  const job = useJob(jobId, () => writeStorage('sessionStorage', JOB_ID_STORAGE_KEY, null))
  const jobNotFound = isNotFound(job.error)
  const pdf = usePdfBlob(job.data)

  const buildRequest = (): CreateJobRequest | null => {
    if (cv.status !== 'valid' || !llm.complete || !llm.providerId || !llm.modelId) return null
    return {
      vacancyText,
      baseCv: cv.cv,
      providerId: llm.providerId,
      ...(llm.agentId && { agentId: llm.agentId }),
      modelId: llm.modelId,
      review,
      // Empty fields are left out: they are optional.
      ...(companyName.trim() && { companyName: companyName.trim() }),
      ...(vacancyUrl.trim() && { vacancyUrl: vacancyUrl.trim() }),
      ...(achievements.trim() && { achievements: achievements.trim() }),
    }
  }

  const submit = () => {
    const request = buildRequest()
    if (!request) return
    primeSounds()
    cancelJob.reset()
    submitApplication.reset()
    createJob.mutate(request, { onSuccess: response => setJobId(response.jobId) })
  }

  const current = jobId !== null && !jobNotFound ? job.data : undefined
  useCompletionSound(current)
  // A rejected POST is about the latest attempt, so it hides the previous job's failure.
  const jobError = !createJob.error && current?.status === 'Failed' ? current.error : null
  const apiError =
    asApiError(createJob.error) ??
    asApiError(cancelJob.error) ??
    asApiError(submitApplication.error) ??
    (jobNotFound ? null : asApiError(job.error)) ??
    asApiError(pdf.error)
  // A running job stops at its processor, so it stays Running for a moment after the request is accepted.
  const cancelling = cancelJob.isPending || (cancelJob.isSuccess && cancelJob.variables === current?.id)
  const now = useNow(current?.status === 'Queued' || current?.status === 'Running')

  const conditions = {
    vacancyText,
    cvValid: cv.status === 'valid',
    llmReady: llm.complete,
    submitting: createJob.isPending,
    jobStatus: current?.status ?? null,
    // The request is known only for a job started in this page; after a reload the form is empty anyway.
    alreadyGenerated:
      current?.status === 'Succeeded' &&
      createJob.data?.jobId === current.id &&
      JSON.stringify(createJob.variables) === JSON.stringify(buildRequest()),
  }
  // The vacancy is optional: without it the base CV is exported as is.
  const inputReady = cv.status === 'valid' && llm.complete
  const applicationId = current?.applicationId ?? null
  const hasComment = comment.trim() !== ''

  const steps = current?.steps ?? plannedSteps(review)
  const tabs: PipelineTab[] = [
    {
      id: INPUT_TAB,
      label: 'Исходные данные',
      status: inputReady ? 'Succeeded' : 'Pending',
      statusLabel: inputReady ? 'Заполнено' : 'Не заполнено',
      hint: 'Вакансия, CV и достижения',
    },
    ...steps.map(step => ({
      id: step.name,
      label: stepLabel(step.name),
      status: step.status,
      hint: formatDuration(step.startedAt, step.finishedAt, now),
    })),
    {
      id: COMMENT_TAB,
      label: 'Комментарий',
      status: hasComment ? 'Succeeded' : 'Pending',
      statusLabel: hasComment ? 'Заполнено' : 'Не заполнено',
      hint: applicationId !== null ? 'Сохранён в истории' : hasComment ? 'Сохранится с «Отправлено»' : 'Необязательно',
    },
  ]

  // The selected tab follows the pipeline: to the first step of a new job, from step to step while the user
  // watches the current one, and always to a failure or a review that waits for the user.
  const focus = current ? { job: current.id, step: focusStep(current) } : null
  const [selectedTab, setSelectedTab] = useState(INPUT_TAB)
  const [followed, setFollowed] = useState(focus)
  if (focus?.job !== followed?.job || focus?.step !== followed?.step) {
    setFollowed(focus)
    const follow =
      focus !== null &&
      (focus.job !== followed?.job ||
        selectedTab === followed.step ||
        current?.status === 'Failed' ||
        current?.status === 'AwaitingReview')
    if (follow) setSelectedTab(focus.step)
  }
  const selected = tabs.some(t => t.id === selectedTab) ? selectedTab : INPUT_TAB
  const errorTab = jobError && steps.some(s => s.name === jobError.step) ? jobError.step : INPUT_TAB

  // Starts over for a new vacancy: the base CV goes back to the remembered one, agent, model and review stay.
  const reset = () => {
    setVacancyText('')
    setCompanyName('')
    setVacancyUrl('')
    setComment('')
    setCvText(readStorage('localStorage', BASE_CV_STORAGE_KEY) ?? '')
    setJobId(null)
    createJob.reset()
    cancelJob.reset()
    submitApplication.reset()
    setSelectedTab(INPUT_TAB)
  }

  const renderInput = () => (
    <>
      <div className="panel-header">
        <h2>Исходные данные</h2>
      </div>
      <div className="form">
        <VacancyMetaInput
          companyName={companyName}
          vacancyUrl={vacancyUrl}
          jobId={current?.id ?? null}
          onCompanyNameChange={setCompanyName}
          onVacancyUrlChange={setVacancyUrl}
          onOpenApplication={openHistory}
        />
        <VacancyInput value={vacancyText} onChange={setVacancyText} />
        <BaseCvInput value={cvText} onChange={text => setCvText(text)} />
        <AchievementsInput
          value={achievements}
          defaultText={defaultAchievements}
          edited={savedAchievements !== null}
          onChange={text => setSavedAchievements(text === defaultAchievements ? null : text)}
          onUseDefault={() => setSavedAchievements(null)}
        />
        <label className="checkbox">
          <input type="checkbox" checked={review} onChange={e => setReviewSetting(String(e.target.checked))} />
          Проверить изменения перед генерацией PDF
        </label>
        {errorTab === INPUT_TAB && <ErrorPanel jobError={jobError} />}
      </div>
    </>
  )

  const renderComment = () => (
    <>
      <div className="panel-header">
        <h2>Комментарий</h2>
      </div>
      <div className="form">
        <CommentInput
          value={comment}
          onChange={setComment}
          applicationId={applicationId}
          onOpenApplication={openHistory}
        />
      </div>
    </>
  )

  const renderStep = (step: JobStepDto) => (
    <StepPanel step={step} now={now} refinementPrompt={current?.refinementPrompt}>
      {!current ? (
        <div className="placeholder">Шаг выполнится после запуска адаптации.</div>
      ) : (
        <>
          {step.name === 'adapt' && (
            <p className="hint">
              Провайдер: {current.providerId}
              {current.agentId && <> · агент: {current.agentId}</>} · модель: {current.modelId}
              {current.companyName && <> · компания: {current.companyName}</>}
            </p>
          )}
          {step.status === 'Pending' && current.status !== 'Failed' && current.status !== 'Cancelled' && (
            <div className="placeholder">Шаг начнётся после завершения предыдущих.</div>
          )}
          {/* Open while the job awaits the review and after success, until the CV is marked as sent. */}
          {step.name === 'review' && current.reviewUrl && (
            <Suspense fallback={<div className="hint">Загрузка редактора…</div>}>
              <CvReviewPanel job={current} />
            </Suspense>
          )}
          {step.name === 'review' && current.status === 'Succeeded' && !current.reviewUrl && (
            <p className="hint">CV отмечено как отправленное: изменить и пересобрать PDF уже нельзя.</p>
          )}
          {errorTab === step.name && <ErrorPanel jobError={jobError} />}
          {step.name === 'export-pdf' && current.status === 'Succeeded' && (
            <section className="preview-panel" aria-label="Результат PDF">
              <div className="panel-header">
                <h3>Предпросмотр</h3>
              </div>
              {pdf.blobUrl ? <PdfPreview blobUrl={pdf.blobUrl} /> : pdf.isLoading && <div className="hint">Загрузка PDF…</div>}
            </section>
          )}
        </>
      )}
    </StepPanel>
  )

  const selectedStep = steps.find(s => s.name === selected)
  const total = current && formatDuration(current.startedAt ?? current.createdAt, current.finishedAt, now)

  return (
    <div className="app">
      <header className="app-header">
        <h1>CV Accelerator</h1>
        <nav className="view-switch" aria-label="Раздел">
          <button type="button" aria-pressed={!showHistory && !showPrompts} onClick={() => setView(null)}>
            Адаптация
          </button>
          <button type="button" aria-pressed={showHistory} onClick={() => openHistory(null)}>
            История
          </button>
          <button type="button" aria-pressed={showPrompts} onClick={() => setView('prompts')}>
            Промпты
          </button>
        </nav>
      </header>
      <HealthBanner providerIds={providers.data?.map(p => p.id) ?? []} selectedProviderId={llm.providerId} />
      {promptsOpened && (
        <main className="prompts" hidden={!showPrompts}>
          <PromptsEditor />
        </main>
      )}
      {showHistory ? (
        <main className="history">
          <ApplicationsHistory highlightId={highlightedApplication} />
        </main>
      ) : showPrompts ? null : (
        <>
          <main className="workspace">
            <PipelineTabs
              tabs={tabs}
              selected={selected}
              onSelect={setSelectedTab}
              header={
                <div className="pipeline-summary">
                  {current && (
                    <span className={`badge status-${current.status.toLowerCase()}`}>{jobLabels[current.status]}</span>
                  )}
                  <span className="hint">Общее время: {total || '—'}</span>
                </div>
              }
            />
            <section
              className="panel step-panel"
              role="tabpanel"
              id={panelId(selected)}
              aria-labelledby={tabId(selected)}
              tabIndex={0}
            >
              <ErrorPanel apiError={apiError} />
              {selected === COMMENT_TAB ? renderComment() : selectedStep ? renderStep(selectedStep) : renderInput()}
            </section>
          </main>
          {/* Provider, agent, model and the start, cancel and reset buttons stay in reach on every tab. */}
          <footer className="app-footer" aria-label="Запуск">
            {providers.error ? (
              <div className="field-error" role="alert">
                Не удалось загрузить список провайдеров: {providers.error.message}
              </div>
            ) : (
              <LlmSelector providers={providers.data ?? []} llm={llm} />
            )}
            <div className="footer-actions">
              <ResetButton
                jobStatus={current?.status ?? null}
                dirty={
                  vacancyText !== '' ||
                  companyName !== '' ||
                  vacancyUrl !== '' ||
                  comment !== '' ||
                  cvText !== (readStorage('localStorage', BASE_CV_STORAGE_KEY) ?? '') ||
                  jobId !== null ||
                  !!createJob.error
                }
                onClick={reset}
              />
              <CancelButton
                jobStatus={current?.status ?? null}
                cancelling={cancelling}
                onClick={() => current && cancelJob.mutate(current.id)}
              />
              <SubmittedButton
                jobStatus={current?.status ?? null}
                applicationId={applicationId}
                submitting={submitApplication.isPending}
                onClick={() =>
                  current &&
                  submitApplication.mutate({
                    jobId: current.id,
                    // An empty comment is left out: it is optional.
                    ...(comment.trim() && { comment: comment.trim() }),
                  })
                }
              />
              <AdaptButton {...conditions} onClick={submit} />
            </div>
          </footer>
        </>
      )}
    </div>
  )
}
