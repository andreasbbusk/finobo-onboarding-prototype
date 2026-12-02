import {
  Button,
  ToastAction,
  ToastClose,
  ToastDescription,
  ToastProvider,
  ToastTitle,
  ToastViewport,
  useToast,
} from '@finobo/ui'
import type { Meta, StoryObj } from '@storybook/react-vite'

const meta: Meta<typeof ToastProvider> = {
  title: 'Feedback / Toast',
  component: ToastProvider,
  tags: ['autodocs'],
  parameters: {
    docs: {
      description: {
        component: `
Ephemeral notification built on Base UI Toast. Appears in the bottom-right corner and auto-dismisses.

- Always wrap usage in \`ToastProvider\` and include a \`ToastViewport\` in the app root.
- Show a toast by calling the function \`useToast()\` returns, from an event or a mutation callback.
- Use \`variant="success"\` for confirmations (sage fill).
- Use \`variant="destructive"\` for errors.
- Add a \`ToastAction\` when the user can undo or follow up on the notification.
- Keep toast messages short — one sentence max.

**Setup in the app root:**
\`\`\`tsx
import { ToastProvider, ToastViewport } from "@finobo/ui";

export function App({ children }) {
  return (
    <ToastProvider>
      {children}
      <ToastViewport />
    </ToastProvider>
  );
}
\`\`\`

**Showing a toast:**
\`\`\`tsx
const toast = useToast();
toast({ variant: "success", content: <ToastDescription>Saved.</ToastDescription> });
\`\`\`
        `,
      },
    },
  },
}

export default meta
type Story = StoryObj<typeof ToastProvider>

type ToastDemoProps = {
  variant?: 'default' | 'success' | 'destructive'
  title: string
  description?: string
  actionLabel?: string
}

function ShowToastButton({ variant, title, description, actionLabel }: ToastDemoProps) {
  const toast = useToast()
  return (
    <Button
      variant="outline"
      onClick={() =>
        toast({
          variant,
          timeout: 4000,
          content: (
            <>
              <div className="flex-1">
                <ToastTitle>{title}</ToastTitle>
                {description && <ToastDescription>{description}</ToastDescription>}
              </div>
              {actionLabel && <ToastAction>{actionLabel}</ToastAction>}
              <ToastClose />
            </>
          ),
        })
      }
    >
      Show toast
    </Button>
  )
}

function ToastDemo(props: ToastDemoProps) {
  return (
    <ToastProvider>
      {/* Absolute viewport inside a sized box so docs canvases contain the toast.
          The real app still uses the default fixed viewport on the page. */}
      <div className="relative min-h-96 overflow-hidden">
        <ShowToastButton {...props} />
        <ToastViewport className="absolute right-0 bottom-0 max-h-full" />
      </div>
    </ToastProvider>
  )
}

export const Default: Story = {
  render: () => <ToastDemo title="Profile updated" description="Your changes have been saved." />,
}

export const Success: Story = {
  render: () => (
    <ToastDemo
      variant="success"
      title="Application submitted"
      description="We'll review your application and get back to you within 24 hours."
    />
  ),
  parameters: {
    docs: {
      description: {
        story: 'Green tint for a confirmation.',
      },
    },
  },
}

export const Destructive: Story = {
  render: () => (
    <ToastDemo
      variant="destructive"
      title="Something went wrong"
      description="We could not save your changes. Please try again."
    />
  ),
  parameters: {
    docs: {
      description: { story: 'Red background for a failed operation.' },
    },
  },
}

export const WithAction: Story = {
  render: () => (
    <ToastDemo
      title="Offer removed"
      description="The loan offer has been removed from your list."
      actionLabel="Undo"
    />
  ),
  parameters: {
    docs: {
      description: {
        story: 'Add a ToastAction when the user should be able to undo or follow up immediately.',
      },
    },
  },
}

export const TitleOnly: Story = {
  render: () => <ToastDemo title="Copied to clipboard" />,
  parameters: {
    docs: {
      description: { story: 'A title alone is enough for a brief confirmation.' },
    },
  },
}

function ShowDismissingToastButton() {
  const toast = useToast()
  return (
    <Button
      variant="outline"
      onClick={() =>
        toast({
          content: (dismiss) => (
            <>
              <div className="flex-1">
                <ToastTitle>Closed day added</ToastTitle>
              </div>
              <ToastAction onClick={dismiss}>Undo</ToastAction>
              <ToastClose />
            </>
          ),
        })
      }
    >
      Show toast
    </Button>
  )
}

export const ActionDismisses: Story = {
  render: () => (
    <ToastProvider>
      <div className="relative min-h-96 overflow-hidden">
        <ShowDismissingToastButton />
        <ToastViewport className="absolute right-0 bottom-0 max-h-full" />
      </div>
    </ToastProvider>
  ),
  parameters: {
    docs: {
      description: {
        story:
          'Pass `content` as a function to get `dismiss`, so an action can close its own toast once it has run.',
      },
    },
  },
}
