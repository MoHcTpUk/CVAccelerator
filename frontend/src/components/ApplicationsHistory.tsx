import { useState } from 'react'
import { applicationsExportUrl } from '../api/applications'
import { asApiError } from '../api/client'
import type { ApplicationDto } from '../api/types'
import { useApplication, useApplications, useDeleteApplication } from '../hooks/useApplications'
import { filterApplications, formatDate } from '../lib/applications'
import { ErrorPanel } from './ErrorPanel'

/** History of sent CVs: newest first, with the PDF, the CV JSON and the vacancy text of each. */
export function ApplicationsHistory() {
  const applications = useApplications()
  const remove = useDeleteApplication()
  const [query, setQuery] = useState('')
  const [expanded, setExpanded] = useState<number | null>(null)

  const all = applications.data ?? []
  const shown = filterApplications(all, query)

  const confirmDelete = (a: ApplicationDto) => {
    const name = a.companyName ?? 'без компании'
    if (window.confirm(`Удалить подачу «${name}» от ${formatDate(a.submittedAt)}?`)) remove.mutate(a.id)
  }

  return (
    <section className="panel history-panel" aria-label="История подач">
      <div className="panel-header">
        <h2>История подач</h2>
        <span className="hint">
          {query.trim() === '' ? `Всего: ${all.length}` : `Найдено: ${shown.length} из ${all.length}`}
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
      <ErrorPanel apiError={asApiError(applications.error) ?? asApiError(remove.error)} />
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
                <th>Дата подачи</th>
                <th>Компания</th>
                <th>Вакансия</th>
                <th>Агент · модель</th>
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
                  onDelete={() => confirmDelete(a)}
                  deleting={remove.isPending && remove.variables === a.id}
                />
              ))}
            </tbody>
          </table>
        </div>
      )}
    </section>
  )
}

interface RowProps {
  application: ApplicationDto
  expanded: boolean
  deleting: boolean
  onToggle: () => void
  onDelete: () => void
}

function HistoryRow({ application: a, expanded, deleting, onToggle, onDelete }: RowProps) {
  const details = useApplication(a.id, expanded)
  return (
    <>
      <tr>
        <td title={`CV адаптировано: ${formatDate(a.adaptedAt)}`}>{formatDate(a.submittedAt)}</td>
        <td>{a.companyName ?? '—'}</td>
        <td className="history-url">
          {a.vacancyUrl ? (
            <a href={a.vacancyUrl} target="_blank" rel="noreferrer noopener">
              {a.vacancyUrl}
            </a>
          ) : (
            '—'
          )}
        </td>
        <td className="hint">
          {a.agentId} · {a.modelId}
        </td>
        <td>
          <div className="history-actions">
            <a className="button secondary" href={a.pdfUrl} target="_blank" rel="noreferrer">
              PDF
            </a>
            <a className="button secondary" href={a.cvUrl} download>
              JSON
            </a>
            <button type="button" className="button secondary" aria-expanded={expanded} onClick={onToggle}>
              Вакансия
            </button>
            <button type="button" className="button secondary" disabled={deleting} onClick={onDelete}>
              Удалить
            </button>
          </div>
        </td>
      </tr>
      {expanded && (
        <tr className="history-details">
          <td colSpan={5}>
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
