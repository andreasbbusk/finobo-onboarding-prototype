import { Link, linkOptions } from '@tanstack/react-router'
import { Home } from 'lucide-react'
import type { ReactNode } from 'react'
import { BrandLogo } from '~/components/BrandLogo'
import * as m from '~/paraglide/messages.js'
import { PageTransition } from './PageTransition'
import {
  Sidebar,
  SidebarInset,
  SidebarMenu,
  SidebarMenuItem,
  SidebarMenuLink,
  SidebarProvider,
  SidebarTrigger,
} from './Sidebar'
import { UserMenu } from './UserMenu'

const NAV_ITEMS = linkOptions([{ to: '/dashboard', icon: Home, label: m.nav_dashboard }])

export function AppShell({ email, children }: { email: string | null; children: ReactNode }) {
  return (
    <SidebarProvider>
      <AppSidebar />
      <SidebarInset header={<AppBar email={email} />}>
        <div className="flex flex-1 flex-col px-4 pb-6 md:px-14 md:pt-6 md:pb-12">
          <PageTransition>{children}</PageTransition>
        </div>
      </SidebarInset>
    </SidebarProvider>
  )
}

function AppSidebar() {
  return (
    <Sidebar>
      <Link to="/dashboard" className="inline-flex px-3">
        <BrandLogo variant="lockup" alt="Finobo" className="h-7 w-auto" />
      </Link>
      <SidebarMenu>
        {NAV_ITEMS.map(({ icon: Icon, label, ...link }) => (
          <SidebarMenuItem key={link.to}>
            <SidebarMenuLink {...link}>
              <Icon />
              <span>{label()}</span>
            </SidebarMenuLink>
          </SidebarMenuItem>
        ))}
      </SidebarMenu>
    </Sidebar>
  )
}

function AppBar({ email }: { email: string | null }) {
  return (
    <>
      <SidebarTrigger />
      <div className="ms-auto flex items-center gap-1">
        <UserMenu email={email} />
      </div>
    </>
  )
}
