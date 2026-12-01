import { SignUpRequest as credentialsSchema } from '@finobo/api-contracts/generated/zod'
import { confirmSignUpFormSchema } from '@finobo/api-contracts/overlays'
import { Button, Card, CardContent, CardDescription, CardHeader, CardTitle } from '@finobo/ui'
import { useForm } from '@tanstack/react-form'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { useState } from 'react'
import { TextField } from '~/components/form/TextField'
import { identifyUser } from '~/lib/analytics/posthog-client'
import * as m from '~/paraglide/messages.js'
import { confirmSignUpAction, signUpAction, verifyEmailAction } from '../auth.actions'
import { authQueryOptions } from '../auth.queries'
import { type AuthErrorCode } from '../lib/auth-error-codes'
import { leavesTheCodeStep } from '../lib/signup-step'
import { AuthMutationError } from './AuthMutationError'

export function SignupForm({ redirectTo = '/dashboard' }: { redirectTo?: string }) {
  const [awaitingCode, setAwaitingCode] = useState(false)

  // The refusal that sent the customer back here, so leaving the code step still says why.
  const [expiredCode, setExpiredCode] = useState<AuthErrorCode | null>(null)

  const signUpMutation = useMutation({
    mutationFn: (data: { email: string; first_name: string; last_name: string }) =>
      signUpAction(data),
    onSuccess: (result) => {
      if (result.error) return
      setExpiredCode(null)
      setAwaitingCode(true)
    },
  })

  const form = useForm({
    defaultValues: { email: '', first_name: '', last_name: '' },
    validators: { onSubmit: credentialsSchema },
    onSubmit: ({ value }) => {
      signUpMutation.mutate(value)
    },
  })

  return (
    <Card>
      <CardHeader>
        <CardTitle>{awaitingCode ? m.auth_signup_code_title() : m.auth_sign_up_title()}</CardTitle>
        <CardDescription>
          {awaitingCode ? m.auth_signup_code_description() : m.auth_sign_up_subtitle()}
        </CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {awaitingCode ? (
          <ConfirmSignupForm
            redirectTo={redirectTo}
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
            <div className="grid grid-cols-2 gap-4">
              <form.Field name="first_name">
                {(field) => (
                  <TextField
                    id={field.name}
                    label="First name"
                    autoComplete="given-name"
                    value={field.state.value}
                    onBlur={field.handleBlur}
                    onChange={field.handleChange}
                    hasError={field.state.meta.errors.length > 0}
                    errorMessage="Enter your first name."
                  />
                )}
              </form.Field>

              <form.Field name="last_name">
                {(field) => (
                  <TextField
                    id={field.name}
                    label="Last name"
                    autoComplete="family-name"
                    value={field.state.value}
                    onBlur={field.handleBlur}
                    onChange={field.handleChange}
                    hasError={field.state.meta.errors.length > 0}
                    errorMessage="Enter your last name."
                  />
                )}
              </form.Field>
            </div>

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
              code={signUpMutation.data?.error ?? expiredCode}
              failed={signUpMutation.isError}
            />

            <Button
              type="submit"
              className="w-full"
              pending={signUpMutation.isPending}
              pendingLabel={m.loading()}
            >
              {m.auth_sign_up_button()}
            </Button>
          </form>
        )}

        <p className="text-sm text-muted-foreground">
          {m.auth_has_account()}{' '}
          <Link to="/login" className="text-primary underline">
            {m.auth_to_sign_in()}
          </Link>
        </p>
      </CardContent>
    </Card>
  )
}

/** The second step: the code the identity provider mailed, and a way to ask for another. */
function ConfirmSignupForm({
  redirectTo,
  onExpired,
}: {
  redirectTo: string
  onExpired: (code: AuthErrorCode) => void
}) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const confirmMutation = useMutation({
    mutationFn: (data: { code: string }) => confirmSignUpAction(data),
    onSuccess: async (result) => {
      if (leavesTheCodeStep(result.error)) {
        onExpired(result.error)
        return
      }
      if (result.error) return
      if (result.user) {
        identifyUser(result.user.id, result.user.email)
      }
      // auth_signed_up is emitted by apps/api — do not duplicate here.
      await queryClient.invalidateQueries({ queryKey: authQueryOptions().queryKey })
      await navigate({ href: redirectTo })
    },
  })

  const resendMutation = useMutation({
    mutationFn: () => verifyEmailAction(),
    onSuccess: (result) => {
      if (leavesTheCodeStep(result.error)) onExpired(result.error)
    },
  })

  const form = useForm({
    defaultValues: { code: '' },
    validators: { onSubmit: confirmSignUpFormSchema },
    onSubmit: ({ value }) => {
      confirmMutation.mutate(value)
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
            label={m.auth_signup_code_label()}
            autoComplete="one-time-code"
            inputMode="numeric"
            value={field.state.value}
            onBlur={field.handleBlur}
            onChange={field.handleChange}
            hasError={field.state.meta.errors.length > 0}
            errorMessage={m.auth_signup_code_description()}
          />
        )}
      </form.Field>

      {resendMutation.data?.error === null && (
        <p className="text-primary text-sm" role="status">
          {m.auth_signup_code_resent()}
        </p>
      )}
      <AuthMutationError
        code={confirmMutation.data?.error ?? resendMutation.data?.error}
        failed={confirmMutation.isError || resendMutation.isError}
      />

      <Button
        type="submit"
        className="w-full"
        pending={confirmMutation.isPending}
        pendingLabel={m.loading()}
      >
        {m.auth_signup_code_submit()}
      </Button>
      <Button
        type="button"
        variant="outline"
        className="w-full"
        pending={resendMutation.isPending}
        pendingLabel={m.loading()}
        onClick={() => resendMutation.mutate()}
      >
        {m.auth_signup_code_resend()}
      </Button>
    </form>
  )
}
