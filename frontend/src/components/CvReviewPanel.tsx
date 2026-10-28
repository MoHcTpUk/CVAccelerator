import { useId, useState } from 'react'
import type { JobDto, JobReviewDto } from '../api/types'
import { readStorage, useLocalStorage, writeStorage } from '../hooks/useLocalStorage'
import { useApproveJob, useRefineJob, useReview } from '../hooks/useReview'
import { validateCv } from '../lib/cvValidation'
import { diffStats } from '../lib/diffStats'
import { CvDiffEditor, type DiffMode } from './CvDiffEditor'

const MODE_STORAGE_KEY = 'cvacc.reviewMode'

/** Unsent edits survive a page reload, like the job id itself (same tab). */
const reviewDraftKey = (jobId: string) => `cvacc.reviewDraft.${jobId}`
const instructionsDraftKey = (jobId: string) => `cvacc.reviewInstructions.${jobId}`

/** As the backend's limit for «Описание правок». */
const MAX_INSTRUCTIONS_LENGTH = 4000

/** Review of the adapted CV: Git-style diff against the base CV, manual edits, approval. */
export default function CvReviewPanel({ job }: { job: JobDto }) {
  const review = useReview(job)

  return (
    <section className="review-panel" aria-label="Проверка изменений">
      {review.data ? (
        <ReviewEditor key={job.id} jobId={job.id} review={review.data} regenerate={job.status === 'Succeeded'} />
      ) : review.error ? (
        <div className="field-error" role="alert">
          Не удалось загрузить изменения: {review.error.message}
        </div>
      ) : (
        <div className="hint">Загрузка изменений…</div>
      )}
    </section>
  )
}

function ReviewEditor({ jobId, review, regenerate }: { jobId: string; review: JobReviewDto; regenerate: boolean }) {
  const [storedMode, setStoredMode] = useLocalStorage(MODE_STORAGE_KEY)
  const mode: DiffMode = storedMode === 'split' ? 'split' : 'unified'
  const [text, setText] = useState(() => readStorage('sessionStorage', reviewDraftKey(jobId)) ?? review.proposedCv)
  // Remounts the editor: on reset and on mode switch (it is created once per mount).
  const [generation, setGeneration] = useState(0)
  // «Описание правок»: empty by default; then the CV is approved as it is, without an agent.
  const [instructions, setInstructions] = useState(() => readStorage('sessionStorage', instructionsDraftKey(jobId)) ?? '')
  const approve = useApproveJob(jobId)
  const refine = useRefineJob(jobId)
  const refining = instructions.trim() !== ''
  const busy = approve.isPending || refine.isPending
  const instructionsId = useId()

  const validation = validateCv(text)
  const stats = diffStats(review.baseCv, text)
  const edited = text !== review.proposedCv

  const update = (next: string) => {
    setText(next)
    writeStorage('sessionStorage', reviewDraftKey(jobId), next === review.proposedCv ? null : next)
  }

  const updateInstructions = (next: string) => {
    setInstructions(next)
    writeStorage('sessionStorage', instructionsDraftKey(jobId), next.trim() === '' ? null : next)
  }

  const reset = () => {
    update(review.proposedCv)
    setGeneration(g => g + 1)
  }

  const submit = () => {
    if (validation.status !== 'valid') return
    // Drafts are cleared before the request: the job leaves the review at once, so a success callback would not run.
    writeStorage('sessionStorage', reviewDraftKey(jobId), null)
    writeStorage('sessionStorage', instructionsDraftKey(jobId), null)
    if (refining) refine.mutate({ cv: validation.cv, instructions: instructions.trim() })
    else approve.mutate(validation.cv)
  }

  return (
    <>
      <div className="review-toolbar">
        <span className="diff-stats" aria-label={`Добавлено строк: ${stats.added}, удалено строк: ${stats.removed}`}>
          <span className="diff-added">+{stats.added}</span> <span className="diff-removed">−{stats.removed}</span>
        </span>
        <div className="segmented" role="group" aria-label="Вид сравнения">
          {(
            [
              ['unified', 'Построчно'],
              ['split', 'Рядом'],
            ] as const
          ).map(([value, label]) => (
            <button
              key={value}
              type="button"
              aria-pressed={mode === value}
              onClick={() => setStoredMode(value)}
            >
              {label}
            </button>
          ))}
        </div>
      </div>
      <p className="hint review-hint">
        Красным — что было в базовом CV, зелёным — что предложил агент. Правьте JSON прямо в редакторе;
        {mode === 'unified' ? ' кнопки у фрагмента принимают или откатывают изменение.' : ' стрелка у фрагмента возвращает исходный текст.'}
      </p>
      <CvDiffEditor
        key={`${mode}-${generation}`}
        original={review.baseCv}
        initialValue={text}
        mode={mode}
        onChange={update}
      />
      {validation.status !== 'valid' && (
        <div role="alert" className="field-error">
          {validation.status === 'empty' ? 'CV пустое' : validation.error}
        </div>
      )}
      {approve.error && (
        <div role="alert" className="field-error">
          Не удалось подтвердить: {approve.error.message}
        </div>
      )}
      {refine.error && (
        <div role="alert" className="field-error">
          Не удалось отправить на доработку: {refine.error.message}
        </div>
      )}
      <div className="field">
        <label htmlFor={instructionsId}>Описание правок</label>
        <textarea
          id={instructionsId}
          rows={3}
          value={instructions}
          maxLength={MAX_INSTRUCTIONS_LENGTH}
          disabled={busy}
          placeholder="Например: сделать summary короче, убрать пункт про Kafka, добавить Terraform в навыки"
          onChange={e => updateInstructions(e.target.value)}
        />
        <div className="hint">
          {refining
            ? 'Агент доработает отредактированное CV по этому описанию и вернёт его на проверку.'
            : 'Пусто — CV подтверждается как есть и собирается PDF без доработки агентом.'}
        </div>
      </div>
      <div className="review-actions">
        <button type="button" className="button secondary" disabled={!edited || busy} onClick={reset}>
          Сбросить правки
        </button>
        {edited && <span className="hint">Есть ручные правки</span>}
        <button
          type="button"
          className="button primary"
          disabled={validation.status !== 'valid' || busy}
          onClick={submit}
        >
          {busy
            ? 'Отправка…'
            : refining
              ? 'Доработать агентом'
              : regenerate
                ? 'Пересобрать PDF'
                : 'Подтвердить и собрать PDF'}
        </button>
      </div>
    </>
  )
}
