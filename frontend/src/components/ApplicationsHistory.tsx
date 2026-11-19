import { useEffect, useRef, useState } from 'react'
import { applicationsExportUrl } from '../api/applications'
import { asApiError } from '../api/client'
import type { ApplicationColor, ApplicationDto, UpdateApplicationRequest } from '../api/types'
import {
  useApplication,
  useApplications,
  useDeleteApplication,
  useUpdateApplication,
  useUploadApplicationCv,
} from '../hooks/useApplications'
import {
  type ApplicationOutcome,
  applicationColors,
  applicationStats,
  filterApplications,
  filterByOutcome,
  formatDate,
  MAX_COMMENT_LENGTH,
  sortApplications,
} from '../lib/applications'
import { formatLlm } from '../lib/format'
import { vacancyLinkHref } from '../lib/vacancyUrl'
import { ErrorPanel } from './ErrorPanel'

interface Props {
  /** An application to scroll to and highlight for a moment, e.g. one picked in the «Уже отправляли» notice. */
  highlightId?: number | null
}

/**
 * History of sent CVs: favorites first, then newest first, with the PDF, the CV JSON and the vacancy text of each.
 * Each application can carry a comment and a color mark, and can be marked as answered («Ответили») or rejected («Отказано»).
 * The server marks an old application without a reply as ignored («Проигнорировали»).
 */
