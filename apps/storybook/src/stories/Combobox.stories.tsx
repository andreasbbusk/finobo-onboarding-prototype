import { Combobox, ErrorText, FormField, Label, Skeleton } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import { Landmark } from 'lucide-react'
import { useEffect, useId, useState } from 'react'

const BANKS = [
  'Arbejdernes Landsbank',
  'Danske Bank',
  'Jyske Bank',
  'Lunar',
  'Nordea',
  'Nykredit Bank',
  'Spar Nord',
  'Sydbank',
]

const EMPTY_MESSAGE = 'Vi kan ikke finde banken. Tjek stavningen.'

const skeletonRows = [0, 1, 2].map((row) => (
  <div key={row} className="flex h-8 items-center px-2">
    <Skeleton className="bg-rule h-3 w-1/2" />
  </div>
))

type SearchStatus = 'ready' | 'loading' | 'empty' | 'error'

interface BankFieldProps {
  status: SearchStatus
  banks: string[]
  value: string
  onValueChange: (value: string) => void
}

function BankField({ status, banks, value, onValueChange }: BankFieldProps) {
  const id = useId()
  return (
    <FormField invalid={status === 'error'}>
      <Label id={`${id}-label`}>Din bank</Label>
      <Combobox
        id={id}
        labelledBy={`${id}-label`}
        placeholder="Søg efter bank…"
        startAdornment={<Landmark size={16} strokeWidth={1.5} aria-hidden />}
        clearLabel="Ryd bank"
        inputValue={value}
        onInputValueChange={onValueChange}
        items={banks}
        itemKey={(bank) => bank}
        renderItem={(bank) => bank}
        onSelect={(bank) => onValueChange(bank)}
        loading={status === 'loading'}
        loadingFallback={skeletonRows}
        statusMessage={
          status === 'ready'
            ? `Banker fundet: ${banks.length}`
            : status === 'empty'
              ? EMPTY_MESSAGE
              : ''
        }
      />
      {status === 'empty' ? (
        <p className="text-small text-pretty text-muted-foreground">{EMPTY_MESSAGE}</p>
      ) : null}
      {status === 'error' ? <ErrorText>Kunne ikke søge. Prøv igen.</ErrorText> : null}
    </FormField>
  )
}

function StaticBankField({
  status,
  banks,
  initial,
}: Omit<BankFieldProps, 'value' | 'onValueChange'> & { initial: string }) {
  const [value, setValue] = useState(initial)
  return <BankField status={status} banks={banks} value={value} onValueChange={setValue} />
}

const meta: Meta<typeof Combobox> = {
  title: 'Form Primitives / Combobox',
  component: Combobox,
  tags: ['autodocs'],
  parameters: {
    productSurface: 'room',
    docs: {
      description: {
        component: `
Search field with a list of options under it, in the page flow.

- The caller fetches, filters, and writes the copy. Pass \`items\`, and \`loading\` while there are none yet.
- Wrap it in \`FormField\` with a \`Label\`. The label's id is \`labelledBy\`.
- Each row is a \`group\`. Muted text and icons in \`renderItem\` need \`group-aria-selected:text-accent-foreground\`, or they stay grey on the highlight.
- Arrows move and wrap, Enter picks, Escape closes. Moving focus to another control or clicking outside closes it too. Closing a phone keyboard leaves it open.
        `,
      },
    },
  },
  decorators: [
    (Story) => (
      <div className="w-full max-w-sm">
        <Story />
      </div>
    ),
  ],
}

export default meta
type Story = StoryObj<typeof Combobox>

export const Search: Story = {
  render: function SearchStory() {
    const [value, setValue] = useState('')
    const [results, setResults] = useState<{ term: string; banks: string[] } | null>(null)
    const term = value.trim().toLocaleLowerCase('da')

    useEffect(() => {
      if (!term) return
      const timer = window.setTimeout(() => {
        setResults({
          term,
          banks: BANKS.filter((bank) => bank.toLocaleLowerCase('da').includes(term)),
        })
      }, 600)
      return () => window.clearTimeout(timer)
    }, [term])

    const settled = !term || results?.term === term
    const banks = !term ? BANKS : settled && results ? results.banks : []
    let status: SearchStatus = 'ready'
    if (!settled) status = 'loading'
    else if (banks.length === 0) status = 'empty'

    return <BankField status={status} banks={banks} value={value} onValueChange={setValue} />
  },
}

export const Results: Story = {
  render: () => <StaticBankField status="ready" banks={BANKS.slice(0, 4)} initial="Bank" />,
}

export const Loading: Story = {
  render: () => <StaticBankField status="loading" banks={[]} initial="Nyk" />,
}

export const Empty: Story = {
  render: () => <StaticBankField status="empty" banks={[]} initial="Sparekassen X" />,
}

export const ErrorState: Story = {
  name: 'Error',
  render: () => <StaticBankField status="error" banks={[]} initial="Nordea" />,
}
