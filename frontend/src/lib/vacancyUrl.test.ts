import { describe, expect, it } from 'vitest'
import { vacancyLinkHref } from './vacancyUrl'

describe('vacancyLinkHref', () => {
  it.each([
    ['https://contoso.example/jobs/1', 'https://contoso.example/jobs/1'],
    [' http://hh.ru/vacancy/42 ', 'http://hh.ru/vacancy/42'],
    ['hr@contoso.example', 'mailto:hr@contoso.example'],
  ])('links %j', (text, href) => {
    expect(vacancyLinkHref(text)).toBe(href)
  })

  it.each(['', 'contoso.example/jobs/1', 'javascript:alert(1)', 'Telegram @contoso_hr', 'по рекомендации'])(
    'shows %j as plain text',
    text => {
      expect(vacancyLinkHref(text)).toBeNull()
    },
  )
})
