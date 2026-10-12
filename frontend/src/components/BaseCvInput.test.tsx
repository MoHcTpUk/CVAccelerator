import { useState } from 'react'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { describe, expect, it, vi } from 'vitest'
import type { CvValidation } from '../lib/cvValidation'
import { validCvText } from '../test/utils'
import { BASE_CV_STORAGE_KEY, BaseCvInput } from './BaseCvInput'

function Harness({ onChange }: { onChange: (value: string, validation: CvValidation) => void }) {
  const [value, setValue] = useState('')
  return (
    <BaseCvInput
      value={value}
      onChange={(text, validation) => {
        setValue(text)
        onChange(text, validation)
      }}
    />
  )
}

describe('BaseCvInput', () => {
  it('shows the SyntaxError text and reports invalid JSON', async () => {
    const onChange = vi.fn()
    render(<Harness onChange={onChange} />)

    await userEvent.type(screen.getByLabelText('Базовое CV (JSON Resume)'), '{{"a"')

    expect(screen.getByRole('alert')).toHaveTextContent(/SyntaxError/)
    expect(onChange).toHaveBeenLastCalledWith('{"a"', expect.objectContaining({ status: 'invalid' }))
    expect(localStorage.getItem(BASE_CV_STORAGE_KEY)).toBeNull()
  })

  it('rejects JSON whose root is not an object', async () => {
    const onChange = vi.fn()
    render(<Harness onChange={onChange} />)

    await userEvent.type(screen.getByLabelText('Базовое CV (JSON Resume)'), '[[1]')

    expect(screen.getByRole('alert')).toHaveTextContent('Корень CV должен быть JSON-объектом')
    expect(onChange).toHaveBeenLastCalledWith('[1]', expect.objectContaining({ status: 'invalid' }))
  })

  it('saves a valid CV to localStorage', async () => {
    const onChange = vi.fn()
    render(<Harness onChange={onChange} />)

    await userEvent.click(screen.getByLabelText('Базовое CV (JSON Resume)'))
    await userEvent.paste(validCvText)

    expect(screen.queryByRole('alert')).not.toBeInTheDocument()
    expect(onChange).toHaveBeenLastCalledWith(validCvText, expect.objectContaining({ status: 'valid' }))
    expect(localStorage.getItem(BASE_CV_STORAGE_KEY)).toBe(validCvText)
  })

  it('fills the field from an uploaded file', async () => {
    const onChange = vi.fn()
    render(<Harness onChange={onChange} />)

    const file = new File([validCvText], 'base-cv.json', { type: 'application/json' })
    await userEvent.upload(screen.getByLabelText('Файл CV'), file)

    expect(await screen.findByDisplayValue(/"Test Person"/)).toBeInTheDocument()
    expect(onChange).toHaveBeenLastCalledWith(validCvText, expect.objectContaining({ status: 'valid' }))
    expect(localStorage.getItem(BASE_CV_STORAGE_KEY)).toBe(validCvText)
  })
})
