import { ConfirmPhoneChangeRequest, UpdatePhoneRequest } from '@finobo/api-contracts/generated/zod'
import { normalizeDanishPhone } from '@finobo/api-contracts/shared'
import { Button, ToastDescription, useToast } from '@finobo/ui'
import { useForm } from '@tanstack/react-form'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { z } from 'zod'
import { TextField } from '~/components/form/TextField'
import { confirmPhoneChangeAction, updatePhoneAction } from '~/features/auth/auth.actions'
import { AuthMutationError } from '~/features/auth/components/AuthMutationError'
import { AUTH_ERROR, type AuthErrorCode } from '~/features/auth/lib/errors'
import * as m from '~/paraglide/messages.js'
import { personQueryOptions } from '../profile.queries'
import { CodeForm } from './CodeForm'

// Accepts the number as people type it ("20 30 40 50"); the API takes only +45XXXXXXXX.
const phoneSchema = z.object({
  phone: z.string().transform(normalizeDanishPhone).pipe(UpdatePhoneRequest.shape.phone),
})
const phoneCodeSchema = ConfirmPhoneChangeRequest.omit({ flowId: true })

// The backend replaces the open flow before it sends, so these failures leave no code to confirm.
// The rest (rate limit, unchanged number, expired session) are refused before the flow is touched.
const FLOW_LOST = new Set<AuthErrorCode>([
  AUTH_ERROR.SERVICE_UNAVAILABLE,
  AUTH_ERROR.UPDATE_PHONE_FAILED,
])

function PhoneNumberForm({
  currentPhone,
  onFlowChange,
}: {
  currentPhone: string | null
  onFlowChange: (flowId: string | null) => void
}) {
  const phoneMutation = useMutation({
    mutationFn: (data: { phone: string }) => updatePhoneAction(data),
  })

  const form = useForm({
    defaultValues: { phone: currentPhone?.replace(/^\+45/, '') ?? '' },
    validators: { onSubmit: phoneSchema },
    onSubmit: ({ value }) =>
      // The form keeps what was typed; parse again for the transformed number.
      phoneMutation.mutateAsync(phoneSchema.parse(value)).then(
        (result) => {
          if (result.flowId) onFlowChange(result.flowId)
          else if (result.error && FLOW_LOST.has(result.error)) onFlowChange(null)
        },
        // A thrown server fn says nothing about the flow, so assume the worst.
        () => onFlowChange(null),
      ),
  })

  return (
    <form
      onSubmit={(e) => {
        e.preventDefault()
        void form.handleSubmit()
      }}
    >
      <p className="mb-4 text-sm font-medium text-foreground">{m.profile_phone_label()}</p>
      <div className="flex gap-3">
        <form.Field name="phone">
          {(field) => (
            <TextField
              id="account-phone"
              label={m.profile_phone_label()}
              type="tel"
              inputMode="tel"
              autoComplete="tel-national"
              srOnlyLabel
              className="flex-1"
              value={field.state.value}
              onBlur={field.handleBlur}
              onChange={field.handleChange}
              hasError={field.state.meta.errors.length > 0}
              errorMessage={m.profile_phone_invalid()}
            />
          )}
        </form.Field>
        <Button
          type="submit"
          variant="outline"
          pending={phoneMutation.isPending}
          pendingLabel={m.loading()}
        >
          {m.profile_phone_send_code()}
        </Button>
      </div>
      <AuthMutationError
        code={phoneMutation.data?.error}
        failed={phoneMutation.isError}
        className="mt-2"
      />
    </form>
  )
}

export function PhoneForm({ currentPhone }: { currentPhone: string | null }) {
  const [flowId, setFlowId] = useState<string | null>(null)
  const queryClient = useQueryClient()
  const toast = useToast()

  return (
    <>
      <PhoneNumberForm currentPhone={currentPhone} onFlowChange={setFlowId} />
      {flowId && (
        <CodeForm
          key={flowId}
          id="phone-change-code"
          schema={phoneCodeSchema}
          sentText={m.profile_phone_change_code_sent()}
          label={m.profile_phone_change_code_label()}
          errorMessage={m.profile_phone_change_code_error()}
          confirmLabel={m.profile_phone_change_confirm()}
          confirm={(data) => confirmPhoneChangeAction({ ...data, flowId })}
          onConfirmed={() => {
            setFlowId(null)
            void queryClient.invalidateQueries(personQueryOptions())
            toast({
              variant: 'success',
              content: <ToastDescription>{m.profile_phone_changed()}</ToastDescription>,
            })
          }}
        />
      )}
    </>
  )
}
