import { Button, StepProgress } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'
import { useState } from 'react'

const STEPS = [
  { title: 'Din bolig', body: 'Skriv adressen, så henter vi boligen.' },
  { title: 'Formål', body: 'Hvad skal lånet bruges til?' },
  { title: 'Gæld', body: 'Realkredit, banklån og anden gæld.' },
  { title: 'Bank', body: 'Hvilken bank har lånene i dag?' },
  { title: 'Husstand', body: 'Hvem bor der, og hvem låner?' },
  { title: 'Økonomi', body: 'Indkomst og faste udgifter.' },
  { title: 'Kontakt', body: 'Navn og mobil, så vi kan sende resultatet.' },
]

const RESULT = { title: 'Resultat', body: 'Her er dit overblik.' }

const meta: Meta<typeof StepProgress> = {
  title: 'Layout & Surfaces / StepProgress',
  component: StepProgress,
  tags: ['autodocs'],
  args: {
    current: 3,
    total: 7,
    label: '3 af 7',
    'aria-label': 'Trin',
  },
  argTypes: {
    current: { control: { type: 'number', min: 1 } },
    total: { control: { type: 'number', min: 1 } },
    label: { control: 'text' },
    'aria-label': { control: 'text' },
  },
  parameters: {
    productSurface: 'room',
    docs: {
      description: {
        component: `
Seven equal segments plus a count such as "3 af 7".

- Steps before \`current\` are sage. The current step is ink. Later steps are faint ink.
- Pass \`label\` and \`aria-label\` from the caller. The component does not translate either.
- \`current\` is 1-based. Pass \`total + 1\` once every step is done: all segments turn sage and the label turns sage too, so pass completion text such as "Alle trin gennemført".
        `,
      },
    },
  },
  decorators: [
    (Story) => (
      <div className="w-full max-w-80">
        <Story />
      </div>
    ),
  ],
}

export default meta
type Story = StoryObj<typeof StepProgress>

export const Default: Story = {}

export const Complete: Story = {
  args: {
    current: 8,
    label: 'Alle trin gennemført',
  },
}

export const StepChange: Story = {
  parameters: {
    controls: { disable: true },
    docs: {
      description: {
        story:
          'Next and Back swap the step content in place. Only the bar animates: each segment fades to its new colour. Next on the last step moves past it into the done state: the count fades out, the segments ease to their new width, and then the completion text fades in.',
      },
    },
  },
  render: function StepChangeStory() {
    const [step, setStep] = useState(1)
    const isComplete = step > STEPS.length
    const frame = STEPS[step - 1] ?? RESULT

    return (
      <div className="flex flex-col gap-6">
        <StepProgress
          aria-label="Trin"
          current={step}
          total={STEPS.length}
          label={isComplete ? 'Alle trin gennemført' : `${step} af ${STEPS.length}`}
        />
        <div className="flex min-h-28 flex-col gap-2">
          <h2 className="font-heading text-h4 font-semibold text-balance text-foreground">
            {frame.title}
          </h2>
          <p className="text-sm text-pretty text-ink-muted">{frame.body}</p>
        </div>
        <div className="flex gap-3">
          <Button
            type="button"
            variant="secondary"
            disabled={step === 1}
            onClick={() => setStep(step - 1)}
          >
            Back
          </Button>
          <Button type="button" disabled={isComplete} onClick={() => setStep(step + 1)}>
            Next
          </Button>
        </div>
      </div>
    )
  },
}
