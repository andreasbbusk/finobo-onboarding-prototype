import { getDashboard } from '@finobo/api-contracts/generated/client'
import { createServerFn } from '@tanstack/react-start'

import { verifySession } from '~/lib/auth/verify-session'

export const getDashboardData = createServerFn({ method: 'GET' }).handler(async () => {
  await verifySession()
  return getDashboard()
})
