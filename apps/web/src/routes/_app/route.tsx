import { createFileRoute, Outlet } from '@tanstack/react-router'

import { AppShell } from '~/components/layout/AppShell'
import { PostHogUserProvider } from '~/components/providers/PostHogUserProvider'
import { verifyAuthenticatedSession } from '~/lib/auth/session-guards.functions'

export const Route = createFileRoute('/_app')({
  beforeLoad: async () => {
    const { user } = await verifyAuthenticatedSession()
    return { user }
  },
  component: AppLayout,
})

function AppLayout() {
  const { user } = Route.useRouteContext()

  return (
    <PostHogUserProvider userId={user.id} userEmail={user.email}>
      <AppShell email={user.email}>
        <Outlet />
      </AppShell>
    </PostHogUserProvider>
  )
}
