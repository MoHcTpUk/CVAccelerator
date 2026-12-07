import { lazy, Suspense, useId, useState } from 'react'
import { asApiError } from '../api/client'
import type { CreateJobRequest, InventionPolicy, JobStepDto, ProviderDto } from '../api/types'
import { useSubmitApplication } from '../hooks/useApplications'
import type { AutosavedText } from '../hooks/useAutosavedText'
import { useCancelJob } from '../hooks/useCancelJob'
import { useCompletionSound } from '../hooks/useCompletionSound'
import { useCreateJob } from '../hooks/useCreateJob'
import { isNotFound, useJob } from '../hooks/useJob'
import type { LlmSelectionState } from '../hooks/useLlmSelection'
import { useNow } from '../hooks/useNow'
import { usePdfBlob } from '../hooks/usePdfBlob'
import { hasVacancy } from '../lib/adaptConditions'
import { validateCv } from '../lib/cvValidation'
import { formatDuration } from '../lib/format'
import { BASE_CV_TAB, COMMENT_TAB, EXTRA_PROMPT_TAB, focusStep, INPUT_TAB, jobLabels, panelId, plannedSteps, tabId } from '../lib/pipeline'
import { primeSounds } from '../lib/sounds'
import { stepLabel } from '../lib/stepLabels'
import { vacancyPanelId, vacancyTabId, type VacancyChanges, type VacancyTab } from '../lib/vacancyTabs'
import { AdaptButton } from './AdaptButton'
import { BaseCvInput } from './BaseCvInput'
import { CancelButton } from './CancelButton'
import { CommentInput } from './CommentInput'
import { ErrorPanel } from './ErrorPanel'
import { ExtraPromptInput } from './ExtraPromptInput'
import { InventionSelect } from './InventionSelect'
import { LlmSelector } from './LlmSelector'
import { PdfPreview } from './PdfPreview'
import { SkillSelectionPanel, type SkillChoice, type SkillRegeneration } from './SkillSelectionPanel'
import { SkillViolationsNotice } from './SkillViolationsNotice'
import { PipelineTabs, type PipelineTab } from './PipelineTabs'
import { ResetButton } from './ResetButton'
import { AtsScorePanel } from './AtsScorePanel'
import { StepPanel } from './StepPanel'
import { SubmittedButton } from './SubmittedButton'
import { VacancyInput } from './VacancyInput'
import { VacancyMetaInput } from './VacancyMetaInput'

// CodeMirror is loaded only when a review is shown.
const CvReviewPanel = lazy(() => import('./CvReviewPanel'))

/**
 * What all vacancies share. The base CV belongs to the candidate, not to a vacancy: it is kept on the server and saved
 * as the user types. The provider, agent, model, review and page limit choices apply to the next
 * start.
 */
export interface SharedInput {
  baseCv: AutosavedText
  /** The base CV as saved on the server; undefined until loaded. */
  savedBaseCv: string | undefined
  profileError: unknown
  providers: ProviderDto[] | undefined
  providersError: Error | null
  llm: LlmSelectionState
  review: boolean
  onReviewChange: (review: boolean) => void
  /** «Уместить на 1 страницу»: the page limit for the agent and the PDF. */
  onePage: boolean
  onOnePageChange: (onePage: boolean) => void
  /** «Сжать до лимита символов»: with the page limit, an LLM pass shortens a CV over the limit. */
  compress: boolean
  onCompressChange: (compress: boolean) => void
  /** «Выбрать навыки вакансии»: pause after the skills are extracted so the user chooses which to claim. */
  selectSkills: boolean
  onSelectSkillsChange: (selectSkills: boolean) => void
  invention: InventionPolicy
  onInventionChange: (changes: Partial<InventionPolicy>) => void
}

interface Props {
  tab: VacancyTab
  /** Another vacancy is shown: this one stays mounted, so its job keeps polling and its review edits stay. */
  hidden: boolean
  onChange: (changes: VacancyChanges) => void
  shared: SharedInput
  onOpenApplication: (applicationId: number | null) => void
}

