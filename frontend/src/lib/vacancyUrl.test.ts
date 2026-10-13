import { describe, expect, it } from 'vitest'
import { isValidVacancyUrl } from './vacancyUrl'

describe('isValidVacancyUrl', () => {
  it.each(['', '   ', 'https://contoso.example/jobs/1', ' http://hh.ru/vacancy/42 '])('accepts %j', text => {
    expect(isValidVacancyUrl(text)).toBe(true)
  })

  it.each(['contoso.example/jobs/1', 'ftp://contoso.example', 'not a url'])('rejects %j', text => {
    expect(isValidVacancyUrl(text)).toBe(false)
  })
})
