import { createFileRoute, Outlet } from '@tanstack/react-router'

import { BrandLogo } from '~/components/BrandLogo'

export const Route = createFileRoute('/_auth')({
  component: AuthLayout,
})

function AuthLayout() {
  return (
    <main className="grid min-h-svh place-items-center bg-muted px-4 py-12">
      <div className="w-full max-w-md">
        <div className="mb-8 flex justify-center">
          <BrandLogo variant="lockup" className="h-9 w-auto" />
        </div>
        <Outlet />
      </div>
    </main>
  )
}
