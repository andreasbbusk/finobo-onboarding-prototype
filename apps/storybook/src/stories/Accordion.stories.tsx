import { Accordion, AccordionContent, AccordionItem, AccordionTrigger } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta = {
  title: 'Overlays / Accordion',
  tags: ['autodocs'],
}

export default meta
type Story = StoryObj

export const Default: Story = {
  render: () => (
    <Accordion className="max-w-lg">
      <AccordionItem value="item-1">
        <AccordionTrigger>What is Finobo?</AccordionTrigger>
        <AccordionContent>
          Finobo helps you find better interest rates on your loans and savings, saving you money
          every month compared to traditional banks.
        </AccordionContent>
      </AccordionItem>
      <AccordionItem value="item-2">
        <AccordionTrigger>How does the comparison work?</AccordionTrigger>
        <AccordionContent>
          We analyze your current loan terms and compare them with hundreds of lenders to find you
          the best available rate.
        </AccordionContent>
      </AccordionItem>
      <AccordionItem value="item-3">
        <AccordionTrigger>Is there a fee for using Finobo?</AccordionTrigger>
        <AccordionContent>
          Finobo is free for consumers. We are compensated by lenders when you switch to a better
          deal.
        </AccordionContent>
      </AccordionItem>
    </Accordion>
  ),
}
