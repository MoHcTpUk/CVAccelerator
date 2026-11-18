import { useState, type DragEvent } from 'react'
import { asApiError } from '../api/client'
import type { SaveSourceRequest, SourceDto } from '../api/types'
import {
  useCreateSource,
  useDeleteSource,
  useReorderSources,
  useSources,
  useUpdateSource,
} from '../hooks/useSources'
import { VacancyLink } from './ApplicationsHistory'
import { ErrorPanel } from './ErrorPanel'

/** Max lengths of the fields (the server checks the same). */
const MAX_NAME_LENGTH = 2000
const MAX_COMMENT_LENGTH = 4000

const COLUMNS = 5

/** Marks a drag as one of this list's rows; a custom type also keeps text inputs from accepting the drop. */
const DRAG_TYPE = 'application/x-cv-accelerator-source'

/** `yyyy-MM-dd` as «08.11.2026»: a calendar day, so no time zone must shift it. */
const formatDay = (day: string) => day.split('-').reverse().join('.')

/** Today in the user's time zone as `yyyy-MM-dd`. */
function today() {
  const now = new Date()
  const pad = (n: number) => String(n).padStart(2, '0')
  return `${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`
}

/** Where a dragged row would land: right before or after the row `id`. */
type DropTarget = { id: number; after: boolean }

/** `ids` with `moved` placed at `target`; `moved` must not be the target row itself. */
function moveTo(ids: number[], moved: number, target: DropTarget) {
  const rest = ids.filter(id => id !== moved)
  const index = rest.indexOf(target.id) + (target.after ? 1 : 0)
  return [...rest.slice(0, index), moved, ...rest.slice(index)]
}

