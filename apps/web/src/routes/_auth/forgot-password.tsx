import { createFileRoute } from '@tanstack/react-router'

import { ForgotPasswordForm } from '~/features/auth/components/ForgotPasswordForm'
import { redirectIfAlreadyAuthenticated } from '~/lib/auth/session-guards.functions'

export const Route = createFileRoute('/_auth/forgot-password')({
  head: () => ({
    meta: [{ title: 'Reset password — Finobo' }],
  }),
  beforeLoad: async () => {
    await redirectIfAlreadyAuthenticated()
  },
  component: ForgotPasswordPage,
})

function ForgotPasswordPage() {
  return <ForgotPasswordForm />
}
