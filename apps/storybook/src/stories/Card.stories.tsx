import {
  Badge,
  Button,
  Card,
  CardContent,
  CardDescription,
  CardFooter,
  CardHeader,
  CardTitle,
} from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Card> = {
  title: 'Layout & Surfaces / Card',
  component: Card,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
White rounded surface with a subtle shadow.

**Brand rules:**
- Border radius: \`rounded-2xl\` (16px), same as fields.
- Inner padding: 24–40px (default CardHeader/CardContent uses 32px).
- Shadow is very subtle: 0–4px Y-offset, 15–25px blur, 6–10% black opacity.
- Never use sharp 90° corners on cards.
        `,
      },
    },
    productSurface: 'room',
  },
}

export default meta
type Story = StoryObj<typeof Card>

export const Default: Story = {
  render: () => (
    <Card className="max-w-sm">
      <CardHeader>
        <CardTitle>Monthly savings</CardTitle>
        <CardDescription>Your savings compared to a traditional bank.</CardDescription>
      </CardHeader>
      <CardContent>
        <p className="text-3xl font-bold text-foreground">Kr 2,340</p>
        <p className="mt-1 text-sm text-muted-foreground">Saved this month with Finobo</p>
      </CardContent>
      <CardFooter>
        <Button variant="primary">View breakdown</Button>
      </CardFooter>
    </Card>
  ),
}

export const WithBadge: Story = {
  render: () => (
    <Card className="max-w-sm">
      <CardHeader>
        <div className="flex items-start justify-between">
          <CardTitle>Application status</CardTitle>
          <Badge variant="success">Approved</Badge>
        </div>
        <CardDescription>Your loan application has been reviewed.</CardDescription>
      </CardHeader>
      <CardContent>
        <p className="text-sm text-foreground">
          Congratulations — your application was approved. Funds will be transferred within 2
          business days.
        </p>
      </CardContent>
      <CardFooter className="gap-2">
        <Button variant="primary" size="sm">
          View details
        </Button>
        <Button variant="outline" size="sm">
          Download
        </Button>
      </CardFooter>
    </Card>
  ),
}

export const SimpleCard: Story = {
  render: () => (
    <Card className="max-w-sm p-8">
      <p className="font-semibold text-foreground">Plain card</p>
      <p className="mt-2 text-sm text-muted-foreground">
        Use this pattern when you don't need a header/footer structure — just wrap content in a Card
        with custom padding.
      </p>
    </Card>
  ),
}
