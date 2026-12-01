import { useEffect } from 'react'

import { identifyUser } from '~/lib/analytics/posthog-client'

export function PostHogUserProvider({
  userId,
  userEmail,
  children,
}: {
  userId: string
  userEmail: string | null
  children: React.ReactNode
}) {
  useEffect(() => {
    identifyUser(userId, userEmail)
  }, [userId, userEmail])

  return <>{children}</>
}
