import {
  Avatar,
  AvatarFallback,
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
  IconButton,
} from '@finobo/ui'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from '@tanstack/react-router'
import { signOutAction } from '~/features/auth/auth.actions'
import { AnalyticsEvent } from '~/lib/analytics/events'
import { captureEvent, resetAnalytics } from '~/lib/analytics/posthog-client'
import * as m from '~/paraglide/messages.js'

export function UserMenu({ email }: { email: string | null }) {
  const queryClient = useQueryClient()
  const navigate = useNavigate()

  const signOutMutation = useMutation({
    mutationFn: () => signOutAction(),
    onMutate: async () => {
      queryClient.clear()
    },
    onSuccess: () => {
      captureEvent(AnalyticsEvent.AUTH_LOGGED_OUT)
      resetAnalytics()
      void navigate({ to: '/login' })
    },
  })

  const initial = (email ?? '?').charAt(0).toUpperCase()

  return (
    <DropdownMenu>
      <DropdownMenuTrigger render={<IconButton aria-label={m.nav_account()} />}>
        <Avatar>
          <AvatarFallback className="ph-no-capture">{initial}</AvatarFallback>
        </Avatar>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="w-56">
        <DropdownMenuLabel className="ph-no-capture truncate">{email}</DropdownMenuLabel>
        <DropdownMenuSeparator />
        <DropdownMenuItem render={<Link to="/profile" />}>{m.nav_profile()}</DropdownMenuItem>
        <DropdownMenuItem onClick={() => signOutMutation.mutate()}>
          {m.nav_sign_out()}
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  )
}
