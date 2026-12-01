import { clearSessionCookies } from '~/lib/auth/session'

/** This device's sign-out, outside the server fn because Vitest cannot invoke a `createServerFn`. */
export function signOutDevice(): void {
  // Entra's only revoke is account-wide, so a device signs out by deleting its own cookies (D178).
  clearSessionCookies()
}
