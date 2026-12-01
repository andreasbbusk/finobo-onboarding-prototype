import { OtpInput, type OtpInputVerdict } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

const rejectedVerdict: OtpInputVerdict = {
  kind: 'rejected',
  message: 'Koden passer ikke. Prøv igen.',
}

function verdictFor(code: string): OtpInputVerdict {
  return code === '123456' ? { kind: 'accepted' } : rejectedVerdict
}

const meta: Meta<typeof OtpInput> = {
  title: 'Form Primitives / OtpInput',
  component: OtpInput,
  tags: ['autodocs'],
  parameters: {
    productSurface: 'room',
    docs: {
      description: {
        component: `
One box per digit, for a code sent by SMS or email. Built on Base UI OTP Field.

- \`length\` sets the number of boxes. Pass the code's contract constant: signup and password reset are 8, SMS and email change are 6.
- Pasting a full code fills every box. Letters are dropped, and phones offer the SMS code from the keyboard.
- \`onComplete\` fires when the last box is filled, and again when a full code is edited, so a form can submit without a button press.
- Cmd/Ctrl+Backspace clears the whole code.
- \`pending\` runs a wave of neutral grey across the boxes, left to right, while the code is checked, once it takes longer than 200 ms. Under reduced motion they hold the grey instead. \`pendingLabel\` is what screen readers hear.
- \`verdict\` is rejected, which shakes the boxes and shows its message, or accepted, which fades them to the success colour. Omit it while the code is still being entered. The shake is skipped under reduced motion.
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
type Story = StoryObj<typeof OtpInput>

function Code({
  length,
  verdict,
  disabled,
  pending,
  initialValue = '',
}: {
  length: number
  verdict?: OtpInputVerdict
  disabled?: boolean
  pending?: boolean
  initialValue?: string
}) {
  const [value, setValue] = useState(initialValue)
  return (
    <OtpInput
      label="Kode"
      length={length}
      value={value}
      onChange={setValue}
      verdict={verdict}
      disabled={disabled}
      pending={pending}
      pendingLabel="Tjekker koden …"
    />
  )
}

export const SixDigits: Story = { render: () => <Code length={6} /> }

export const EightDigits: Story = { render: () => <Code length={8} /> }

export const WithError: Story = { render: () => <Code length={6} verdict={rejectedVerdict} /> }

function Verifying() {
  const [value, setValue] = useState('')
  const [verdict, setVerdict] = useState<OtpInputVerdict>()
  return (
    <OtpInput
      label="Kode (123456 er rigtig)"
      length={6}
      value={value}
      onChange={(next) => {
        setValue(next)
        setVerdict(undefined)
      }}
      onComplete={(code) => setVerdict(verdictFor(code))}
      verdict={verdict}
    />
  )
}

/** Type 123456 to see the accepted state, anything else to see the rejection. */
export const Verification: Story = { render: () => <Verifying /> }

export const Disabled: Story = { render: () => <Code length={6} disabled /> }

/** The code is being checked: the boxes pulse left to right. */
export const Pending: Story = { render: () => <Code length={4} pending initialValue="4171" /> }
