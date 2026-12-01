import { createServerFn } from '@tanstack/react-start'

import { redirectIfAuthenticated, redirectUnlessSignedOut } from './redirect-if-authenticated'
import { verifySession } from './verify-session'

export const verifyAuthenticatedSession = createServerFn({ method: 'GET' }).handler(async () => {
  return verifySession()
})

export const redirectIfAlreadyAuthenticated = createServerFn({ method: 'GET' }).handler(
  async () => {
    await redirectIfAuthenticated()
  },
)

export const redirectRootVisitor = createServerFn({ method: 'GET' }).handler(async () => {
  await redirectUnlessSignedOut()
})
