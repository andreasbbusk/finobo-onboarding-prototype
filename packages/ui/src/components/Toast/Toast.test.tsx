import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import {
  ToastAction,
  ToastClose,
  ToastDescription,
  ToastProvider,
  ToastTitle,
  ToastViewport,
  useToast,
} from './Toast'

function ShowButton({ variant }: { variant?: 'default' | 'success' | 'destructive' }) {
  const toast = useToast()
  return (
    <button
      type="button"
      onClick={() =>
        toast({
          variant,
          content: (
            <>
              <div>
                <ToastTitle>Toast title</ToastTitle>
                <ToastDescription>Toast description</ToastDescription>
              </div>
              <ToastAction altText="Undo action">Undo</ToastAction>
              <ToastClose aria-label="Close" />
            </>
          ),
        })
      }
    >
      Show
    </button>
  )
}

/** Renders the provider and shows one toast, the way an event in the app would. */
async function renderToast(variant?: 'default' | 'success' | 'destructive') {
  const user = userEvent.setup()
  const result = render(
    <ToastProvider>
      <ShowButton variant={variant} />
      <ToastViewport />
    </ToastProvider>,
  )
  await user.click(screen.getByRole('button', { name: 'Show' }))
  return { ...result, user }
}

describe('Toast', () => {
  it('renders title when open', async () => {
    await renderToast()
    expect(screen.getByText('Toast title')).toBeInTheDocument()
  })

  it('renders description when open', async () => {
    await renderToast()
    expect(screen.getByText('Toast description')).toBeInTheDocument()
  })

  it('renders action button', async () => {
    await renderToast()
    expect(screen.getByRole('button', { name: 'Undo' })).toBeInTheDocument()
  })

  it('pairs ink hover fill with white text', async () => {
    await renderToast()
    const action = screen.getByRole('button', { name: 'Undo' })
    expect(action.className).toContain('hover:bg-accent')
    expect(action.className).toContain('hover:text-accent-foreground')
  })

  it('renders nothing until a toast is shown', () => {
    render(
      <ToastProvider>
        <ShowButton />
        <ToastViewport />
      </ToastProvider>,
    )
    expect(screen.queryByText('Toast title')).not.toBeInTheDocument()
  })

  it('applies default variant classes', async () => {
    const { container } = await renderToast()
    expect(container.innerHTML).toContain('bg-card')
  })

  it('applies destructive variant classes', async () => {
    const { container } = await renderToast('destructive')
    expect(container.innerHTML).toContain('bg-destructive')
  })

  it('applies success variant classes', async () => {
    const { container } = await renderToast('success')
    expect(container.innerHTML).toContain('border-success')
  })

  it('keeps the close control inside the card', async () => {
    await renderToast()
    const closeButton = document.querySelector('button[aria-label="Close"]')
    if (!closeButton) throw new Error('expected a close button')
    expect(closeButton.classList).toContain('ml-auto')
    // Its hit area is an absolute ::after; the button itself stays in the row.
    expect(closeButton.classList).not.toContain('absolute')
    expect([...closeButton.classList]).toEqual(
      expect.arrayContaining(['relative', 'after:absolute', 'after:size-touch']),
    )
  })

  it('removes the toast when close is clicked', async () => {
    const { user } = await renderToast()
    await user.hover(screen.getByText('Toast title'))
    await user.click(screen.getByRole('button', { name: /close/i }))
    await waitFor(() => expect(screen.queryByText('Toast title')).not.toBeInTheDocument())
  })

  it('lets render-function content dismiss its own toast', async () => {
    function ShowDismissible() {
      const toast = useToast()
      return (
        <button
          type="button"
          onClick={() =>
            toast({
              content: (dismiss) => (
                <button type="button" onClick={dismiss}>
                  Done
                </button>
              ),
            })
          }
        >
          Show
        </button>
      )
    }
    const user = userEvent.setup()
    render(
      <ToastProvider>
        <ShowDismissible />
        <ToastViewport />
      </ToastProvider>,
    )
    await user.click(screen.getByRole('button', { name: 'Show' }))
    await user.click(screen.getByRole('button', { name: 'Done' }))
    await waitFor(() =>
      expect(screen.queryByRole('button', { name: 'Done' })).not.toBeInTheDocument(),
    )
  })
})

describe('Toast viewport', () => {
  it('spans the bottom edge on a phone and sits bottom-right on wider screens', async () => {
    await renderToast()
    const viewport = document.querySelector('[role=region]')
    if (!viewport) throw new Error('expected a toast viewport')
    expect(viewport.className).toContain('inset-x-4')
    expect(viewport.className).toContain('bottom-[max(1rem,env(safe-area-inset-bottom))]')
    expect(viewport.className).toContain('md:right-4')
    expect(viewport.className).toContain('md:w-sm')
    expect(viewport.getAttribute('role')).toBe('region')
  })
})
