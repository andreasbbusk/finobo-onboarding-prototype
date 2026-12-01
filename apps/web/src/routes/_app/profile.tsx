import { createFileRoute } from '@tanstack/react-router'
import { Suspense } from 'react'

import { ProfileForm, ProfileFormSkeleton } from '~/features/profile/components/ProfileForm'
import { consentsQueryOptions, personQueryOptions } from '~/features/profile/profile.queries'

export const Route = createFileRoute('/_app/profile')({
  head: () => ({
    meta: [{ title: 'Profile — Finobo' }],
  }),
  loader: ({ context }) =>
    Promise.all([
      context.queryClient.ensureQueryData(personQueryOptions()),
      context.queryClient.ensureQueryData(consentsQueryOptions()),
    ]),
  component: ProfilePage,
})

function ProfilePage() {
  const { user } = Route.useRouteContext()

  return (
    <Suspense fallback={<ProfileFormSkeleton />}>
      <ProfileForm email={user.email} />
    </Suspense>
  )
}
