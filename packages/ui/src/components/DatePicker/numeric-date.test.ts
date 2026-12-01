import { formatDate, parseDate, typedDateText } from './numeric-date'

describe('formatDate', () => {
  it('writes day/month/year with leading zeros', () => {
    expect(formatDate(new Date(2026, 9, 6))).toBe('06/10/2026')
  })
})

describe('parseDate', () => {
  it('reads a dotted date as day, month, year', () => {
    const date = parseDate('6.10.2026')
    expect(date?.getFullYear()).toBe(2026)
    expect(date?.getMonth()).toBe(9)
    expect(date?.getDate()).toBe(6)
  })

  it('accepts slash and hyphen separators without switching the order', () => {
    expect(parseDate('6/10/2026')?.getMonth()).toBe(9)
    expect(parseDate('6-10-2026')?.getDate()).toBe(6)
  })

  it('reads eight digits without separators', () => {
    const date = parseDate('06102026')
    expect(date?.getFullYear()).toBe(2026)
    expect(date?.getMonth()).toBe(9)
    expect(date?.getDate()).toBe(6)
  })

  it('rejects digits that are not a whole date without separators', () => {
    expect(parseDate('6102026')).toBeUndefined()
    expect(parseDate('061020261')).toBeUndefined()
  })

  it('rejects a partial string and an impossible day', () => {
    expect(parseDate('6.10')).toBeUndefined()
    expect(parseDate('31.02.2026')).toBeUndefined()
  })
})

describe('typedDateText', () => {
  it.each([
    ['0', '', '0'],
    ['06', '0', '06/'],
    ['061', '06/', '06/1'],
    ['0610', '061', '06/10/'],
    ['06102', '06/10/', '06/10/2'],
    ['06102026', '0610202', '06/10/2026'],
    ['061020261', '06/10/2026', '06/10/2026'],
    ['06', '05', '06/'],
  ])('adds the slashes as digits are typed: %s', (next, previous, expected) => {
    expect(typedDateText(next, previous)).toBe(expected)
  })

  it.each([
    ['6.', '6', '6/'],
    ['6.1', '6/', '6/1'],
    ['6.10.', '6/10', '6/10/'],
    ['6.10.2026', '6/10/202', '6/10/2026'],
  ])('keeps the separators of a short day or month: %s', (next, previous, expected) => {
    expect(typedDateText(next, previous)).toBe(expected)
  })

  it('writes every separator as a slash', () => {
    expect(typedDateText('06.10.2026', '')).toBe('06/10/2026')
    expect(typedDateText('06-10-2026', '')).toBe('06/10/2026')
  })

  it('writes eight pasted digits as dd/mm/yyyy', () => {
    expect(typedDateText('06102026', '')).toBe('06/10/2026')
  })

  it('drops letters and stray separators', () => {
    expect(typedDateText('a6', '')).toBe('6')
    expect(typedDateText('/', '')).toBe('')
    expect(typedDateText('6//1', '6/')).toBe('6/1')
  })

  it.each([
    ['06/10/', '06/10/2', '06/10/'],
    ['06/10', '06/10/', '06/10'],
    ['06/', '06/1', '06/'],
    ['06', '06/', '06'],
  ])('does not add a slash back when deleting: %s', (next, previous, expected) => {
    expect(typedDateText(next, previous)).toBe(expected)
  })
})
