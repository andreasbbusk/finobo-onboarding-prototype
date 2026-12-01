import { act, render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'

import { Combobox } from './Combobox'

const CITIES = ['Aarhus', 'Aalborg', 'Odense']

interface HarnessProps {
  loading?: boolean
  pending?: boolean
  hasError?: boolean
  items?: string[]
  onSelect?: (city: string) => void
  initialValue?: string
  autoFocus?: boolean
  onEscape?: () => void
}

function Harness({
  loading,
  pending,
  hasError,
  items = CITIES,
  onSelect = () => {},
  initialValue = '',
  autoFocus,
  onEscape,
}: HarnessProps) {
  const [value, setValue] = useState(initialValue)
  return (
    <>
      <label id="city-label" htmlFor="city">
        By
      </label>
      <Combobox
        id="city"
        labelledBy="city-label"
        aria-describedby="help"
        clearLabel="Ryd"
        inputValue={value}
        onInputValueChange={setValue}
        items={items}
        itemKey={(city) => city}
        renderItem={(city) => city}
        onSelect={onSelect}
        hasError={hasError}
        loading={loading}
        pending={pending}
        pendingFallback={<span data-testid="spinner" />}
        loadingFallback={<span data-testid="skeleton" />}
        statusMessage={`Byer fundet: ${items.length}`}
        autoFocus={autoFocus}
        onEscape={onEscape}
      />
      <p id="help">Vælg en by</p>
    </>
  )
}

async function openList(user: ReturnType<typeof userEvent.setup>) {
  const input = screen.getByRole('combobox', { name: 'By' })
  await user.type(input, 'Aa')
  return input
}

describe('Combobox', () => {
  afterEach(() => vi.useRealTimers())

  it("names the field by its label and describes it by the call site's help text", () => {
    render(<Harness />)
    const input = screen.getByRole('combobox', { name: 'By' })
    expect(input).toHaveAccessibleDescription('Vælg en by')
    expect(input).toHaveAttribute('aria-expanded', 'false')
  })

  it('stays collapsed when focused with nothing to show', async () => {
    const user = userEvent.setup()
    render(<Harness items={[]} />)
    const input = screen.getByRole('combobox', { name: 'By' })

    await user.click(input)
    expect(input).toHaveAttribute('aria-expanded', 'false')
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument()
  })

  it('shows the default options on focus, before anything is typed', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    await user.click(screen.getByRole('combobox', { name: 'By' }))

    expect(screen.getAllByRole('option')).toHaveLength(3)
  })

  it('opens the list on typing and points the field at it', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    const input = await openList(user)

    const listbox = screen.getByRole('listbox', { name: 'By' })
    expect(input).toHaveAttribute('aria-expanded', 'true')
    expect(input).toHaveAttribute('aria-controls', listbox.id)
    expect(screen.getAllByRole('option')).toHaveLength(3)
  })

  it('moves with the arrows, wraps, and picks the active option on Enter', async () => {
    const user = userEvent.setup()
    const onSelect = vi.fn()
    render(<Harness onSelect={onSelect} />)
    const input = await openList(user)

    await user.keyboard('{ArrowUp}')
    const last = screen.getByRole('option', { name: 'Odense' })
    expect(last).toHaveAttribute('aria-selected', 'true')
    expect(input).toHaveAttribute('aria-activedescendant', last.id)

    await user.keyboard('{ArrowDown}{Enter}')
    expect(onSelect).toHaveBeenCalledWith('Aarhus')
  })

  it('picks the only current suggestion on Enter, and waits while loading or among several', async () => {
    const user = userEvent.setup()
    const onSelect = vi.fn()
    const { rerender } = render(<Harness onSelect={onSelect} />)
    await openList(user)
    await user.keyboard('{Enter}')
    expect(onSelect).not.toHaveBeenCalled()

    rerender(<Harness onSelect={onSelect} items={['Aarhus']} loading />)
    await user.keyboard('{Enter}')
    expect(onSelect).not.toHaveBeenCalled()

    rerender(<Harness onSelect={onSelect} items={['Aarhus']} />)
    await user.keyboard('{Enter}')
    expect(onSelect).toHaveBeenCalledWith('Aarhus')
  })

  it('moves the highlight to the option under the pointer', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    const input = await openList(user)

    await user.keyboard('{ArrowDown}')
    const odense = screen.getByRole('option', { name: 'Odense' })
    await user.hover(odense)
    expect(odense).toHaveAttribute('aria-selected', 'true')
    expect(input).toHaveAttribute('aria-activedescendant', odense.id)
    expect(screen.getByRole('option', { name: 'Aarhus' })).toHaveAttribute('aria-selected', 'false')
  })

  it('clears the highlight when the pointer leaves the list', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    const input = await openList(user)

    const odense = screen.getByRole('option', { name: 'Odense' })
    await user.hover(odense)
    await user.unhover(screen.getByRole('listbox'))
    expect(odense).toHaveAttribute('aria-selected', 'false')
    expect(input).not.toHaveAttribute('aria-activedescendant')
  })

  it('picks an option on click', async () => {
    const user = userEvent.setup()
    const onSelect = vi.fn()
    render(<Harness onSelect={onSelect} />)
    await openList(user)

    await user.click(screen.getByRole('option', { name: 'Aalborg' }))
    expect(onSelect).toHaveBeenCalledWith('Aalborg')
  })

  it('closes the list when focus moves to another control', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    const input = await openList(user)

    await user.tab()
    expect(input).toHaveAttribute('aria-expanded', 'false')
  })

  it('keeps the list open when focus goes nowhere, as when a phone closes its keyboard', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    const input = await openList(user)

    act(() => input.blur())
    expect(input).toHaveAttribute('aria-expanded', 'true')
  })

  it('closes the list on a click outside', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    const input = await openList(user)

    await user.click(document.body)
    expect(input).toHaveAttribute('aria-expanded', 'false')
  })

  it('clears the field and keeps focus in it', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    const input = await openList(user)

    await user.click(screen.getByRole('button', { name: 'Ryd' }))
    expect(input).toHaveValue('')
    expect(input).toHaveFocus()
  })

  it('shows the loading slot until options arrive', async () => {
    const user = userEvent.setup()
    render(<Harness loading items={[]} />)
    const input = await openList(user)

    expect(input).toHaveAttribute('aria-expanded', 'false')
    expect(input).not.toHaveAttribute('aria-controls')
    expect(screen.getByTestId('skeleton')).toBeInTheDocument()
  })

  it('keeps the picked row highlighted and shows the spinner in it after 200 ms', async () => {
    const user = userEvent.setup()
    const { rerender } = render(<Harness />)
    await openList(user)
    await user.click(screen.getByRole('option', { name: 'Aalborg' }))
    vi.useFakeTimers()
    rerender(<Harness pending />)

    const picked = screen.getByRole('option', { name: 'Aalborg' })
    expect(picked).toHaveAttribute('aria-selected', 'true')
    expect(screen.queryByTestId('spinner')).toBeNull()
    act(() => {
      vi.advanceTimersByTime(200)
    })
    expect(picked).toContainElement(screen.getByTestId('spinner'))
    expect(screen.getAllByRole('option')).toHaveLength(CITIES.length)
  })

  it('gives options valid ids when their keys contain spaces', async () => {
    const user = userEvent.setup()
    render(<Harness items={['Danske Bank', 'Spar Nord']} />)
    const input = await openList(user)

    await user.keyboard('{ArrowDown}')
    const active = input.getAttribute('aria-activedescendant') ?? ''
    expect(active).not.toMatch(/\s/)
    expect(document.getElementById(active)).toHaveTextContent('Danske Bank')
  })

  it('marks the field invalid', () => {
    render(<Harness hasError />)

    expect(screen.getByRole('combobox', { name: 'By' })).toBeInvalid()
  })

  it('focuses with the cursor after the text when asked', () => {
    render(<Harness initialValue="Aarhus" autoFocus />)
    const input = screen.getByRole<HTMLInputElement>('combobox', { name: 'By' })

    expect(input).toHaveFocus()
    expect([input.selectionStart, input.selectionEnd]).toEqual(['Aarhus'.length, 'Aarhus'.length])
    expect(input).toHaveAttribute('aria-expanded', 'true')
  })

  it('leaves through onEscape, with the list open or closed', async () => {
    const user = userEvent.setup()
    const onEscape = vi.fn()
    render(<Harness onEscape={onEscape} />)
    const input = await openList(user)

    await user.keyboard('{Escape}')
    expect(input).toHaveAttribute('aria-expanded', 'false')
    expect(onEscape).toHaveBeenCalledTimes(1)

    await user.keyboard('{Escape}')
    expect(onEscape).toHaveBeenCalledTimes(2)
  })

  it('reports results to screen readers only while the list is open', async () => {
    const user = userEvent.setup()
    render(<Harness />)
    expect(screen.getByRole('status')).toHaveTextContent('')

    await openList(user)
    expect(screen.getByRole('status')).toHaveTextContent('Byer fundet: 3')
  })
})
