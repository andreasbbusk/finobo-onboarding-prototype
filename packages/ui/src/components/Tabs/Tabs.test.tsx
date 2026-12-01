import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { Tabs, TabsContent, TabsList, TabsTrigger } from './Tabs'

function TabsFixture() {
  return (
    <Tabs defaultValue="account">
      <TabsList>
        <TabsTrigger value="account">Account</TabsTrigger>
        <TabsTrigger value="password">Password</TabsTrigger>
        <TabsTrigger value="notifications">Notifications</TabsTrigger>
      </TabsList>
      <TabsContent value="account">Account settings</TabsContent>
      <TabsContent value="password">Change your password</TabsContent>
      <TabsContent value="notifications">Notification preferences</TabsContent>
    </Tabs>
  )
}

describe('Tabs', () => {
  it('renders all tab triggers', () => {
    render(<TabsFixture />)
    expect(screen.getByRole('tab', { name: 'Account' })).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Password' })).toBeInTheDocument()
    expect(screen.getByRole('tab', { name: 'Notifications' })).toBeInTheDocument()
  })

  it('shows default tab panel', () => {
    render(<TabsFixture />)
    const panel = screen.getByRole('tabpanel')
    expect(panel).toHaveTextContent('Account settings')
  })

  it('hides non-default panels initially', () => {
    render(<TabsFixture />)
    // Inactive panels are not shown (Base UI unmounts them unless keepMounted)
    expect(screen.getByRole('tabpanel')).not.toHaveTextContent('Change your password')
  })

  it('switches panel on tab click', async () => {
    const user = userEvent.setup()
    render(<TabsFixture />)
    await user.click(screen.getByRole('tab', { name: 'Password' }))
    expect(screen.getByRole('tabpanel')).toHaveTextContent('Change your password')
  })

  it('default tab has aria-selected=true', () => {
    render(<TabsFixture />)
    expect(screen.getByRole('tab', { name: 'Account' })).toHaveAttribute('aria-selected', 'true')
  })

  it('uses ink for the selected tab', () => {
    render(<TabsFixture />)
    expect(screen.getByRole('tab', { name: 'Account' }).className).toContain('bg-secondary')
  })

  it('uses the same radius on every tab', () => {
    render(<TabsFixture />)
    expect(screen.getByRole('tab', { name: 'Account' }).className).toContain('rounded-xl')
    expect(screen.getByRole('tab', { name: 'Password' }).className).toContain('rounded-xl')
    expect(screen.getByRole('tab', { name: 'Password' }).className).not.toContain(
      'first:rounded-l-xl',
    )
  })

  it('underlines the selected tab instead of filling it', () => {
    render(
      <Tabs defaultValue="a">
        <TabsList variant="underline">
          <TabsTrigger value="a">A</TabsTrigger>
          <TabsTrigger value="b">B</TabsTrigger>
        </TabsList>
      </Tabs>,
    )
    const trigger = screen.getByRole('tab', { name: 'A' })
    expect(trigger.className).not.toContain('bg-secondary')
    expect(trigger.querySelector('span[aria-hidden]')).not.toBeNull()
    expect(screen.getByRole('tab', { name: 'B' }).querySelector('span[aria-hidden]')).toBeNull()
  })

  it('moves the underline to the tab that is clicked', async () => {
    const user = userEvent.setup()
    render(
      <Tabs defaultValue="a">
        <TabsList variant="underline">
          <TabsTrigger value="a">A</TabsTrigger>
          <TabsTrigger value="b">B</TabsTrigger>
        </TabsList>
      </Tabs>,
    )
    await user.click(screen.getByRole('tab', { name: 'B' }))
    expect(screen.getByRole('tab', { name: 'B' }).querySelector('span[aria-hidden]')).not.toBeNull()
    expect(screen.getByRole('tab', { name: 'A' }).querySelector('span[aria-hidden]')).toBeNull()
  })

  it('non-active tabs have aria-selected=false', () => {
    render(<TabsFixture />)
    expect(screen.getByRole('tab', { name: 'Password' })).toHaveAttribute('aria-selected', 'false')
  })

  it('updates aria-selected when a tab is clicked', async () => {
    const user = userEvent.setup()
    render(<TabsFixture />)
    await user.click(screen.getByRole('tab', { name: 'Notifications' }))
    expect(screen.getByRole('tab', { name: 'Notifications' })).toHaveAttribute(
      'aria-selected',
      'true',
    )
    expect(screen.getByRole('tab', { name: 'Account' })).toHaveAttribute('aria-selected', 'false')
  })
})
