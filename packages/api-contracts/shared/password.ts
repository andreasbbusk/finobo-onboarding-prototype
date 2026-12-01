/**
 * The tenant's password rule, mirrored so a password Entra would refuse is a 400 before any
 * session is revoked (D155). The unpublished banned-password list cannot be mirrored.
 * Kept in step with `AuthFieldRules` by `CrossLanguageContractTests`.
 */
export const PASSWORD_MIN_LENGTH = 8

export const PASSWORD_MAX_LENGTH = 256

export const PASSWORD_CHARACTER_CLASSES = 3

/** The tenant's symbol class, which is also the only punctuation it allows. */
export const PASSWORD_SYMBOLS = '@#$%^&*-_!+=[]{}|\\:\',.?/`~"();<> '

/** The key a refused password is reported with; `apps/web` reads it, not prose. */
export const PASSWORD_POLICY_MESSAGE = 'password_policy'

const LOWERCASE = /[a-z]/
const UPPERCASE = /[A-Z]/
const DIGIT = /[0-9]/

function isSymbol(character: string): boolean {
  return PASSWORD_SYMBOLS.includes(character)
}

function characterClasses(password: string): number {
  return (
    Number(LOWERCASE.test(password)) +
    Number(UPPERCASE.test(password)) +
    Number(DIGIT.test(password)) +
    Number([...password].some(isSymbol))
  )
}

/** Whether the tenant's documented rule accepts this password. */
export function meetsPasswordPolicy(password: string): boolean {
  if (password.length < PASSWORD_MIN_LENGTH || password.length > PASSWORD_MAX_LENGTH) return false
  if (![...password].every((character) => /[A-Za-z0-9]/.test(character) || isSymbol(character))) {
    return false
  }
  return characterClasses(password) >= PASSWORD_CHARACTER_CLASSES
}
