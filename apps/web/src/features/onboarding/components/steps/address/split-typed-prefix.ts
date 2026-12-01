export function splitTypedPrefix(text: string, term: string): { typed: string; rest: string } {
  const needle = term.trim().toLocaleLowerCase('da')
  const haystack = text.toLocaleLowerCase('da')
  let length = 0
  while (length < needle.length && haystack[length] === needle[length]) length++
  return { typed: text.slice(0, length), rest: text.slice(length) }
}
