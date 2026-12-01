import { stringifySearchWith } from '@tanstack/react-router'

// The default parser JSON-parses values, so `?utm_content=123` becomes a number and fails `z.string()`.
export const parseSearch = (searchStr: string): Record<string, string> =>
  Object.fromEntries(new URLSearchParams(searchStr))

// shortcut: values parse back only as strings (last one wins on repeated keys); switch to a real parser when a route needs arrays or objects.
export const stringifySearch = stringifySearchWith(JSON.stringify)
