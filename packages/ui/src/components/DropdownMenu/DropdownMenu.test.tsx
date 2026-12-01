import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuShortcut,
  DropdownMenuTrigger,
} from './DropdownMenu'

function DropdownFixture({ onSelect }: { onSelect?: () => void }) {
  return (
    <DropdownMenu>
      <DropdownMenuTrigger>Open menu</DropdownMenuTrigger>
      <DropdownMenuContent>
        <DropdownMenuLabel>Account</DropdownMenuLabel>
        <DropdownMenuSeparator />
        <DropdownMenuItem onClick={onSelect}>Profile</DropdownMenuItem>
        <DropdownMenuItem>Settings</DropdownMenuItem>
        <DropdownMenuItem destructive>Log out</DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  )
}

describe('DropdownMenu', () => {
  it('renders trigger button', () => {
    render(<DropdownFixture />)
    expect(screen.getByText('Open menu')).toBeInTheDocument()
  })

  it('does not show menu items initially', () => {
    render(<DropdownFixture />)
    expect(screen.queryByText('Profile')).not.toBeInTheDocument()
  })

  it('opens menu on trigger click', async () => {
    const user = userEvent.setup()
    render(<DropdownFixture />)
    await user.click(screen.getByText('Open menu'))
    await waitFor(() => expect(screen.getByText('Profile')).toBeInTheDocument())
    expect(screen.getByText('Settings')).toBeInTheDocument()
    expect(screen.getByText('Log out')).toBeInTheDocument()
  })

  it('renders label in menu', async () => {
    const user = userEvent.setup()
    render(<DropdownFixture />)
    await user.click(screen.getByText('Open menu'))
    await waitFor(() => expect(screen.getByText('Account')).toBeInTheDocument())
  })

  it('calls onClick when menu item is clicked', async () => {
    const user = userEvent.setup()
    const onSelect = vi.fn()
    render(<DropdownFixture onSelect={onSelect} />)
    await user.click(screen.getByText('Open menu'))
    await waitFor(() => expect(screen.getByText('Profile')).toBeInTheDocument())
    await user.click(screen.getByText('Profile'))
    expect(onSelect).toHaveBeenCalledOnce()
  })

  it('applies destructive style to destructive item', async () => {
    const user = userEvent.setup()
    render(<DropdownFixture />)
    await user.click(screen.getByText('Open menu'))
    await waitFor(() => expect(screen.getByText('Log out').className).toContain('text-destructive'))
  })

  it('squares inner corners on first and last items', async () => {
    const user = userEvent.setup()
    render(
      <DropdownMenu>
        <DropdownMenuTrigger>Open</DropdownMenuTrigger>
        <DropdownMenuContent>
          <DropdownMenuItem>View details</DropdownMenuItem>
          <DropdownMenuItem>Edit</DropdownMenuItem>
          <DropdownMenuItem>Duplicate</DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>,
    )
    await user.click(screen.getByText('Open'))
    await waitFor(() => expect(screen.getByRole('menu')).toBeInTheDocument())
    expect(screen.getByRole('menu').className).toContain('[&>*]:rounded-sm')
    expect(screen.getByText('View details').className).toContain('rounded-sm')
    expect(screen.getByText('View details').className).toContain('first:rounded-t-xl')
    expect(screen.getByText('Edit').className).toContain('rounded-sm')
    expect(screen.getByText('Duplicate').className).toContain('last:rounded-b-xl')
  })

  it('closes on Escape key', async () => {
    const user = userEvent.setup()
    render(<DropdownFixture />)
    await user.click(screen.getByText('Open menu'))
    await waitFor(() => expect(screen.getByText('Profile')).toBeInTheDocument())
    await user.keyboard('{Escape}')
    await waitFor(() => expect(screen.queryByText('Profile')).not.toBeInTheDocument())
  })
})

describe('DropdownMenuShortcut', () => {
  it('renders shortcut text', () => {
    render(<DropdownMenuShortcut>⌘K</DropdownMenuShortcut>)
    expect(screen.getByText('⌘K')).toBeInTheDocument()
  })

  it('inherits item text colour when the row is highlighted', async () => {
    const user = userEvent.setup()
    render(
      <DropdownMenu>
        <DropdownMenuTrigger>Open</DropdownMenuTrigger>
        <DropdownMenuContent>
          <DropdownMenuItem>
            Copy <DropdownMenuShortcut>⌘C</DropdownMenuShortcut>
          </DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>,
    )
    await user.click(screen.getByText('Open'))
    await waitFor(() => expect(screen.getByRole('menuitem', { name: /copy/i })).toBeInTheDocument())
    expect(screen.getByRole('menuitem', { name: /copy/i }).className).toContain('group')
    expect(screen.getByText('⌘C').className).toContain('group-focus:text-current')
    expect(screen.getByText('⌘C').className).toContain('group-data-[highlighted]:text-current')
  })
})
