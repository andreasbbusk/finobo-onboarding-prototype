import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import {
  createDrawerHandle,
  Drawer,
  DrawerContent,
  DrawerDescription,
  DrawerHeader,
  DrawerTitle,
  DrawerTrigger,
} from './Drawer'

function DrawerFixture({ onOpenChange }: { onOpenChange?: (open: boolean) => void }) {
  return (
    <Drawer onOpenChange={onOpenChange}>
      <DrawerTrigger>Open drawer</DrawerTrigger>
      <DrawerContent>
        <DrawerHeader>
          <DrawerTitle>Settings</DrawerTitle>
          <DrawerDescription>Configure your preferences.</DrawerDescription>
        </DrawerHeader>
        <p>Drawer body content</p>
      </DrawerContent>
    </Drawer>
  )
}

describe('Drawer', () => {
  it('does not show content before trigger is clicked', () => {
    render(<DrawerFixture />)
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('shows content after trigger is clicked', async () => {
    const user = userEvent.setup()
    render(<DrawerFixture />)
    await user.click(screen.getByText('Open drawer'))
    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })

  it('renders title and description', async () => {
    const user = userEvent.setup()
    render(<DrawerFixture />)
    await user.click(screen.getByText('Open drawer'))
    expect(screen.getByText('Settings')).toBeInTheDocument()
    expect(screen.getByText('Configure your preferences.')).toBeInTheDocument()
  })

  it('renders body content', async () => {
    const user = userEvent.setup()
    render(<DrawerFixture />)
    await user.click(screen.getByText('Open drawer'))
    expect(screen.getByText('Drawer body content')).toBeInTheDocument()
  })

  it('closes when the close button is clicked', async () => {
    const user = userEvent.setup()
    render(<DrawerFixture />)
    await user.click(screen.getByText('Open drawer'))
    await user.click(screen.getByRole('button', { name: /close/i }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('fires onOpenChange when opened', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()
    render(<DrawerFixture onOpenChange={onOpenChange} />)
    await user.click(screen.getByText('Open drawer'))
    expect(onOpenChange.mock.calls[0]?.[0]).toBe(true)
  })

  it('closes on Escape key press', async () => {
    const user = userEvent.setup()
    render(<DrawerFixture />)
    await user.click(screen.getByText('Open drawer'))
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('opens from a handle and renders the payload it was given', async () => {
    const handle = createDrawerHandle<string>()
    render(
      <Drawer handle={handle}>
        {({ payload }) => (
          <DrawerContent>
            <DrawerTitle>Edit {String(payload)}</DrawerTitle>
          </DrawerContent>
        )}
      </Drawer>,
    )
    act(() => handle.openWithPayload('Anna'))
    expect(await screen.findByRole('dialog', { name: 'Edit Anna' })).toBeInTheDocument()
  })
})
