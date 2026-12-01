import {
  Card,
  CardContent,
  CardHeader,
  CardTitle,
  DescriptionDetail,
  DescriptionItem,
  DescriptionList,
  DescriptionTerm,
} from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof DescriptionList> = {
  title: 'Data Display / DescriptionList',
  component: DescriptionList,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Semantic key-value list using HTML \`<dl>\`, \`<dt>\`, and \`<dd>\` elements.

- Use for structured data like loan details, user profiles, or application summaries.
- Prefer \`DescriptionList\` over a plain \`<table>\` for simple key-value pairs — the semantic markup aids screen readers.
- Compose \`DescriptionItem\` + \`DescriptionTerm\` + \`DescriptionDetail\` for each row.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof DescriptionList>

export const Default: Story = {
  render: () => (
    <DescriptionList>
      <DescriptionItem>
        <DescriptionTerm>Loan amount</DescriptionTerm>
        <DescriptionDetail>50,000 kr.</DescriptionDetail>
      </DescriptionItem>
      <DescriptionItem>
        <DescriptionTerm>Repayment period</DescriptionTerm>
        <DescriptionDetail>36 months</DescriptionDetail>
      </DescriptionItem>
      <DescriptionItem>
        <DescriptionTerm>Monthly payment</DescriptionTerm>
        <DescriptionDetail>1,498 kr.</DescriptionDetail>
      </DescriptionItem>
      <DescriptionItem>
        <DescriptionTerm>Annual interest rate (APR)</DescriptionTerm>
        <DescriptionDetail>8.9 %</DescriptionDetail>
      </DescriptionItem>
    </DescriptionList>
  ),
}

export const ApplicationSummary: Story = {
  render: () => (
    <DescriptionList>
      <DescriptionItem>
        <DescriptionTerm>Applicant</DescriptionTerm>
        <DescriptionDetail>Jane Doe</DescriptionDetail>
      </DescriptionItem>
      <DescriptionItem>
        <DescriptionTerm>CPR number</DescriptionTerm>
        <DescriptionDetail>••••••-••••</DescriptionDetail>
      </DescriptionItem>
      <DescriptionItem>
        <DescriptionTerm>Annual income</DescriptionTerm>
        <DescriptionDetail>480,000 kr.</DescriptionDetail>
      </DescriptionItem>
      <DescriptionItem>
        <DescriptionTerm>Employment type</DescriptionTerm>
        <DescriptionDetail>Full-time employed</DescriptionDetail>
      </DescriptionItem>
      <DescriptionItem>
        <DescriptionTerm>Status</DescriptionTerm>
        <DescriptionDetail>Pending review</DescriptionDetail>
      </DescriptionItem>
    </DescriptionList>
  ),
}

export const InCard: Story = {
  render: () => (
    <Card className="w-80">
      <CardHeader>
        <CardTitle>Loan details</CardTitle>
      </CardHeader>
      <CardContent>
        <DescriptionList>
          <DescriptionItem>
            <DescriptionTerm>Amount</DescriptionTerm>
            <DescriptionDetail>50,000 kr.</DescriptionDetail>
          </DescriptionItem>
          <DescriptionItem>
            <DescriptionTerm>Period</DescriptionTerm>
            <DescriptionDetail>36 months</DescriptionDetail>
          </DescriptionItem>
          <DescriptionItem>
            <DescriptionTerm>APR</DescriptionTerm>
            <DescriptionDetail>8.9 %</DescriptionDetail>
          </DescriptionItem>
          <DescriptionItem>
            <DescriptionTerm>Monthly</DescriptionTerm>
            <DescriptionDetail>1,498 kr.</DescriptionDetail>
          </DescriptionItem>
        </DescriptionList>
      </CardContent>
    </Card>
  ),
  parameters: {
    docs: {
      description: {
        story: 'DescriptionList fits naturally inside a Card for structured data summaries.',
      },
    },
  },
}