/** The user's list of places to look for vacancies, each with the day it was last checked and a comment. */
export function SourcesList() {
  const sources = useSources()
  const create = useCreateSource()
  const update = useUpdateSource()
  const remove = useDeleteSource()
  const reorder = useReorderSources()
  const [adding, setAdding] = useState(false)
  const [editing, setEditing] = useState<number | null>(null)
  const [dragged, setDragged] = useState<number | null>(null)
  const [dropTarget, setDropTarget] = useState<DropTarget | null>(null)

  const all = sources.data ?? []

  const startDrag = (e: DragEvent<HTMLElement>, id: number) => {
    e.dataTransfer.setData(DRAG_TYPE, String(id))
    e.dataTransfer.effectAllowed = 'move'
    const row = e.currentTarget.closest('tr')
    if (row) e.dataTransfer.setDragImage(row, 12, 12)
    setDragged(id)
  }
  const endDrag = () => {
    setDragged(null)
    setDropTarget(null)
  }
  const dragOverRow = (e: DragEvent<HTMLTableRowElement>, id: number) => {
    if (dragged === null) return
    if (dragged === id) {
      setDropTarget(null)
      return
    }
    e.preventDefault()
    e.dataTransfer.dropEffect = 'move'
    const { top, height } = e.currentTarget.getBoundingClientRect()
    const after = e.clientY > top + height / 2
    setDropTarget(current => (current?.id === id && current.after === after ? current : { id, after }))
  }
  const dragLeaveRows = (e: DragEvent<HTMLTableSectionElement>) => {
    if (!e.currentTarget.contains(e.relatedTarget as Node | null)) setDropTarget(null)
  }
  const dropOnRows = (e: DragEvent<HTMLTableSectionElement>) => {
    if (dragged === null) return
    e.preventDefault()
    if (dropTarget) {
      const ids = all.map(source => source.id)
      const order = moveTo(ids, dragged, dropTarget)
      if (order.some((id, index) => id !== ids[index])) reorder.mutate(order)
    }
    endDrag()
  }
  const rowClass = (id: number) => {
    if (id === dragged) return 'source-dragged'
    if (id !== dropTarget?.id) return undefined
    return dropTarget.after ? 'source-drop-after' : 'source-drop-before'
  }

  const closeAdding = () => {
    setAdding(false)
    create.reset()
  }
  const closeEditing = () => {
    setEditing(null)
    update.reset()
  }
  const markCheckedToday = (source: SourceDto) =>
    update.mutate({
      id: source.id,
      request: { name: source.name, lastCheckedOn: today(), comment: source.comment ?? '' },
    })
  const confirmDelete = (source: SourceDto) => {
    if (window.confirm(`Удалить источник «${source.name}»?`)) remove.mutate(source.id)
  }

  return (
    <section className="panel" aria-label="Источники">
      <div className="panel-header">
        <h2>Источники</h2>
        <span className="hint">Всего: {all.length}</span>
        <button type="button" className="button" disabled={adding} onClick={() => setAdding(true)}>
          Добавить
        </button>
      </div>
      <ErrorPanel
        apiError={
          asApiError(sources.error) ??
          asApiError(create.error) ??
          asApiError(update.error) ??
          asApiError(remove.error) ??
          asApiError(reorder.error)
        }
      />
      {adding && (
        <SourceForm
          saving={create.isPending}
          onSave={request => create.mutate(request, { onSuccess: closeAdding })}
          onCancel={closeAdding}
        />
      )}
      {sources.isLoading ? (
        <div className="hint">Загрузка…</div>
      ) : all.length === 0 ? (
        <div className="placeholder">Источников пока нет: нажмите «Добавить».</div>
      ) : (
        <div className="history-table-wrap">
          <table className="history-table">
            <thead>
              <tr>
                <th aria-label="Порядок" />
                <th>Источник</th>
                <th>Последняя дата проверки</th>
                <th>Комментарий</th>
                <th aria-label="Действия" />
              </tr>
            </thead>
            <tbody onDragLeave={dragLeaveRows} onDrop={dropOnRows}>
              {all.map(source =>
                editing === source.id ? (
                  <tr
                    key={source.id}
                    className={['history-details', rowClass(source.id)].filter(Boolean).join(' ')}
                    onDragOver={e => dragOverRow(e, source.id)}
                  >
                    <td colSpan={COLUMNS}>
                      <SourceForm
                        initial={source}
                        saving={update.isPending}
                        onSave={request => update.mutate({ id: source.id, request }, { onSuccess: closeEditing })}
                        onCancel={closeEditing}
                      />
                    </td>
                  </tr>
                ) : (
                  <tr key={source.id} className={rowClass(source.id)} onDragOver={e => dragOverRow(e, source.id)}>
                    <td className="source-handle-cell">
                      <span
                        className="source-handle"
                        draggable={!reorder.isPending}
                        title="Перетащите, чтобы изменить порядок"
                        aria-hidden="true"
                        onDragStart={e => startDrag(e, source.id)}
                        onDragEnd={endDrag}
                      >
                        ⠿
                      </span>
                    </td>
                    <td className="history-url">
                      <VacancyLink text={source.name} />
                    </td>
                    <td>{source.lastCheckedOn ? formatDay(source.lastCheckedOn) : '—'}</td>
                    <td className="history-comment">{source.comment ?? '—'}</td>
                    <td>
                      <div className="history-actions">
                        <button
                          type="button"
                          className="button secondary"
                          title="Отметить, что источник проверен сегодня"
                          disabled={
                            source.lastCheckedOn === today() ||
                            (update.isPending && update.variables?.id === source.id)
                          }
                          onClick={() => markCheckedToday(source)}
                        >
                          Сегодня
                        </button>
                        <button type="button" className="button secondary" onClick={() => setEditing(source.id)}>
                          Изменить
                        </button>
                        <button
                          type="button"
                          className="button secondary"
                          disabled={remove.isPending && remove.variables === source.id}
                          onClick={() => confirmDelete(source)}
                        >
                          Удалить
                        </button>
                      </div>
                    </td>
                  </tr>
                ),
              )}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

function SourceForm({
  initial,
  saving,
  onSave,
  onCancel,
}: {
  initial?: SourceDto
  saving: boolean
  onSave: (request: SaveSourceRequest) => void
  onCancel: () => void
}) {
  const [name, setName] = useState(initial?.name ?? '')
  const [lastCheckedOn, setLastCheckedOn] = useState(initial?.lastCheckedOn ?? '')
  const [comment, setComment] = useState(initial?.comment ?? '')
  const canSave = name.trim() !== '' && !saving

  return (
    <form
      className="history-comment-editor"
      onSubmit={e => {
        e.preventDefault()
        if (canSave) onSave({ name, lastCheckedOn: lastCheckedOn || null, comment })
      }}
      onKeyDown={e => e.key === 'Escape' && onCancel()}
    >
      <div className="field-row">
        <label className="field">
          Источник
          <input
            type="text"
            value={name}
            maxLength={MAX_NAME_LENGTH}
            placeholder="Ссылка или название канала"
            autoFocus
            onChange={e => setName(e.target.value)}
          />
        </label>
        <label className="field">
          Последняя дата проверки
          <input type="date" value={lastCheckedOn} onChange={e => setLastCheckedOn(e.target.value)} />
        </label>
      </div>
      <label className="field">
        Комментарий
        <textarea
          value={comment}
          maxLength={MAX_COMMENT_LENGTH}
          rows={2}
          onChange={e => setComment(e.target.value)}
          onKeyDown={e => {
            if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) e.currentTarget.form?.requestSubmit()
          }}
        />
      </label>
      <div className="history-actions">
        <span className="hint">Esc — отмена</span>
        <button type="button" className="button secondary" onClick={onCancel}>
          Отмена
        </button>
        <button type="submit" className="button" disabled={!canSave}>
          Сохранить
        </button>
      </div>
    </form>
  )
}
