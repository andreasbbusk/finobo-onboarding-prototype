import {
  Button,
  Drawer,
  DrawerClose,
  DrawerContent,
  DrawerDescription,
  DrawerFooter,
  DrawerHeader,
  DrawerTitle,
  DrawerTrigger,
  FormField,
  Input,
  Label,
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta = {
  title: 'Overlays / Drawer',
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Right-sliding panel built on Base UI Drawer (focus trap, Escape to close, ARIA roles). Swipe it to the right to close it on touch.

- Use Drawer for settings, detail views, and multi-step flows where navigating away would lose context.
- Use Dialog instead for short confirmations or destructive actions that need full attention.
- The close button (×) is built into \`DrawerContent\` — you do not need to add your own.
- Use \`DrawerFooter\` for primary actions — it pins to the bottom of the panel.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj

export const Default: Story = {
  render: () => (
    <Drawer>
      <DrawerTrigger render={<Button variant="outline" />}>Open drawer</DrawerTrigger>
      <DrawerContent>
        <DrawerHeader>
          <DrawerTitle>Loan details</DrawerTitle>
          <DrawerDescription>Review the terms of your selected offer.</DrawerDescription>
        </DrawerHeader>
        <div className="flex flex-col gap-4 text-sm text-foreground pb-32">
          {[
            ['Loan amount', '50,000 kr.'],
            ['Repayment period', '36 months'],
            ['Monthly payment', '1,498 kr.'],
            ['Annual interest rate (APR)', '8.9 %'],
            ['Total repayment amount', '53,928 kr.'],
          ].map(([term, detail]) => (
            <div
              key={term}
              className="flex justify-between border-b border-border pb-3 last:border-b-0"
            >
              <span className="text-muted-foreground">{term}</span>
              <span className="font-medium">{detail}</span>
            </div>
          ))}
        </div>
        <DrawerFooter>
          <Button variant="primary" className="w-full">
            Accept offer
          </Button>
          <DrawerClose render={<Button variant="outline" className="w-full" />}>Close</DrawerClose>
        </DrawerFooter>
      </DrawerContent>
    </Drawer>
  ),
}

export const WithForm: Story = {
  render: () => (
    <Drawer>
      <DrawerTrigger render={<Button variant="outline" />}>Edit profile</DrawerTrigger>
      <DrawerContent>
        <DrawerHeader>
          <DrawerTitle>Edit profile</DrawerTitle>
          <DrawerDescription>Update your personal information.</DrawerDescription>
        </DrawerHeader>
        <form className="flex flex-col gap-4 pb-32">
          <FormField>
            <Label>Full name</Label>
            <Input defaultValue="Jane Doe" />
          </FormField>
          <FormField>
            <Label>Email</Label>
            <Input type="email" defaultValue="jane@finobo.dk" />
          </FormField>
          <FormField>
            <Label>Repayment period</Label>
            <Select>
              <SelectTrigger className="w-full">
                <SelectValue placeholder="Select" />
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="12">12 months</SelectItem>
                <SelectItem value="24">24 months</SelectItem>
                <SelectItem value="36">36 months</SelectItem>
              </SelectContent>
            </Select>
          </FormField>
        </form>
        <DrawerFooter>
          <Button variant="primary" className="w-full">
            Save changes
          </Button>
          <DrawerClose render={<Button variant="outline" className="w-full" />}>Cancel</DrawerClose>
        </DrawerFooter>
      </DrawerContent>
    </Drawer>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Drawer is well-suited for edit forms — the context stays visible in the background.',
      },
    },
  },
}