/** One vacancy: its pipeline tabs and step panels, and the footer that starts, cancels and resets its job. */
export function VacancyWorkspace({ tab, hidden, onChange, shared, onOpenApplication }: Props) {
  const { jobId, vacancyText, companyName, vacancyUrl, comment } = tab
  const extraPrompt = tab.extraPrompt ?? ''
  const { baseCv, savedBaseCv, llm, review, onePage, compress, selectSkills, invention } = shared
  const cv = validateCv(baseCv.value)
  const scope = useId()

  const createJob = useCreateJob()
  const cancelJob = useCancelJob()
  const submitApplication = useSubmitApplication()
  // A saved job that no longer exists (expired after Jobs:Ttl) is forgotten and not shown.
  const job = useJob(jobId, () => onChange({ jobId: null }))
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
      onePage,
      compress,
      selectSkills,
      invention,
      // Empty fields are left out: they are optional.
      ...(companyName.trim() && { companyName: companyName.trim() }),
      ...(vacancyUrl.trim() && { vacancyUrl: vacancyUrl.trim() }),
      ...(extraPrompt.trim() && { extraPrompt: extraPrompt.trim() }),
    }
  }

  const submit = () => {
    const request = buildRequest()
    if (!request) return
    primeSounds()
    cancelJob.reset()
    submitApplication.reset()
    createJob.mutate(request, { onSuccess: response => onChange({ jobId: response.jobId }) })
  }

  const current = jobId !== null && !jobNotFound ? job.data : undefined

  // A new job with the shown job's vacancy terms and an edited choice: no extraction, no pause for the choice.
  const regenerate = ({ selected, excluded }: SkillChoice) => {
    const request = buildRequest()
    if (!request || !current?.jobKeywords) return
    primeSounds()
    cancelJob.reset()
    submitApplication.reset()
    createJob.mutate(
      { ...request, skills: { keywords: current.jobKeywords, selected, excluded } },
      { onSuccess: response => onChange({ jobId: response.jobId }) },
    )
  }
  useCompletionSound(current)
  // A rejected POST is about the latest attempt, so it hides the previous job's failure.
  const jobError = !createJob.error && current?.status === 'Failed' ? current.error : null
  // Step names follow the job's page limit; before a job is started, the footer's choice.
  const stepOnePage = current ? current.onePage : onePage
  const lengthLimit = current?.cvLengthLimit ?? null
  const apiError =
    asApiError(createJob.error) ??
    asApiError(cancelJob.error) ??
    asApiError(submitApplication.error) ??
    (jobNotFound ? null : asApiError(job.error)) ??
    asApiError(pdf.error) ??
    asApiError(shared.profileError)
  // A running job stops at its processor, so it stays Running for a moment after the request is accepted.
  const cancelling = cancelJob.isPending || (cancelJob.isSuccess && cancelJob.variables === current?.id)
  const now = useNow(current?.status === 'Queued' || current?.status === 'Running')

  // Missing keywords picked in the ATS score for the next refinement; those no longer missing drop out.
  const [keywordPicks, setKeywordPicks] = useState<{ jobId: string; keywords: string[] } | null>(null)
  const missingKeywords = current?.atsScore?.missingKeywords ?? []
  const pickedKeywords =
    current && keywordPicks?.jobId === current.id ? keywordPicks.keywords.filter(k => missingKeywords.includes(k)) : []
  const setPickedKeywords = (keywords: string[]) => current && setKeywordPicks({ jobId: current.id, keywords })
  // The picks go to the agent with «Доработать агентом», which needs the review editor.
  const canPickKeywords = current?.reviewUrl != null

  const conditions = {
    vacancyText,
    cvValid: cv.status === 'valid',
    llmReady: llm.complete,
    submitting: createJob.isPending,
    jobStatus: current?.status ?? null,
    // The request is known only for a job started since the page was loaded.
    alreadyGenerated:
      current?.status === 'Succeeded' &&
      createJob.data?.jobId === current.id &&
      JSON.stringify(createJob.variables) === JSON.stringify(buildRequest()),
  }
  const skillRegeneration: SkillRegeneration = {
    onRegenerate: regenerate,
    disabledReason:
      current?.status === 'Queued' || current?.status === 'Running'
        ? 'Задача ещё выполняется: перегенерировать можно после её завершения или отмены.'
        : !hasVacancy({ vacancyText })
          ? 'Нет текста вакансии.'
          : !buildRequest()
            ? 'Заполните базовое CV и выберите провайдера и модель.'
            : null,
    pending: createJob.isPending,
    inventSkills: invention.skills,
  }
  const cvReady = cv.status === 'valid'
  // The vacancy is optional: without it the base CV is exported as is.
  const inputReady = llm.complete
  const applicationId = current?.applicationId ?? null
  const hasComment = comment.trim() !== ''
  const hasExtraPrompt = extraPrompt.trim() !== ''

  const steps = current?.steps ?? plannedSteps(review)
  // The score belongs to the review; a job without one shows it next to the result.
  const scoreStep = steps.some(s => s.name === 'review') ? 'review' : 'export-pdf'
  const tabs: PipelineTab[] = [
    {
      id: BASE_CV_TAB,
      label: 'Базовое CV',
      status: cvReady ? 'Succeeded' : 'Pending',
      statusLabel: cvReady ? 'Заполнено' : 'Не заполнено',
      hint: 'JSON Resume',
    },
    {
      id: INPUT_TAB,
      label: 'Исходные данные',
      status: inputReady ? 'Succeeded' : 'Pending',
      statusLabel: inputReady ? 'Заполнено' : 'Не заполнено',
      hint: 'Вакансия и настройки',
    },
    {
      id: EXTRA_PROMPT_TAB,
      label: 'Инструкции для агента',
      status: hasExtraPrompt ? 'Succeeded' : 'Pending',
      statusLabel: hasExtraPrompt ? 'Заполнено' : 'Не заполнено',
      hint: 'Необязательно',
    },
    ...steps.map(step => ({
      id: step.name,
      label: stepLabel(step.name, stepOnePage, lengthLimit),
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
        current?.status === 'AwaitingSkills' ||
        current?.status === 'AwaitingReview')
    if (follow) setSelectedTab(focus.step)
  }
  const selected = tabs.some(t => t.id === selectedTab) ? selectedTab : INPUT_TAB
  const errorTab = jobError && steps.some(s => s.name === jobError.step) ? jobError.step : INPUT_TAB

  // Starts over for a new vacancy: the base CV goes back to the saved one, agent, model and review stay.
  const reset = () => {
    onChange({ vacancyText: '', companyName: '', vacancyUrl: '', comment: '', extraPrompt: '', jobId: null })
    baseCv.discard()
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
          onCompanyNameChange={value => onChange({ companyName: value })}
          onVacancyUrlChange={value => onChange({ vacancyUrl: value })}
          onOpenApplication={onOpenApplication}
        />
        <VacancyInput value={vacancyText} onChange={value => onChange({ vacancyText: value })} />
        {errorTab === INPUT_TAB && <ErrorPanel jobError={jobError} onePage={stepOnePage} lengthLimit={lengthLimit} />}
      </div>
    </>
  )

  const renderBaseCv = () => (
    <>
      <div className="panel-header">
        <h2>Базовое CV</h2>
      </div>
      <div className="form fill-form">
        <BaseCvInput text={baseCv} />
      </div>
    </>
  )

  const renderExtraPrompt = () => (
    <>
      <div className="panel-header">
        <h2>Дополнительные инструкции для агента</h2>
      </div>
      <div className="form fill-form">
        <ExtraPromptInput value={extraPrompt} onChange={value => onChange({ extraPrompt: value })} />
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
          onChange={value => onChange({ comment: value })}
          applicationId={applicationId}
          onOpenApplication={onOpenApplication}
        />
      </div>
    </>
  )

  const renderStep = (step: JobStepDto) => (
    <StepPanel
      step={step}
      onePage={stepOnePage}
      lengthLimit={lengthLimit}
      now={now}
      refinementPrompt={current?.refinementPrompt}
      headerAside={
        step.name === scoreStep &&
        current?.atsScore && (
          <AtsScorePanel
            score={current.atsScore}
            picks={canPickKeywords ? { selected: pickedKeywords, onChange: setPickedKeywords } : undefined}
          />
        )
      }
    >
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
          {step.name === 'extract-keywords' && current.status === 'AwaitingSkills' && (
            <SkillSelectionPanel key={current.id} job={current} />
          )}
          {step.name === 'extract-keywords' && current.status !== 'AwaitingSkills' && current.jobKeywords && (
            <SkillSelectionPanel key={current.id} job={current} regeneration={skillRegeneration} />
          )}
          {step.status === 'Pending' && current.status !== 'Failed' && current.status !== 'Cancelled' && (
            <div className="placeholder">Шаг начнётся после завершения предыдущих.</div>
          )}
          {step.name === scoreStep && !current.atsScore && (current.status === 'AwaitingReview' || current.status === 'Succeeded') && (
            <p className="hint">ATS score не рассчитан: вакансия не указана или оценить CV не удалось.</p>
          )}
          {/* Open while the job awaits the review and after success, until the CV is marked as sent. */}
          {step.name === 'review' && current.reviewUrl && (
            <Suspense fallback={<div className="hint">Загрузка редактора…</div>}>
              <CvReviewPanel job={current} keywords={pickedKeywords} onKeywordsChange={setPickedKeywords} />
            </Suspense>
          )}
          {step.name === 'review' && current.status === 'Succeeded' && !current.reviewUrl && (
            <p className="hint">CV отмечено как отправленное: изменить и пересобрать PDF уже нельзя.</p>
          )}
          {errorTab === step.name && <ErrorPanel jobError={jobError} onePage={stepOnePage} lengthLimit={lengthLimit} />}
          {step.name === 'export-pdf' && current.status === 'Succeeded' && (
            <SkillViolationsNotice violations={current.skillViolations ?? []} />
          )}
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
    <div
      className="vacancy"
      role="tabpanel"
      id={vacancyPanelId(tab.id)}
      aria-labelledby={vacancyTabId(tab.id)}
      hidden={hidden}
    >
      <main className="workspace">
        <PipelineTabs
          scope={scope}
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
          id={panelId(scope, selected)}
          aria-labelledby={tabId(scope, selected)}
          tabIndex={0}
        >
          <ErrorPanel apiError={apiError} />
          {selected === COMMENT_TAB
            ? renderComment()
            : selected === BASE_CV_TAB
              ? renderBaseCv()
              : selected === EXTRA_PROMPT_TAB
                ? renderExtraPrompt()
                : selectedStep
                  ? renderStep(selectedStep)
                  : renderInput()}
        </section>
      </main>
      {/* Provider, agent, model, the review toggle and the start, cancel and reset buttons stay in reach on every tab. */}
      <footer className="app-footer" aria-label="Запуск">
        {shared.providersError ? (
          <div className="field-error" role="alert">
            Не удалось загрузить список провайдеров: {shared.providersError.message}
          </div>
        ) : (
          <LlmSelector providers={shared.providers ?? []} llm={llm} />
        )}
        <label className="checkbox footer-checkbox">
          <input type="checkbox" checked={review} onChange={e => shared.onReviewChange(e.target.checked)} />
          Проверить изменения
        </label>
        <label
          className="checkbox footer-checkbox"
          title="После извлечения навыков из вакансии задача остановится: отметьте, какие навыки заявлять в CV. Отмеченные обязательно попадут в CV."
        >
          <input type="checkbox" checked={selectSkills} onChange={e => shared.onSelectSkillsChange(e.target.checked)} />
          Выбрать навыки вакансии
        </label>
        <label
          className="checkbox footer-checkbox"
          title="Агент держит CV в пределах одной страницы A4, а PDF уплотняется, пока не поместится. Без галочки PDF может занять несколько страниц. Правило из отредактированного промпта действует в любом случае."
        >
          <input type="checkbox" checked={onePage} onChange={e => shared.onOnePageChange(e.target.checked)} />
          Уместить на 1 страницу
        </label>
        <label
          className="checkbox footer-checkbox"
          title="Если CV длиннее лимита видимых символов, отдельный вызов LLM сокращает его. Без галочки шаг пропускается: CV идёт в PDF как есть, а уплотнение вёрстки остаётся."
        >
          <input
            type="checkbox"
            checked={compress}
            disabled={!onePage}
            onChange={e => shared.onCompressChange(e.target.checked)}
          />
          Сжать до лимита символов
        </label>
        <InventionSelect value={invention} onChange={shared.onInventionChange} />
        <div className="footer-actions">
          <ResetButton
            jobStatus={current?.status ?? null}
            dirty={
              vacancyText !== '' ||
              companyName !== '' ||
              vacancyUrl !== '' ||
              comment !== '' ||
              extraPrompt !== '' ||
              baseCv.value !== (savedBaseCv ?? '') ||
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
                // Recorded instead if the job is gone from the server (e.g. the API was restarted).
                fallback: {
                  companyName: current.companyName ?? (companyName.trim() || null),
                  vacancyUrl: current.vacancyUrl ?? (vacancyUrl.trim() || null),
                  vacancyText,
                  providerId: current.providerId,
                  agentId: current.agentId,
                  modelId: current.modelId,
                  adaptedAt: current.finishedAt,
                  pdfFileName: current.fileName,
                  pdfBase64: null,
                  atsScore: current.atsScore,
                },
                pdf: pdf.blob,
              })
            }
          />
          <AdaptButton {...conditions} onClick={submit} />
        </div>
      </footer>
    </div>
  )
}
