import {
  Button,
  Card,
  CardContent,
  CardDescription,
  CardHeader,
  CardTitle,
  ErrorText,
} from '@finobo/ui'
import { useMutation } from '@tanstack/react-query'
import { useServerFn } from '@tanstack/react-start'

import { acceptInvite } from '../household-invite.functions'
import { HOUSEHOLD_INVITE_ERROR, translateHouseholdInviteError } from '../lib/errors'
import * as m from '~/paraglide/messages.js'

interface AcceptInviteCardProps {
  token: string
}

export function AcceptInviteCard({ token }: AcceptInviteCardProps) {
  const acceptInviteFn = useServerFn(acceptInvite)
  const mutation = useMutation({
    mutationFn: () => acceptInviteFn({ data: { token } }),
  })

  const accepted = mutation.isSuccess && mutation.data.error === null
  const errorCode = mutation.isError ? HOUSEHOLD_INVITE_ERROR.GENERIC : mutation.data?.error

  return (
    <Card>
      <CardHeader>
        <CardTitle>{m.household_invite_heading()}</CardTitle>
        <CardDescription>{m.household_invite_description()}</CardDescription>
      </CardHeader>
      <CardContent className="space-y-4">
        {accepted ? (
          <p className="text-sm text-muted-foreground">{m.household_invite_accepted()}</p>
        ) : (
          <Button
            onClick={() => mutation.mutate()}
            pending={mutation.isPending}
            pendingLabel={m.loading()}
            className="w-full"
          >
            {m.household_invite_accept_button()}
          </Button>
        )}

        {errorCode ? <ErrorText>{translateHouseholdInviteError(errorCode)}</ErrorText> : null}
      </CardContent>
    </Card>
  )
}
