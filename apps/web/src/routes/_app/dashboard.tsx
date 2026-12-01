import { createFileRoute } from '@tanstack/react-router'

import { Dashboard } from '~/features/dashboard/components/Dashboard'
import { dashboardQueryOptions } from '~/features/dashboard/dashboard.queries'

export const Route = createFileRoute('/_app/dashboard')({
  head: () => ({
    meta: [{ title: 'Dashboard — Finobo' }],
  }),
  loader: ({ context }) => context.queryClient.ensureQueryData(dashboardQueryOptions()),
  component: Dashboard,
})
