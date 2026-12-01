import { Card, CardContent, CardHeader, CardTitle } from '@finobo/ui'
import { createFileRoute } from '@tanstack/react-router'
import { z } from 'zod'

import { AcceptInviteCard } from '~/features/household/components/AcceptInviteCard'
import { routeInviteVisitor } from '~/features/household/household-invite.functions'
import * as m from '~/paraglide/messages.js'

const householdInviteSearchSchema = z.object({
  token: z.string().optional(),
})

export const Route = createFileRoute('/household/invite')({
  head: () => ({
    meta: [{ title: m.household_invite_page_title() }],
  }),
  validateSearch: (search: Record<string, unknown>) => {
    const parsed = householdInviteSearchSchema.safeParse(search)
    return parsed.success ? parsed.data : {}
  },
  beforeLoad: async ({ search }) => {
    const token = search.token
    if (!token) return { inviteLookupFailed: true as const }

    const result = await routeInviteVisitor({ data: { token } })
    return { inviteLookupFailed: !result.ok }
  },
  component: HouseholdInvitePage,
})

function HouseholdInvitePage() {
  const { token } = Route.useSearch()
  const { inviteLookupFailed } = Route.useRouteContext()

  return (
    <main className="grid min-h-svh place-items-center bg-muted px-4 py-12">
      <div className="w-full max-w-md">
        {token && !inviteLookupFailed ? (
          <AcceptInviteCard token={token} />
        ) : (
          <Card>
            <CardHeader>
              <CardTitle>{m.household_invite_heading()}</CardTitle>
            </CardHeader>
            <CardContent>
              <p className="text-sm text-muted-foreground">{m.household_invite_error_generic()}</p>
            </CardContent>
          </Card>
        )}
      </div>
    </main>
  )
}
