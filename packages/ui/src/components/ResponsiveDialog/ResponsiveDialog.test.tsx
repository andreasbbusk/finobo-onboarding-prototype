import { act, render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, vi } from 'vitest'
import {
  createResponsiveDialogHandle,
  ResponsiveDialog,
  useOpenResponsiveDialog,
} from './ResponsiveDialog'

/** A screen that is a phone or not, and can be resized across the breakpoint. */
function stubScreen(phone: boolean) {
  const listeners = new Set<() => void>()
  vi.stubGlobal('matchMedia', (query: string) => ({
    get matches() {
      return phone
    },
    media: query,
    addEventListener: (_: string, listener: () => void) => listeners.add(listener),
    removeEventListener: (_: string, listener: () => void) => listeners.delete(listener),
  }))
  return (next: boolean) => {
    phone = next
    act(() => listeners.forEach((listener) => listener()))
  }
}

const handle = createResponsiveDialogHandle<string>()

/** `onClose` hands out each render's `close`, so a test can keep the first one. */
function Fixture({ onClose }: { onClose?: (close: () => void) => void }) {
  const open = useOpenResponsiveDialog(handle)
  return (
    <>
      <button type="button" onClick={() => open('Bank holiday')}>
        Open
      </button>
      <ResponsiveDialog handle={handle} closeLabel="Close">
        {({ payload, Title, Description, close }) => (
          <>
            {onClose?.(close)}
            <Title>Remove {payload}</Title>
            <Description>24 December</Description>
            <button type="button" onClick={close}>
              Cancel
            </button>
          </>
        )}
      </ResponsiveDialog>
    </>
  )
}

async function openFixture(onClose?: (close: () => void) => void) {
  const user = userEvent.setup()
  render(<Fixture onClose={onClose} />)
  await user.click(screen.getByRole('button', { name: 'Open' }))
  return user
}

afterEach(() => vi.unstubAllGlobals())

describe('ResponsiveDialog', () => {
  it('opens a dialog with its own close button on a wide screen', async () => {
    stubScreen(false)
    await openFixture()
    const dialog = screen.getByRole('dialog', { name: 'Remove Bank holiday' })
    expect(dialog).toHaveAccessibleDescription('24 December')
    expect(screen.getByRole('button', { name: 'Close' })).toBeInTheDocument()
  })

  it('keeps the close button outside the part that scrolls', async () => {
    stubScreen(false)
    await openFixture()
    const scroller = screen.getByRole('button', { name: 'Cancel' }).closest('.overflow-y-auto')
    expect(scroller).not.toContainElement(screen.getByRole('button', { name: 'Close' }))
  })

  it('opens a bottom sheet without a close button on a phone', async () => {
    stubScreen(true)
    await openFixture()
    const sheet = screen.getByRole('dialog', { name: 'Remove Bank holiday' })
    expect(sheet).toHaveAccessibleDescription('24 December')
    expect(screen.queryByRole('button', { name: 'Close' })).not.toBeInTheDocument()
  })

  it.each([false, true])('closes from the content (phone: %s)', async (phone) => {
    stubScreen(phone)
    const user = await openFixture()
    await user.click(screen.getByRole('button', { name: 'Cancel' }))
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })
})

describe('ResponsiveDialog when resized', () => {
  it('moves an open dialog into the sheet when the screen narrows past the breakpoint', async () => {
    const resize = stubScreen(false)
    await openFixture()
    resize(true)
    await waitFor(() =>
      expect(screen.queryByRole('button', { name: 'Close' })).not.toBeInTheDocument(),
    )
    expect(screen.getByRole('dialog', { name: 'Remove Bank holiday' })).toBeInTheDocument()
  })

  it('moves an open sheet into the dialog when the screen widens past the breakpoint', async () => {
    const resize = stubScreen(true)
    await openFixture()
    resize(false)
    expect(await screen.findByRole('button', { name: 'Close' })).toBeInTheDocument()
    expect(screen.getByRole('dialog', { name: 'Remove Bank holiday' })).toBeInTheDocument()
  })
})

describe('ResponsiveDialog when resized while closed or closing', () => {
  it('leaves a closed one closed', () => {
    const resize = stubScreen(false)
    render(<Fixture />)
    resize(true)
    resize(false)
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument()
  })

  it('closes the moved one from the close the first container handed out', async () => {
    const resize = stubScreen(false)
    let firstClose: (() => void) | undefined
    await openFixture((close) => {
      firstClose ??= close
    })
    resize(true)
    await waitFor(() =>
      expect(screen.queryByRole('button', { name: 'Close' })).not.toBeInTheDocument(),
    )
    act(() => firstClose?.())
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
  })
})
