import { LoginRequest as credentialsSchema } from '@finobo/api-contracts/generated/zod'
import { Button, Card, CardContent, CardDescription, CardHeader, CardTitle } from '@finobo/ui'
import { useForm } from '@tanstack/react-form'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { TextField } from '~/components/form/TextField'
import { identifyUser } from '~/lib/analytics/posthog-client'
import * as m from '~/paraglide/messages.js'
import { signInWithPasswordAction } from '../auth.actions'
import { authQueryOptions } from '../auth.queries'
import type { AuthErrorCode } from '../lib/errors'
import { AuthMutationError } from './AuthMutationError'

interface LoginFormProps {
  redirectTo?: string
  initialError?: AuthErrorCode
}

export function LoginForm({ redirectTo = '/dashboard', initialError }: LoginFormProps) {
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const passwordMutation = useMutation({
    mutationFn: (data: { email: string; password: string }) => signInWithPasswordAction(data),
    onSuccess: async (result) => {
      if (result.error) return
      if (result.user) {
        identifyUser(result.user.id, result.user.email)
      }
      // auth_logged_in is emitted by apps/api — do not duplicate here.
      await queryClient.invalidateQueries({ queryKey: authQueryOptions().queryKey })
      await navigate({ href: redirectTo })
    },
  })

  const form = useForm({
    defaultValues: { email: '', password: '' },
    validators: { onSubmit: credentialsSchema },
    onSubmit: ({ value }) => {
      passwordMutation.mutate(value)
    },
  })

  return (
    <Card>
      <CardHeader>
        <CardTitle>Sign in</CardTitle>
        <CardDescription>Welcome back. Sign in to continue.</CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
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
                label="Email"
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

          <form.Field name="password">
            {(field) => (
              <TextField
                id={field.name}
                label="Password"
                type="password"
                autoComplete="current-password"
                value={field.state.value}
                onBlur={field.handleBlur}
                onChange={field.handleChange}
                hasError={field.state.meta.errors.length > 0}
                errorMessage="Password must be at least 8 characters."
                labelAdornment={
                  <Link to="/forgot-password" className="text-sm text-primary underline">
                    Forgot password?
                  </Link>
                }
              />
            )}
          </form.Field>

          <AuthMutationError
            code={passwordMutation.data?.error ?? initialError}
            failed={passwordMutation.isError}
          />

          <Button
            type="submit"
            className="w-full"
            pending={passwordMutation.isPending}
            pendingLabel={m.loading()}
          >
            Sign in
          </Button>
        </form>

        <p className="text-sm text-muted-foreground">
          {"Don't have an account yet?"}{' '}
          <Link
            to="/signup"
            search={redirectTo === '/dashboard' ? undefined : { redirect: redirectTo }}
            className="text-primary underline"
          >
            Create account
          </Link>
        </p>
      </CardContent>
    </Card>
  )
}
