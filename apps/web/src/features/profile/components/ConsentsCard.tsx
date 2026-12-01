import type { ConsentType } from '@finobo/api-contracts/generated/client'
import {
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
  Checkbox,
  Label,
  ToastDescription,
  useToast,
} from '@finobo/ui'
import { useMutation, useQueryClient, useSuspenseQuery } from '@tanstack/react-query'
import * as m from '~/paraglide/messages.js'
import { PROFILE_ERROR, type ProfileErrorCode, translateProfileError } from '../lib/errors'
import { updateConsentAction } from '../profile.actions'
import { consentsQueryOptions } from '../profile.queries'

const CONSENT_TYPES = [
  'marketing_information',
  'customer_service_communication',
  'one_to_one',
] as const satisfies readonly ConsentType[]

/** Human-readable copy per consent type, in the contract's display order. */
const CONSENT_COPY: Record<ConsentType, { label: string; description: string }> = {
  marketing_information: {
    label: 'Marketing information',
    description: 'Receive news, offers, and product updates from Finobo.',
  },
  customer_service_communication: {
    label: 'Customer service communication',
    description: 'Let us contact you about your account and support requests.',
  },
  one_to_one: {
    label: 'One-to-one communication',
    description: 'Allow a Finobo advisor to reach out to you personally.',
  },
}

export function ConsentsCard() {
  const queryClient = useQueryClient()
  const toast = useToast()
  const { data } = useSuspenseQuery(consentsQueryOptions())

  const mutation = useMutation({
    mutationFn: ({ consentType, granted }: { consentType: ConsentType; granted: boolean }) =>
      updateConsentAction(consentType, { granted }),
    onSuccess: (result) => {
      if (result.error !== null) {
        showError(result.error)
        return
      }
      toast({
        variant: 'success',
        content: <ToastDescription>{m.profile_consent_saved()}</ToastDescription>,
      })
      const updated = result.data
      queryClient.setQueryData(consentsQueryOptions().queryKey, (prev) =>
        prev
          ? {
              consents: prev.consents.map((consent) =>
                consent.consent_type === updated.consent_type ? updated : consent,
              ),
            }
          : prev,
      )
    },
    onError: () => showError(PROFILE_ERROR.GENERIC),
  })

  function showError(code: ProfileErrorCode) {
    toast({
      variant: 'destructive',
      content: <ToastDescription>{translateProfileError(code)}</ToastDescription>,
    })
  }

  const grantedByType = new Map(
    data.consents.map((consent) => [consent.consent_type, consent.granted]),
  )

  return (
    <Card>
      <CardHeader>
        <CardTitle>Communication preferences</CardTitle>
        <CardDescription>Choose how you want to hear from us.</CardDescription>
      </CardHeader>
      <CardContent className="space-y-5">
        {CONSENT_TYPES.map((consentType) => {
          const copy = CONSENT_COPY[consentType]
          return (
            <div key={consentType} className="flex items-start gap-3">
              <Checkbox
                id={consentType}
                checked={grantedByType.get(consentType) ?? false}
                disabled={mutation.isPending}
                onCheckedChange={(checked) =>
                  mutation.mutate({ consentType, granted: checked === true })
                }
              />
              <div className="space-y-1">
                <Label htmlFor={consentType} className="cursor-pointer leading-tight">
                  {copy.label}
                </Label>
                <p className="text-xs text-muted-foreground">{copy.description}</p>
              </div>
            </div>
          )
        })}
      </CardContent>
    </Card>
  )
}
