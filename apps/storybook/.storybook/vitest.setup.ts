import * as a11yAddonAnnotations from '@storybook/addon-a11y/preview'
import { setProjectAnnotations } from '@storybook/react-vite'

import * as projectAnnotations from './preview'

// Explicit a11y annotations: without them, axe never runs in the Vitest CLI.
setProjectAnnotations([a11yAddonAnnotations, projectAnnotations])
