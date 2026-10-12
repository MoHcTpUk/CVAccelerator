import { describe, expect, it } from 'vitest'
import { validateCv } from './cvValidation'

describe('validateCv', () => {
  it('treats blank text as empty', () => {
    expect(validateCv('  \n')).toEqual({ status: 'empty' })
  })

  it('accepts an object root', () => {
    expect(validateCv('{"basics":{"name":"A"}}')).toEqual({ status: 'valid', cv: { basics: { name: 'A' } } })
  })

  it.each(['[]', '"text"', '42', 'null'])('rejects non-object root %s', text => {
    expect(validateCv(text)).toMatchObject({ status: 'invalid', error: 'Корень CV должен быть JSON-объектом' })
  })

  it('includes the SyntaxError message', () => {
    expect(validateCv('{oops')).toMatchObject({ status: 'invalid', error: expect.stringContaining('SyntaxError:') })
  })
})
