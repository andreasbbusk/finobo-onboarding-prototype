import { colors } from '@finobo/tokens'
import type { Preview } from '@storybook/react-vite'
import { MotionConfig } from 'motion/react'
import '../src/styles/global.css'

const preview: Preview = {
  // Motion ignores prefers-reduced-motion unless told to follow it, as the app root does.
  decorators: [
    (Story) => (
      <MotionConfig reducedMotion="user">
        <Story />
      </MotionConfig>
    ),
  ],
  parameters: {
    // Alphabetical order buries Foundations under Feedback. Read the system
    // first, then the components. Unlisted groups fall to the bottom.
    options: {
      storySort: {
        order: [
          'Finobo',
          ['Introduction'],
          'Foundations',
          ['Brand', 'Colors', 'Typography', 'Shape', 'Icon'],
          'Form Primitives',
          'Layout & Surfaces',
          'Data Display',
          'Feedback',
          'Overlays',
        ],
      },
    },
    controls: { matchers: { color: /(background|color)$/i, date: /date/i } },
    backgrounds: {
      options: {
        finobo: { name: 'finobo', value: colors.cream },
        white: { name: 'white', value: colors.white },
        dark: { name: 'dark', value: colors.ink },
      },
    },
    a11y: {
      test: 'error',
      config: {
        // Stories are fragments, not pages — axe's region rule is a false fail here.
        rules: [{ id: 'region', enabled: false }],
      },
    },
  },

  initialGlobals: {
    backgrounds: {
      value: 'white',
    },
  },
}

export default preview
