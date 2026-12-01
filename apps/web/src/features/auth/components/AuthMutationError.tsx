import { ErrorText } from '@finobo/ui'

import { AUTH_ERROR, type AuthErrorCode, translateAuthError } from '../lib/errors'

/**
 * Renders the translated error for an auth action mutation: the returned code
 * when the action resolved with one, or generic copy when the action threw
 * (`failed`) — a thrown server fn reaches the client redacted, so the code
 * is the only reliable signal.
 */
export function AuthMutationError({
  code,
  failed,
  className,
}: {
  code: AuthErrorCode | null | undefined
  failed: boolean
  className?: string
}) {
  const resolved = code ?? (failed ? AUTH_ERROR.GENERIC : null)
  if (!resolved) return null
  return <ErrorText className={className}>{translateAuthError(resolved)}</ErrorText>
}
