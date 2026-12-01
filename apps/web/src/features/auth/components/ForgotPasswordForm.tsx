import { confirmPasswordResetFormSchema } from '@finobo/api-contracts/overlays'
import { Button, Card, CardContent, CardDescription, CardHeader, CardTitle } from '@finobo/ui'
import { useForm } from '@tanstack/react-form'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { useState } from 'react'
import { z } from 'zod'
import { TextField } from '~/components/form/TextField'
import { AnalyticsEvent } from '~/lib/analytics/events'
import { captureEvent, identifyUser } from '~/lib/analytics/posthog-client'
import * as m from '~/paraglide/messages.js'
import { confirmPasswordResetAction, forgotPasswordAction } from '../auth.actions'
import { authQueryOptions } from '../auth.queries'
import { type AuthErrorCode } from '../lib/auth-error-codes'
import { leavesTheCodeStep } from '../lib/reset-step'
import { AuthMutationError } from './AuthMutationError'

const forgotPasswordFormSchema = z.object({ email: z.email() })

export function ForgotPasswordForm() {
  const [awaitingCode, setAwaitingCode] = useState(false)

  // The refusal that sent the customer back here, so leaving the code step still says why.
  const [expiredCode, setExpiredCode] = useState<AuthErrorCode | null>(null)

  const mutation = useMutation({
    mutationFn: (data: { email: string }) => forgotPasswordAction(data),
    onSuccess: (result) => {
      if (result.error) return
      captureEvent(AnalyticsEvent.AUTH_PASSWORD_RESET_REQUESTED)
      // 202 for every address, so moving on claims nothing about the account.
      setExpiredCode(null)
      setAwaitingCode(true)
    },
  })

  const form = useForm({
    defaultValues: { email: '' },
    validators: { onSubmit: forgotPasswordFormSchema },
    onSubmit: ({ value }) => {
      mutation.mutate(value)
    },
  })

  return (
    <Card>
      <CardHeader>
        <CardTitle>
          {awaitingCode
            ? m.auth_forgot_password_code_title()
            : m.auth_forgot_password_start_title()}
        </CardTitle>
        <CardDescription>
          {awaitingCode
            ? m.auth_forgot_password_code_description()
            : m.auth_forgot_password_start_description()}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {awaitingCode ? (
          <ConfirmPasswordResetForm
            onExpired={(code) => {
              setAwaitingCode(false)
              setExpiredCode(code)
            }}
          />
        ) : (
          <form
            className="space-y-4"
            onSubmit={(e) => {
              e.preventDefault()
              void form.handleSubmit()
            }}
          >
            <form.Field name="email">
              {(field) => (
                <TextField
                  id={field.name}
                  label={m.auth_email_label()}
                  type="email"
                  autoComplete="email"
                  value={field.state.value}
                  onBlur={field.handleBlur}
                  onChange={field.handleChange}
                  hasError={field.state.meta.errors.length > 0}
                  errorMessage="Enter a valid email."
                />
              )}
            </form.Field>

            <AuthMutationError
              code={mutation.data?.error ?? expiredCode}
              failed={mutation.isError}
            />

            <Button
              type="submit"
              className="w-full"
              pending={mutation.isPending}
              pendingLabel={m.loading()}
            >
              {m.auth_forgot_password_start_submit()}
            </Button>
          </form>
        )}

        <p className="text-sm text-muted-foreground">
          <Link to="/login" className="text-primary underline">
            {m.auth_to_sign_in()}
          </Link>
        </p>
      </CardContent>
    </Card>
  )
}

/** The second step: the code the identity provider mailed, and the password it unlocks. */
function ConfirmPasswordResetForm({ onExpired }: { onExpired: (code: AuthErrorCode) => void }) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const mutation = useMutation({
    mutationFn: (data: { code: string; password: string; confirm: string }) =>
      confirmPasswordResetAction(data),
    onSuccess: async (result) => {
      if (leavesTheCodeStep(result.error)) {
        onExpired(result.error)
        return
      }
      if (result.error) return
      if (result.user) {
        identifyUser(result.user.id, result.user.email)
      }
      await queryClient.invalidateQueries({ queryKey: authQueryOptions().queryKey })
      await navigate({ to: '/dashboard' })
    },
  })

  const form = useForm({
    defaultValues: { code: '', password: '', confirm: '' },
    validators: { onSubmit: confirmPasswordResetFormSchema },
    onSubmit: ({ value }) => {
      mutation.mutate(value)
    },
  })

  return (
    <form
      className="space-y-4"
      onSubmit={(e) => {
        e.preventDefault()
        void form.handleSubmit()
      }}
    >
      <form.Field name="code">
        {(field) => (
          <TextField
            id={field.name}
            label={m.auth_forgot_password_code_label()}
            autoComplete="one-time-code"
            inputMode="numeric"
            value={field.state.value}
            onBlur={field.handleBlur}
            onChange={field.handleChange}
            hasError={field.state.meta.errors.length > 0}
            errorMessage={m.auth_forgot_password_code_description()}
          />
        )}
      </form.Field>

      <form.Field name="password">
        {(field) => (
          <TextField
            id={field.name}
            label={m.auth_new_password_label()}
            type="password"
            autoComplete="new-password"
            value={field.state.value}
            onBlur={field.handleBlur}
            onChange={field.handleChange}
            hasError={field.state.meta.errors.length > 0}
            errorMessage={m.validation_password_policy()}
          />
        )}
      </form.Field>

      <form.Field name="confirm">
        {(field) => (
          <TextField
            id={field.name}
            label={m.auth_confirm_password_label()}
            type="password"
            autoComplete="new-password"
            value={field.state.value}
            onBlur={field.handleBlur}
            onChange={field.handleChange}
            hasError={field.state.meta.errors.length > 0}
            errorMessage="Passwords do not match."
          />
        )}
      </form.Field>

      <AuthMutationError code={mutation.data?.error} failed={mutation.isError} />

      <Button
        type="submit"
        className="w-full"
        pending={mutation.isPending}
        pendingLabel={m.loading()}
      >
        {m.auth_forgot_password_code_submit()}
      </Button>
    </form>
  )
}
