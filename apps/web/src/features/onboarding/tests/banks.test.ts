import { describe, expect, it } from 'vitest'

import { bankRows, matchingBanks, MAX_VISIBLE_BANKS } from '../lib/banks'

const toBanks = (names: string[]) => names.map((name) => ({ name }))
const matchingNames = (term: string) => matchingBanks(banks, term).map(({ name }) => name)

const banks = toBanks([
  'Danske Andelskassers Bank',
  'Danske Bank',
  'Jyske Bank',
  'Lån & Spar',
  'Lægernes Bank',
  'Nordea Bank',
  'Ringkjøbing Landbobank',
  'Skjern Bank',
  'Spar Nord Bank',
  'Sparekassen Sjælland-Fyn',
  'Ærø Sparekasse',
])
const other = { name: 'Anden bank' }

describe('matchingBanks', () => {
  it('keeps the list order with nothing typed', () => {
    expect(matchingNames('')).toEqual(banks.map(({ name }) => name))
  })

  it('puts a word starting with the text before a name only containing it', () => {
    expect(matchingNames('sk')).toEqual([
      'Skjern Bank',
      'Danske Andelskassers Bank',
      'Danske Bank',
      'Jyske Bank',
    ])
  })

  it('ignores case, spaces and hyphens', () => {
    expect(matchingNames(' FYN ')).toEqual(['Sparekassen Sjælland-Fyn'])
    expect(matchingNames('danskebank')).toEqual(['Danske Bank'])
    expect(matchingNames('lån & spar')).toEqual(['Lån & Spar'])
  })

  it('matches one typo from three letters on, below exact matches', () => {
    expect(matchingNames('Nordae')).toEqual(['Nordea Bank'])
    expect(matchingNames('Ringkøbing')).toEqual(['Ringkjøbing Landbobank'])
    expect(matchingNames('nx')).toEqual([])
    expect(matchingNames('Nrodae')).toEqual([])
    expect(matchingNames('lan').slice(0, 2)).toEqual([
      'Ringkjøbing Landbobank',
      'Sparekassen Sjælland-Fyn',
    ])
  })

  it('keeps a bank in the visible rows on every keystroke from the third letter of a typo', () => {
    for (const [term, bank] of [
      ['noedea', 'Nordea Bank'],
      ['damske bank', 'Danske Bank'],
      ['ringkøbing', 'Ringkjøbing Landbobank'],
    ] as const) {
      for (let length = 3; length <= term.length; length++) {
        const prefix = term.slice(0, length)
        expect(bankRows(matchingBanks(banks, prefix), other), prefix).toContainEqual({ name: bank })
      }
    }
  })
})

describe('bankRows', () => {
  const many = toBanks(Array.from({ length: 20 }, (_, index) => `Bank ${index}`))

  it('shows at most eight matching banks, without another bank', () => {
    const rows = bankRows(many, other)
    expect(rows).toHaveLength(MAX_VISIBLE_BANKS)
    expect(rows).not.toContain(other)
  })

  it('shows only another bank when nothing matches', () => {
    expect(bankRows([], other)).toEqual([other])
  })

  it('shows eight banks when the list has no option for another bank', () => {
    expect(bankRows(many, null)).toHaveLength(MAX_VISIBLE_BANKS)
  })
})
