import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import {
  createDialogHandle,
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from './Dialog'

function DialogFixture({ onOpenChange }: { onOpenChange?: (open: boolean) => void }) {
  return (
    <Dialog onOpenChange={onOpenChange}>
      <DialogTrigger>Open dialog</DialogTrigger>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Confirm action</DialogTitle>
          <DialogDescription>Are you sure you want to proceed?</DialogDescription>
        </DialogHeader>
        <DialogFooter>
          <button type="button">Cancel</button>
          <button type="button">Confirm</button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}

describe('Dialog', () => {
  it('does not show content before trigger is clicked', () => {
    render(<DialogFixture />)
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('shows content after trigger is clicked', async () => {
    const user = userEvent.setup()
    render(<DialogFixture />)
    await user.click(screen.getByText('Open dialog'))
    expect(screen.getByRole('dialog')).toBeInTheDocument()
  })

  it('renders title and description in dialog', async () => {
    const user = userEvent.setup()
    render(<DialogFixture />)
    await user.click(screen.getByText('Open dialog'))
    expect(screen.getByText('Confirm action')).toBeInTheDocument()
    expect(screen.getByText('Are you sure you want to proceed?')).toBeInTheDocument()
  })

  it('closes when the close button is clicked', async () => {
    const user = userEvent.setup()
    render(<DialogFixture />)
    await user.click(screen.getByText('Open dialog'))
    expect(screen.getByRole('dialog')).toBeInTheDocument()
    await user.click(screen.getByRole('button', { name: /close/i }))
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('fires onOpenChange with true when opened', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()
    render(<DialogFixture onOpenChange={onOpenChange} />)
    await user.click(screen.getByText('Open dialog'))
    expect(onOpenChange.mock.calls[0]?.[0]).toBe(true)
  })

  it('fires onOpenChange with false when closed', async () => {
    const user = userEvent.setup()
    const onOpenChange = vi.fn()
    render(<DialogFixture onOpenChange={onOpenChange} />)
    await user.click(screen.getByText('Open dialog'))
    await user.click(screen.getByRole('button', { name: /close/i }))
    expect(onOpenChange.mock.calls.at(-1)?.[0]).toBe(false)
  })

  it('closes on Escape key press', async () => {
    const user = userEvent.setup()
    render(<DialogFixture />)
    await user.click(screen.getByText('Open dialog'))
    expect(screen.getByRole('dialog')).toBeInTheDocument()
    await user.keyboard('{Escape}')
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('opens from a handle and renders the payload it was given', async () => {
    const handle = createDialogHandle<string>()
    render(
      <Dialog handle={handle}>
        {({ payload }) => (
          <DialogContent>
            <DialogTitle>Edit {payload}</DialogTitle>
          </DialogContent>
        )}
      </Dialog>,
    )
    act(() => handle.openWithPayload('Anna'))
    expect(await screen.findByRole('dialog', { name: 'Edit Anna' })).toBeInTheDocument()

    act(() => handle.close())
    expect(handle.isOpen).toBe(false)
  })
})
