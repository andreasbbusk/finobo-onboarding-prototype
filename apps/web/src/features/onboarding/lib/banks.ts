import type { BankResponse } from '@finobo/api-contracts/generated/client'

export const MAX_VISIBLE_BANKS = 8

function fold(text: string) {
  return text.toLocaleLowerCase('da-DK').replace(/[^\p{L}\p{N}]/gu, '')
}

function oneTypoFromStart(typed: string, name: string) {
  let same = 0
  while (same < typed.length && typed[same] === name[same]) same++
  const [x, y] = [typed.slice(same), name.slice(same)]
  return (
    y.slice(1).startsWith(x.slice(1)) ||
    y.startsWith(x.slice(1)) ||
    y.slice(1).startsWith(x) ||
    (x[0] === y[1] && x[1] === y[0] && y.slice(2).startsWith(x.slice(2)))
  )
}

/** The banks that contain the typed text, word starts first, then those one typo away. */
export function matchingBanks(banks: readonly BankResponse[], term: string): BankResponse[] {
  const needle = fold(term)
  const rank = ({ name }: BankResponse) => {
    const words = name.split(/[\s-]+/)
    const tails = words.map((_, index) => fold(words.slice(index).join('')))
    if (tails.some((tail) => tail.startsWith(needle))) return 0
    if (tails[0]?.includes(needle)) return 1
    // Always listed, not only when nothing else matches, so a bank stays while typing.
    const typo = needle.length >= 3 && tails.some((tail) => oneTypoFromStart(needle, tail))
    return typo ? 2 : Number.POSITIVE_INFINITY
  }
  return banks
    .filter((bank) => rank(bank) < Number.POSITIVE_INFINITY)
    .sort((a, b) => rank(a) - rank(b))
}

/** At most eight matching banks, or only the option for another bank when none match. */
export function bankRows(
  matches: readonly BankResponse[],
  other: BankResponse | null,
): BankResponse[] {
  return matches.length === 0 && other ? [other] : matches.slice(0, MAX_VISIBLE_BANKS)
}
