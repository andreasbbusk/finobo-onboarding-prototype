import { updatePasswordRequestSchema as passwordUpdateSchema } from '@finobo/api-contracts/overlays'
import { Button, ToastDescription, useToast } from '@finobo/ui'
import { useForm } from '@tanstack/react-form'
import { useMutation } from '@tanstack/react-query'
import { TextField } from '~/components/form/TextField'
import { updatePasswordAction } from '~/features/auth/auth.actions'
import { AuthMutationError } from '~/features/auth/components/AuthMutationError'
import * as m from '~/paraglide/messages.js'

export function PasswordForm() {
  const toast = useToast()
  const passwordMutation = useMutation({
    mutationFn: (data: { password: string; confirm: string }) => updatePasswordAction(data),
  })

  const form = useForm({
    defaultValues: { password: '', confirm: '' },
    validators: { onSubmit: passwordUpdateSchema },
    onSubmit: ({ value }) => {
      passwordMutation.mutate(value, {
        onSuccess: (result) => {
          if (result.error) return
          form.reset()
          toast({
            variant: 'success',
            content: <ToastDescription>{m.profile_password_updated()}</ToastDescription>,
          })
        },
      })
    },
  })

  return (
    <form
      onSubmit={(e) => {
        e.preventDefault()
        void form.handleSubmit()
      }}
    >
      <p className="mb-4 text-sm font-medium text-foreground">Password</p>
      <div className="space-y-3">
        <form.Field name="password">
          {(field) => (
            <TextField
              id="new-password"
              label="New password"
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
              id="confirm-password"
              label="Confirm new password"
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

        <Button
          type="submit"
          variant="outline"
          pending={passwordMutation.isPending}
          pendingLabel={m.loading()}
        >
          Change password
        </Button>

        <AuthMutationError code={passwordMutation.data?.error} failed={passwordMutation.isError} />
      </div>
    </form>
  )
}
