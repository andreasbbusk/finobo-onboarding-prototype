import { Icon } from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof Icon> = {
  title: 'Foundations / Icon',
  component: Icon,
  tags: ['autodocs'],
  argTypes: {
    size: { control: { type: 'number' } },
    title: { control: 'text' },
  },
  parameters: {
    docs: {
      description: {
        component: `
Base SVG wrapper for line icons.

- Owns the shared drawing defaults (24×24 viewBox, \`currentColor\` stroke, 1.75 stroke width, rounded caps/joins) so each icon only declares its path geometry as children.
- Inherits color from \`currentColor\` — set it with a Tailwind \`text-*\` class on the icon or a parent.
- Resize with the \`size\` prop or Tailwind \`size-*\` classes.
- Decorative by default (\`aria-hidden\`). Pass \`title\` to expose an accessible label.

Generic icons come from \`lucide-react\`; this primitive is for bespoke, product-specific glyphs.
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof Icon>

export const Default: Story = {
  args: {
    size: 32,
    children: (
      <>
        <path d="M12 3v18" />
        <path d="M7 8c0-2.2 2.2-4 5-4s5 1.8 5 4-2.2 4-5 4-5-1.8-5-4Z" />
      </>
    ),
  },
}

export const WithAccessibleLabel: Story = {
  args: {
    size: 32,
    title: 'Savings goal',
    children: (
      <>
        <path d="M12 3v18" />
        <path d="M7 8c0-2.2 2.2-4 5-4s5 1.8 5 4-2.2 4-5 4-5-1.8-5-4Z" />
      </>
    ),
  },
}

export const Colored: Story = {
  render: () => (
    <Icon size={32} className="text-primary">
      <path d="m5 12 4 4L19 6" />
    </Icon>
  ),
  parameters: {
    docs: {
      description: { story: 'Color follows `currentColor` — here driven by `text-primary`.' },
    },
  },
}

export const Sizes: Story = {
  render: () => (
    <div className="flex items-end gap-4">
      {[16, 20, 24, 32, 48].map((s) => (
        <Icon key={s} size={s}>
          <path d="m5 12 4 4L19 6" />
        </Icon>
      ))}
    </div>
  ),
}
