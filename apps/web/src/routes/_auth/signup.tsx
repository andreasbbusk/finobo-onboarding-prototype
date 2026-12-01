import { createFileRoute } from '@tanstack/react-router'
import { z } from 'zod'

import { SignupForm } from '~/features/auth/components/SignupForm'
import { redirectIfAlreadyAuthenticated } from '~/lib/auth/session-guards.functions'
import { sanitizeInternalPath } from '~/lib/request-origin'

const signupSearchSchema = z.object({
  redirect: z.string().optional(),
})

export const Route = createFileRoute('/_auth/signup')({
  head: () => ({
    meta: [{ title: 'Create account — Finobo' }],
  }),
  validateSearch: (search: Record<string, unknown>) => {
    const parsed = signupSearchSchema.safeParse(search)
    return parsed.success ? parsed.data : {}
  },
  beforeLoad: async () => {
    await redirectIfAlreadyAuthenticated()
  },
  component: SignupPage,
})

function SignupPage() {
  const { redirect } = Route.useSearch()
  return <SignupForm redirectTo={sanitizeInternalPath(redirect ?? null)} />
}
