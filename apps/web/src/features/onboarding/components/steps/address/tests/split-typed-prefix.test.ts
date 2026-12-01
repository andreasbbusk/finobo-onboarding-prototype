import { describe, expect, it } from 'vitest'

import { splitTypedPrefix } from '../split-typed-prefix'

describe('splitTypedPrefix', () => {
  it('splits off the typed part, keeping the suggestion casing', () => {
    expect(splitTypedPrefix('Vestergade 12, 1. th', 'vestergade 12')).toEqual({
      typed: 'Vestergade 12',
      rest: ', 1. th',
    })
  })

  it('stops where the term and the suggestion part ways', () => {
    expect(splitTypedPrefix('Vestergade 1, 2. mf', 'Vestergade 12')).toEqual({
      typed: 'Vestergade 1',
      rest: ', 2. mf',
    })
  })

  it('ignores spaces around the term', () => {
    expect(splitTypedPrefix('Ny Prøvevej 12', '  ny prøve ')).toEqual({
      typed: 'Ny Prøve',
      rest: 'vej 12',
    })
  })

  it('returns everything as rest when nothing matches', () => {
    expect(splitTypedPrefix('Åboulevarden 3', 'Vester')).toEqual({
      typed: '',
      rest: 'Åboulevarden 3',
    })
  })
})