export function ApplicationsHistory({ highlightId = null }: Props) {
  const applications = useApplications()
  const remove = useDeleteApplication()
  const update = useUpdateApplication()
  const upload = useUploadApplicationCv()
  const [query, setQuery] = useState('')
  const [outcome, setOutcome] = useState<ApplicationOutcome>('all')
  const [expanded, setExpanded] = useState<number | null>(null)
  const [editing, setEditing] = useState<number | null>(null)
  // Shown once: the highlight ends with its animation and does not come back when the row is shown again.
  const [highlighted, setHighlighted] = useState(highlightId)

  const all = applications.data ?? []
  const shown = sortApplications(filterByOutcome(filterApplications(all, query), outcome))
  const filtered = query.trim() !== '' || outcome !== 'all'

  const confirmDelete = (a: ApplicationDto) => {
    const name = a.companyName ?? 'без компании'
    if (window.confirm(`Удалить подачу «${name}» от ${formatDate(a.submittedAt)}?`)) remove.mutate(a.id)
  }

  return (
    <section className="panel history-panel" aria-label="История подач">
      <div className="panel-header">
        <h2>История подач</h2>
        <span className="hint">
          {filtered ? `Найдено: ${shown.length} из ${all.length}` : `Всего: ${all.length}`}
        </span>
        {all.length > 0 ? (
          <a className="button secondary" href={applicationsExportUrl} download>
            Экспорт в CSV
          </a>
        ) : (
          <button type="button" className="button secondary" disabled>
            Экспорт в CSV
          </button>
        )}
      </div>
      {all.length > 0 && <HistoryStats items={all} outcome={outcome} onChange={setOutcome} />}
      <ErrorPanel
        apiError={asApiError(applications.error) ?? asApiError(remove.error) ?? asApiError(update.error) ??
          asApiError(upload.error)}
      />
      <div className="field history-search">
        <label htmlFor="history-search">Поиск по компании</label>
        <input id="history-search" type="search" value={query} onChange={e => setQuery(e.target.value)} />
      </div>
      {applications.isLoading ? (
        <div className="hint">Загрузка…</div>
      ) : shown.length === 0 ? (
        <div className="placeholder">
          {all.length === 0 ? 'Подач пока нет: после адаптации нажмите «Отправлено».' : 'Ничего не найдено.'}
        </div>
      ) : (
        <div className="history-table-wrap">
          <table className="history-table">
            <thead>
              <tr>
                <th aria-label="Избранное" />
                <th>Дата подачи</th>
                <th>Компания</th>
                <th>Вакансия</th>
                <th>Провайдер · агент · модель</th>
                <th title="Совпадение CV с вакансией: базовое CV → итоговое">ATS score</th>
                <th aria-label="Действия" />
              </tr>
            </thead>
            <tbody>
              {shown.map(a => (
                <HistoryRow
                  key={a.id}
                  application={a}
                  expanded={expanded === a.id}
                  onToggle={() => setExpanded(expanded === a.id ? null : a.id)}
                  editing={editing === a.id}
                  onEdit={() => setEditing(editing === a.id ? null : a.id)}
                  onUpdate={changes => update.mutate({ id: a.id, changes })}
                  onDelete={() => confirmDelete(a)}
                  onUpload={file => upload.mutate({ id: a.id, file })}
                  uploading={upload.isPending && upload.variables.id === a.id}
                  deleting={remove.isPending && remove.variables === a.id}
                  highlighted={highlighted === a.id}
                  onHighlightEnd={() => setHighlighted(null)}
                />
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

/**
 * Totals over all applications, regardless of the search. Each counter is also a filter:
 * a click shows only that outcome, a second click (or «Подано») shows everything again.
 */
function HistoryStats({
  items,
  outcome,
  onChange,
}: {
  items: ApplicationDto[]
  outcome: ApplicationOutcome
  onChange: (outcome: ApplicationOutcome) => void
}) {
  const stats = applicationStats(items)
  const tiles: { label: string; value: number; kind: ApplicationOutcome }[] = [
    { label: 'Подано', value: stats.total, kind: 'all' },
    { label: 'Ждём ответа', value: stats.waiting, kind: 'waiting' },
    { label: 'Проигнорировали', value: stats.ignored, kind: 'ignored' },
    { label: 'Отказали', value: stats.rejected, kind: 'rejected' },
    { label: 'В работе', value: stats.inProgress, kind: 'inProgress' },
  ]
  return (
    <div className="history-stats" role="group" aria-label="Статистика подач">
      {tiles.map(t => (
        <button
          key={t.kind}
          type="button"
          className={`history-stat history-stat-${t.kind}`}
          aria-pressed={outcome === t.kind}
          title={t.kind === 'all' ? 'Показать все подачи' : `Показать только: ${t.label.toLowerCase()}`}
          onClick={() => onChange(outcome === t.kind ? 'all' : t.kind)}
        >
          <span className="history-stat-label">{t.label}</span>
          <span className="history-stat-value">{t.value}</span>
        </button>
      ))}
    </div>
  )
}

const COLUMNS = 7

interface RowProps {
  application: ApplicationDto
  expanded: boolean
  editing: boolean
  deleting: boolean
  uploading: boolean
  highlighted: boolean
  onToggle: () => void
  onEdit: () => void
  onUpdate: (changes: UpdateApplicationRequest) => void
  onDelete: () => void
  onUpload: (file: File) => void
  onHighlightEnd: () => void
}

function HistoryRow({
  application: a,
  expanded,
  editing,
  deleting,
  uploading,
  highlighted,
  onToggle,
  onEdit,
  onUpdate,
  onDelete,
  onUpload,
  onHighlightEnd,
}: RowProps) {
  const details = useApplication(a.id, expanded)
  const rowRef = useRef<HTMLTableRowElement>(null)
  const fileRef = useRef<HTMLInputElement>(null)
  useEffect(() => {
    if (highlighted) rowRef.current?.scrollIntoView({ block: 'center', behavior: 'smooth' })
  }, [highlighted])
  return (
    <>
      <tr
        ref={rowRef}
        className={['history-row', a.color && `history-color-${a.color}`,
          a.isAnswered && 'history-answered', a.isRejected && 'history-rejected', a.isIgnored && 'history-ignored',
          highlighted && 'history-highlight']
          .filter(Boolean)
          .join(' ')}
        onAnimationEnd={e => highlighted && e.animationName === 'history-highlight' && onHighlightEnd()}
      >
        <td>
          <button
            type="button"
            className={a.isFavorite ? 'history-star active' : 'history-star'}
            aria-pressed={a.isFavorite}
            aria-label={a.isFavorite ? 'Убрать из избранного' : 'В избранное'}
            title={a.isFavorite ? 'Убрать из избранного' : 'В избранное'}
            onClick={() => onUpdate({ isFavorite: !a.isFavorite })}
          >
            {a.isFavorite ? '★' : '☆'}
          </button>
        </td>
        <td title={`CV адаптировано: ${formatDate(a.adaptedAt)}`}>{formatDate(a.submittedAt)}</td>
        <td>
          {a.companyName ?? '—'}
          {a.isAnswered && <span className="history-answered-badge">Ответили</span>}
          {a.isRejected && <span className="history-rejected-badge">Отказано</span>}
          {a.isIgnored && (
            <span className="history-ignored-badge" title="Работодатель давно не отвечает (по умолчанию — больше двух недель)">
              Проигнорировали
            </span>
          )}
          {a.comment && !editing && <div className="history-comment">{a.comment}</div>}
        </td>
        <td className="history-url">
          <VacancyLink text={a.vacancyUrl} />
        </td>
        <td className="hint">
          {formatLlm(a)}
        </td>
        <td title={a.atsScore ? `Базовое CV: ${a.atsScore.baseOverall.toFixed(1)}` : undefined}>
          {a.atsScore ? a.atsScore.overall.toFixed(1) : '—'}
        </td>
        <td>
          <div className="history-actions">
            {a.pdfUrl && (
              <a className="button secondary" href={a.pdfUrl} target="_blank" rel="noreferrer">
                PDF
              </a>
            )}
            {a.cvUrl && (
              <a className="button secondary" href={a.cvUrl} download>
                JSON
              </a>
            )}
            <button
              type="button"
              className="button secondary"
              disabled={uploading}
              title="Загрузить CV в эту запись: PDF заменит PDF, JSON — CV JSON"
              onClick={() => fileRef.current?.click()}
            >
              {uploading ? 'Загрузка…' : 'Загрузить CV'}
            </button>
            <input
              ref={fileRef}
              type="file"
              accept=".pdf,.json,application/pdf,application/json"
              hidden
              onChange={e => {
                const file = e.target.files?.[0]
                e.target.value = ''
                if (file) onUpload(file)
              }}
            />
            <button type="button" className="button secondary" aria-expanded={expanded} onClick={onToggle}>
              Вакансия
            </button>
            <button type="button" className="button secondary" aria-expanded={editing} onClick={onEdit}>
              Комментарий
            </button>
            <ColorPicker color={a.color} onChange={color => onUpdate({ color: color ?? '' })} />
            <button
              type="button"
              className="button secondary"
              aria-pressed={a.isAnswered}
              title={a.isAnswered ? 'Снять отметку об ответе' : 'Пометить, что работодатель ответил'}
              onClick={() => onUpdate({ isAnswered: !a.isAnswered })}
            >
              {a.isAnswered ? 'Снять ответ' : 'Ответили'}
            </button>
            <button
              type="button"
              className="button secondary"
              aria-pressed={a.isRejected}
              title={a.isRejected ? 'Снять отметку об отказе' : 'Пометить вакансию как отказанную'}
              onClick={() => onUpdate({ isRejected: !a.isRejected })}
            >
              {a.isRejected ? 'Снять отказ' : 'Отказано'}
            </button>
            <button type="button" className="button secondary" disabled={deleting} onClick={onDelete}>
              Удалить
            </button>
          </div>
        </td>
      </tr>
      {editing && (
        <tr className="history-details">
          <td colSpan={COLUMNS}>
            <CommentEditor
              initial={a.comment ?? ''}
              onSave={comment => {
                onUpdate({ comment })
                onEdit()
              }}
              onCancel={onEdit}
            />
          </td>
        </tr>
      )}
      {expanded && (
        <tr className="history-details">
          <td colSpan={COLUMNS}>
            {details.isLoading ? (
              <span className="hint">Загрузка…</span>
            ) : details.error ? (
              <span className="field-error">{details.error.message}</span>
            ) : (
              <pre className="history-vacancy">{details.data?.vacancyText}</pre>
            )}
          </td>
        </tr>
      )}
    </>
  )
}

function CommentEditor({
  initial,
  onSave,
  onCancel,
}: {
  initial: string
  onSave: (comment: string) => void
  onCancel: () => void
}) {
  const [text, setText] = useState(initial)
  return (
    <form
      className="history-comment-editor"
      onSubmit={e => {
        e.preventDefault()
        onSave(text)
      }}
    >
      <textarea
        aria-label="Комментарий"
        value={text}
        maxLength={MAX_COMMENT_LENGTH}
        rows={3}
        autoFocus
        onChange={e => setText(e.target.value)}
        onKeyDown={e => {
          if (e.key === 'Escape') onCancel()
          if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) onSave(text)
        }}
      />
      <div className="history-actions">
        <span className="hint">Ctrl+Enter — сохранить, Esc — отмена</span>
        <button type="button" className="button secondary" onClick={onCancel}>
          Отмена
        </button>
        <button type="submit" className="button">
          Сохранить
        </button>
      </div>
    </form>
  )
}

/** The vacancy "link" is free text: a URL or an email becomes a link, anything else is shown as is. */
export function VacancyLink({ text }: { text: string | null }) {
  if (!text) return '—'
  const href = vacancyLinkHref(text)
  return href ? (
    <a href={href} target="_blank" rel="noreferrer noopener">
      {text}
    </a>
  ) : (
    text
  )
}

/** A swatch button that opens a palette; closes on a choice, Escape or a click outside. */
function ColorPicker({
  color,
  onChange,
}: {
  color: ApplicationColor | null
  onChange: (color: ApplicationColor | null) => void
}) {
  const [open, setOpen] = useState(false)
  const ref = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!open) return
    const close = (e: MouseEvent) => {
      if (!ref.current?.contains(e.target as Node)) setOpen(false)
    }
    document.addEventListener('mousedown', close)
    return () => document.removeEventListener('mousedown', close)
  }, [open])

  const choose = (value: ApplicationColor | null) => {
    setOpen(false)
    if (value !== color) onChange(value)
  }

  const current = applicationColors.find(c => c.value === color)
  return (
    <div className="history-color-picker" ref={ref} onKeyDown={e => e.key === 'Escape' && setOpen(false)}>
      <button
        type="button"
        className="button secondary"
        aria-haspopup="true"
        aria-expanded={open}
        title={current ? `Цвет: ${current.label}` : 'Пометить цветом'}
        onClick={() => setOpen(!open)}
      >
        <span className={`history-swatch history-color-${color ?? 'none'}`} aria-hidden="true" />
        Цвет
      </button>
      {open && (
        <div className="history-palette" role="group" aria-label="Цвет записи">
          {applicationColors.map(c => (
            <button
              key={c.value}
              type="button"
              className={`history-swatch history-color-${c.value}`}
              aria-label={c.label}
              aria-pressed={c.value === color}
              title={c.label}
              onClick={() => choose(c.value)}
            />
          ))}
          <button
            type="button"
            className="history-swatch history-color-none"
            aria-label="Без цвета"
            aria-pressed={color === null}
            title="Без цвета"
            onClick={() => choose(null)}
          />
        </div>
      )}
    </div>
  )
}
