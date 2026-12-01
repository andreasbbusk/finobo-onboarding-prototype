import { Button } from '@finobo/ui'
import { useForm } from '@tanstack/react-form'
import { useMutation } from '@tanstack/react-query'
import type { z } from 'zod'
import { TextField } from '~/components/form/TextField'
import { AuthMutationError } from '~/features/auth/components/AuthMutationError'
import type { AuthErrorCode } from '~/features/auth/lib/errors'
import * as m from '~/paraglide/messages.js'

/** The second step of a texted or mailed change: the code, sent back with whatever `confirm` adds. */
export function CodeForm({
  id,
  schema,
  sentText,
  label,
  errorMessage,
  confirmLabel,
  confirm,
  onConfirmed,
}: {
  id: string
  schema: z.ZodType<{ code: string }, { code: string }>
  sentText: string
  label: string
  errorMessage: string
  confirmLabel: string
  confirm: (data: { code: string }) => Promise<{ error: AuthErrorCode | null }>
  onConfirmed: () => void
}) {
  const codeMutation = useMutation({ mutationFn: confirm })

  const form = useForm({
    defaultValues: { code: '' },
    validators: { onSubmit: schema },
    onSubmit: ({ value }) =>
      codeMutation.mutateAsync(value).then((result) => {
        if (!result.error) onConfirmed()
      }),
  })

  return (
    <form
      className="mt-3"
      onSubmit={(e) => {
        e.preventDefault()
        void form.handleSubmit()
      }}
    >
      <p className="mb-3 text-sm text-muted-foreground">{sentText}</p>
      <div className="flex gap-3">
        <form.Field name="code">
          {(field) => (
            <TextField
              id={id}
              label={label}
              inputMode="numeric"
              autoComplete="one-time-code"
              srOnlyLabel
              className="flex-1"
              value={field.state.value}
              onBlur={field.handleBlur}
              onChange={field.handleChange}
              hasError={field.state.meta.errors.length > 0}
              errorMessage={errorMessage}
            />
          )}
        </form.Field>
        <Button
          type="submit"
          variant="outline"
          pending={codeMutation.isPending}
          pendingLabel={m.loading()}
        >
          {confirmLabel}
        </Button>
      </div>
      <AuthMutationError
        code={codeMutation.data?.error}
        failed={codeMutation.isError}
        className="mt-2"
      />
    </form>
  )
}
