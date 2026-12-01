import type { UpdatePersonRequest as PersonUpdate } from '@finobo/api-contracts/generated/client'
import { UpdatePersonRequest } from '@finobo/api-contracts/generated/zod'
import {
  Button,
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
  Skeleton,
  ToastDescription,
  useToast,
} from '@finobo/ui'
import { useForm } from '@tanstack/react-form'
import { useMutation, useQueryClient, useSuspenseQuery } from '@tanstack/react-query'
import { TextField } from '~/components/form/TextField'
import * as m from '~/paraglide/messages.js'
import { PROFILE_ERROR, type ProfileErrorCode, translateProfileError } from '../lib/errors'
import { updatePersonAction } from '../profile.actions'
import { personQueryOptions } from '../profile.queries'
import { AccountCard } from './AccountCard'
import { ConsentsCard } from './ConsentsCard'

const personFormSchema = UpdatePersonRequest.required({
  first_name: true,
  last_name: true,
  address: true,
  zip_code: true,
  city: true,
})

export function ProfileFormSkeleton() {
  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <div className="space-y-2">
        <Skeleton className="h-8 w-1/3" />
        <Skeleton className="h-4 w-1/2" />
      </div>
      {/* Fixed heights stand in for the form sections, which have no size until they load. */}
      <Skeleton className="h-12 w-full" />
      <Skeleton className="h-80 w-full" />
      <Skeleton className="h-64 w-full" />
      <Skeleton className="h-40 w-full" />
    </div>
  )
}

export function ProfileForm({ email }: { email: string | null }) {
  const queryClient = useQueryClient()
  const toast = useToast()
  const { data: person } = useSuspenseQuery(personQueryOptions())

  const mutation = useMutation({
    mutationFn: (data: PersonUpdate) => updatePersonAction(data),
    onSuccess: (result) => {
      if (result.error !== null) {
        showError(result.error)
        return
      }
      queryClient.setQueryData(personQueryOptions().queryKey, result.data)
      toast({
        variant: 'success',
        content: <ToastDescription>{m.profile_saved()}</ToastDescription>,
      })
    },
    onError: () => showError(PROFILE_ERROR.GENERIC),
  })

  function showError(code: ProfileErrorCode) {
    toast({
      variant: 'destructive',
      content: <ToastDescription>{translateProfileError(code)}</ToastDescription>,
    })
  }

  const form = useForm({
    defaultValues: {
      first_name: person.first_name ?? '',
      last_name: person.last_name ?? '',
      address: person.address,
      zip_code: person.zip_code,
      city: person.city,
    } satisfies PersonUpdate,
    validators: { onSubmit: personFormSchema },
    onSubmit: ({ value }) => {
      mutation.mutate(value)
    },
  })

  return (
    <div className="mx-auto max-w-2xl space-y-6">
      <header>
        <h1 className="text-2xl font-bold">Profile</h1>
        <p className="text-muted-foreground">Manage your personal details and account settings.</p>
      </header>

      <Card>
        <CardHeader>
          <CardTitle>Personal information</CardTitle>
          <CardDescription>Your name and address.</CardDescription>
        </CardHeader>
        <CardContent>
          <form
            className="space-y-5"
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
                    errorMessage="This field is too long."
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
                    errorMessage="This field is too long."
                  />
                )}
              </form.Field>
            </div>

            <form.Field name="address">
              {(field) => (
                <TextField
                  id={field.name}
                  label="Address"
                  autoComplete="street-address"
                  value={field.state.value ?? ''}
                  onBlur={field.handleBlur}
                  onChange={field.handleChange}
                />
              )}
            </form.Field>

            <div className="grid grid-cols-2 gap-4">
              <form.Field name="zip_code">
                {(field) => (
                  <TextField
                    id={field.name}
                    label="Zip code"
                    autoComplete="postal-code"
                    value={field.state.value === null ? '' : String(field.state.value)}
                    onBlur={field.handleBlur}
                    onChange={(value) => {
                      const digits = value.replace(/\D/g, '')
                      field.handleChange(digits === '' ? null : Number(digits))
                    }}
                    hasError={field.state.meta.errors.length > 0}
                    errorMessage="Enter a 4-digit postal code."
                  />
                )}
              </form.Field>

              <form.Field name="city">
                {(field) => (
                  <TextField
                    id={field.name}
                    label="City"
                    autoComplete="address-level2"
                    value={field.state.value ?? ''}
                    onBlur={field.handleBlur}
                    onChange={field.handleChange}
                  />
                )}
              </form.Field>
            </div>

            <Button type="submit" pending={mutation.isPending} pendingLabel={m.loading()}>
              Save changes
            </Button>
          </form>
        </CardContent>
      </Card>

      <AccountCard currentEmail={email} currentPhone={person.phone} />

      <ConsentsCard />
    </div>
  )
}
