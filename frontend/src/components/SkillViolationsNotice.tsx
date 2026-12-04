import type { SkillViolationDto } from '../api/types'
import { describeViolations } from '../lib/skillSelection'

interface Props {
  violations: SkillViolationDto[]
  /** On the review: the user may still edit the CV, the notice says so. */
  editable?: boolean
}

/** Forbidden (unselected or excluded) vacancy skills left in the CV (where they are); nothing when there are none. */
export function SkillViolationsNotice({ violations, editable = false }: Props) {
  if (violations.length === 0) return null
  const terms = [...new Set(violations.map(v => v.term))]
  return (
    <div className="skill-violations" role="status">
      <strong>⚠ В CV остались снятые или исключённые навыки: {terms.join(', ')}.</strong>{' '}
      <span className="hint">Где: {describeViolations(violations)}.</span>
      {editable && (
        <div className="hint">
          Вхождения подсвечены в редакторе. Уберите их или подтвердите CV как есть — подтверждение не заблокировано.
        </div>
      )}
    </div>
  )
}
