import { createFileRoute } from '@tanstack/react-router'
import { z } from 'zod'

import { LoginForm } from '~/features/auth/components/LoginForm'
import { AUTH_ERROR } from '~/features/auth/lib/auth-error-codes'
import { redirectIfAlreadyAuthenticated } from '~/lib/auth/session-guards.functions'
import { sanitizeInternalPath } from '~/lib/request-origin'

const loginSearchSchema = z.object({
  redirect: z.string().optional(),
  error: z.enum([AUTH_ERROR.RATE_LIMITED, AUTH_ERROR.SERVICE_UNAVAILABLE]).optional(),
})

export const Route = createFileRoute('/_auth/login')({
  head: () => ({
    meta: [{ title: 'Sign in — Finobo' }],
  }),
  validateSearch: (search: Record<string, unknown>) => {
    const parsed = loginSearchSchema.safeParse(search)
    return parsed.success ? parsed.data : {}
  },
  beforeLoad: async () => {
    await redirectIfAlreadyAuthenticated()
  },
  component: LoginPage,
})

function LoginPage() {
  const { error, redirect } = Route.useSearch()
  return <LoginForm redirectTo={sanitizeInternalPath(redirect ?? null)} initialError={error} />
}
