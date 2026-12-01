const REFRESH_SKEW_SECONDS = 60

/** Decode a JWT's `exp` (seconds) without verifying — used only to time refresh. */
export function getJwtExp(token: string): number | null {
  const payload = token.split('.')[1]
  if (!payload) return null
  try {
    const json = JSON.parse(atob(payload.replace(/-/g, '+').replace(/_/g, '/'))) as {
      exp?: unknown
    }
    return typeof json.exp === 'number' ? json.exp : null
  } catch {
    return null
  }
}

export function isExpiringSoon(token: string, skewSeconds = REFRESH_SKEW_SECONDS): boolean {
  const exp = getJwtExp(token)
  if (exp === null) return true
  return exp - Math.floor(Date.now() / 1000) < skewSeconds
}
