import { useId, useState } from 'react'
import type { JobDto, JobReviewDto, SkillViolationDto } from '../api/types'
import { readStorage, useLocalStorage, writeStorage } from '../hooks/useLocalStorage'
import { useCvLength } from '../hooks/useCvLength'
import { useApproveJob, useRefineJob, useReview } from '../hooks/useReview'
import { validateCv } from '../lib/cvValidation'
import { diffStats } from '../lib/diffStats'
import { findViolations, forbiddenTerms } from '../lib/skillSelection'
import { CvDiffEditor, type DiffMode } from './CvDiffEditor'
import { SkillViolationsNotice } from './SkillViolationsNotice'

const MODE_STORAGE_KEY = 'cvacc.reviewMode'

/** Unsent edits survive a page reload, like the job id itself (same tab). */
const reviewDraftKey = (jobId: string) => `cvacc.reviewDraft.${jobId}`
const instructionsDraftKey = (jobId: string) => `cvacc.reviewInstructions.${jobId}`

/** As the backend's limit for «Описание правок». */
const MAX_INSTRUCTIONS_LENGTH = 4000

/** The «Описание правок» sent to the agent: the user's text and a request to add the picked keywords. */
function buildInstructions(instructions: string, keywords: string[]) {
  const parts = [instructions.trim()]
  if (keywords.length > 0)
    parts.push(
      `Добавь в CV недостающие навыки из вакансии: ${keywords.join(', ')}. ` +
        'Внеси их в skills и, где уместно, в summary и описание опыта; пиши их так же, как в вакансии.',
    )
  return parts.filter(Boolean).join('\n\n')
}

interface Props {
  job: JobDto
  /** Missing keywords picked in the ATS score, to add on the refinement. */
  keywords: string[]
  onKeywordsChange: (keywords: string[]) => void
}

/** Review of the adapted CV: Git-style diff against the base CV, manual edits, approval. */
export default function CvReviewPanel({ job, keywords, onKeywordsChange }: Props) {
  const review = useReview(job)

  return (
    <section className="review-panel" aria-label="Проверка изменений">
      {review.data ? (
        <ReviewEditor
          key={job.id}
          jobId={job.id}
          review={review.data}
          regenerate={job.status === 'Succeeded'}
          cvLength={job.cvLength}
          cvLengthLimit={job.cvLengthLimit}
          forbidden={forbiddenTerms(job)}
          violations={job.skillViolations ?? []}
          keywords={keywords}
          onKeywordsChange={onKeywordsChange}
        />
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

function ReviewEditor({
  jobId,
  review,
  regenerate,
  cvLength,
  cvLengthLimit,
  forbidden,
  violations,
  keywords,
  onKeywordsChange,
}: {
  jobId: string
  review: JobReviewDto
  regenerate: boolean
  /** Length of the proposed CV, from the job; the counter starts from it. */
  cvLength: number | null
  /** The one-page limit; null — no counter. */
  cvLengthLimit: number | null
  /** Unselected vacancy skills that must not be in the CV; highlighted in the editor. */
  forbidden: string[]
  /** The server's violations in the proposed CV; recounted here as the user edits. */
  violations: SkillViolationDto[]
  keywords: string[]
  onKeywordsChange: (keywords: string[]) => void
}) {
  const [storedMode, setStoredMode] = useLocalStorage(MODE_STORAGE_KEY)
  const mode: DiffMode = storedMode === 'split' ? 'split' : 'unified'
  const [text, setText] = useState(() => readStorage('sessionStorage', reviewDraftKey(jobId)) ?? review.proposedCv)
  // Remounts the editor: on reset and on mode switch (it is created once per mount).
  const [generation, setGeneration] = useState(0)
  // «Описание правок»: empty by default; then the CV is approved as it is, without an agent.
  const [instructions, setInstructions] = useState(() => readStorage('sessionStorage', instructionsDraftKey(jobId)) ?? '')
  const approve = useApproveJob(jobId)
  const refine = useRefineJob(jobId)
  const fullInstructions = buildInstructions(instructions, keywords)
  const refining = fullInstructions !== ''
  const tooLong = fullInstructions.length > MAX_INSTRUCTIONS_LENGTH
  const busy = approve.isPending || refine.isPending
  const instructionsId = useId()

  const validation = validateCv(text)
  const stats = diffStats(review.baseCv, text)
  const edited = text !== review.proposedCv
  const length = useCvLength(text, review.proposedCv, cvLength, cvLengthLimit !== null)
  // Unedited — the server's list; edited — counted here (the server recounts on approval).
  const currentViolations = edited ? (findViolations(text, forbidden) ?? violations) : violations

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
    if (validation.status !== 'valid' || tooLong) return
    // Drafts are cleared before the request: the job leaves the review at once, so a success callback would not run.
    writeStorage('sessionStorage', reviewDraftKey(jobId), null)
    writeStorage('sessionStorage', instructionsDraftKey(jobId), null)
    if (refining) {
      onKeywordsChange([])
      refine.mutate({ cv: validation.cv, instructions: fullInstructions })
    } else approve.mutate(validation.cv)
  }

  return (
    <>
      <div className="review-toolbar">
        <span className="diff-stats" aria-label={`Добавлено строк: ${stats.added}, удалено строк: ${stats.removed}`}>
          <span className="diff-added">+{stats.added}</span> <span className="diff-removed">−{stats.removed}</span>
        </span>
        {cvLengthLimit !== null && length !== null && (
          <CvLengthCounter length={length} limit={cvLengthLimit} />
        )}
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
      <SkillViolationsNotice violations={currentViolations} editable />
      <CvDiffEditor
        key={`${mode}-${generation}`}
        original={review.baseCv}
        initialValue={text}
        mode={mode}
        onChange={update}
        highlightTerms={forbidden}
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
        {keywords.length > 0 && (
          <div className="hint">
            Добавить навыки: {keywords.join(', ')}{' '}
            <button type="button" className="link-button" disabled={busy} onClick={() => onKeywordsChange([])}>
              очистить
            </button>
          </div>
        )}
        {tooLong && (
          <div role="alert" className="field-error">
            Описание правок вместе с навыками длиннее {MAX_INSTRUCTIONS_LENGTH} символов
          </div>
        )}
        {refining && <div className="hint">Агент доработает отредактированное CV по этому описанию и вернёт его на проверку.</div>}
      </div>
      <div className="review-actions">
        <button type="button" className="button secondary" disabled={!edited || busy} onClick={reset}>
          Сбросить правки
        </button>
        {edited && <span className="hint">Есть ручные правки — ATS score пересчитается при подтверждении</span>}
        <button
          type="button"
          className="button primary"
          disabled={validation.status !== 'valid' || busy || tooLong}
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

/**
 * «N / limit» visible characters of the CV, highlighted over the limit. Manual edits are neither compressed nor
 * blocked: only the PDF layout fit stands between a long CV and a second page.
 */
function CvLengthCounter({ length, limit }: { length: number; limit: number }) {
  const over = length > limit
  return (
    <span
      className={over ? 'cv-length over' : 'cv-length'}
      title={
        over
          ? 'CV длиннее лимита одной страницы: сократите текст, иначе PDF может не уместиться на страницу'
          : 'Видимые символы CV и лимит одной страницы'
      }
    >
      {over && '⚠ '}Длина {length} / {limit}
    </span>
  )
}
