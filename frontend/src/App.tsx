import { lazy, Suspense, useState } from 'react'
import { ApiError } from './api/client'
import { AdaptButton } from './components/AdaptButton'
import { AgentSelector } from './components/AgentSelector'
import { BASE_CV_STORAGE_KEY, BaseCvInput } from './components/BaseCvInput'
import { DownloadButton } from './components/DownloadButton'
import { ErrorPanel } from './components/ErrorPanel'
import { HealthBanner } from './components/HealthBanner'
import { JobProgress } from './components/JobProgress'
import { PdfPreview } from './components/PdfPreview'
import { VacancyInput } from './components/VacancyInput'
import { useAgents } from './hooks/useAgents'
import { useAgentSelection } from './hooks/useAgentSelection'
import { useCreateJob } from './hooks/useCreateJob'
import { isNotFound, useJob } from './hooks/useJob'
import { readStorage, useLocalStorage, writeStorage } from './hooks/useLocalStorage'
import { usePdfBlob } from './hooks/usePdfBlob'
import { validateCv } from './lib/cvValidation'
import './App.css'

// CodeMirror is loaded only when a review is shown.
const CvReviewPanel = lazy(() => import('./components/CvReviewPanel'))

const JOB_ID_STORAGE_KEY = 'cvacc.jobId'
const REVIEW_STORAGE_KEY = 'cvacc.review'

function asApiError(error: unknown): ApiError | null {
  if (!error) return null
  return error instanceof ApiError ? error : new ApiError(0, null, String(error))
}

export default function App() {
  const [vacancyText, setVacancyText] = useState('')
  const [cvText, setCvText] = useState(() => readStorage('localStorage', BASE_CV_STORAGE_KEY) ?? '')
  const cv = validateCv(cvText)

  const agents = useAgents()
  const selection = useAgentSelection(agents.data)
  const [reviewSetting, setReviewSetting] = useLocalStorage(REVIEW_STORAGE_KEY)
  const review = reviewSetting !== 'false'

  // The current job survives a page reload (same tab) so its progress keeps showing.
  const [jobId, setJobIdState] = useState(() => readStorage('sessionStorage', JOB_ID_STORAGE_KEY))
  const setJobId = (id: string | null) => {
    setJobIdState(id)
    writeStorage('sessionStorage', JOB_ID_STORAGE_KEY, id)
  }

  const createJob = useCreateJob()
  // A saved job that no longer exists (expired after Jobs:Ttl) is forgotten and not shown.
  const job = useJob(jobId, () => writeStorage('sessionStorage', JOB_ID_STORAGE_KEY, null))
  const jobNotFound = isNotFound(job.error)
  const pdf = usePdfBlob(job.data)

  const submit = () => {
    if (cv.status !== 'valid' || !selection.agentId || !selection.modelId) return
    createJob.mutate(
      { vacancyText, baseCv: cv.cv, agentId: selection.agentId, modelId: selection.modelId, review },
      { onSuccess: response => setJobId(response.jobId) },
    )
  }

  const current = jobId !== null && !jobNotFound ? job.data : undefined
  // A rejected POST is about the latest attempt, so it hides the previous job's failure.
  const jobError = !createJob.error && current?.status === 'Failed' ? current.error : null
  const apiError = asApiError(createJob.error) ?? (jobNotFound ? null : asApiError(job.error)) ?? asApiError(pdf.error)

  return (
    <div className="app">
      <header className="app-header">
        <h1>CV Accelerator</h1>
        <span className="hint">Адаптация CV под вакансию → PDF на одну страницу</span>
      </header>
      <HealthBanner />
      <main className="columns">
        <section className="column input-column" aria-label="Ввод">
          <VacancyInput value={vacancyText} onChange={setVacancyText} />
          <BaseCvInput value={cvText} onChange={text => setCvText(text)} />
          {agents.error ? (
            <div className="field-error" role="alert">
              Не удалось загрузить список агентов: {agents.error.message}
            </div>
          ) : (
            <AgentSelector
              agents={agents.data ?? []}
              agentId={selection.agentId}
              modelId={selection.modelId}
              onChange={selection.select}
            />
          )}
          <label className="checkbox">
            <input type="checkbox" checked={review} onChange={e => setReviewSetting(String(e.target.checked))} />
            Проверить изменения перед генерацией PDF
          </label>
          <AdaptButton
            vacancyText={vacancyText}
            cvValid={cv.status === 'valid'}
            agentId={selection.agentId}
            modelId={selection.modelId}
            submitting={createJob.isPending}
            jobStatus={current?.status ?? null}
            onClick={submit}
          />
        </section>
        <section className="column output-column" aria-label="Результат">
          {!current && !apiError && (
            <div className="placeholder">
              {jobId !== null && !jobNotFound ? 'Загрузка задачи…' : 'Заполните вакансию и CV и нажмите «Адаптировать».'}
            </div>
          )}
          {current && <JobProgress job={current} />}
          {current?.status === 'AwaitingReview' && (
            <Suspense fallback={<div className="hint">Загрузка редактора…</div>}>
              <CvReviewPanel job={current} />
            </Suspense>
          )}
          <ErrorPanel jobError={jobError} apiError={apiError} />
          {current?.status === 'Succeeded' && (
            <section className="panel preview-panel" aria-label="Результат PDF">
              <div className="panel-header">
                <h2>Предпросмотр</h2>
                {pdf.blobUrl && <DownloadButton blobUrl={pdf.blobUrl} fileName={current.fileName} />}
              </div>
              {pdf.blobUrl ? <PdfPreview blobUrl={pdf.blobUrl} /> : pdf.isLoading && <div className="hint">Загрузка PDF…</div>}
            </section>
          )}
        </section>
      </main>
    </div>
  )
}
