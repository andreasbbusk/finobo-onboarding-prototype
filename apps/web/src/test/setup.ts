import './memory-session-storage'

import { vi } from 'vitest'

vi.mock('@tanstack/react-start/server', () => ({
  getRequestHeader: vi.fn(),
  getCookie: vi.fn(),
  setCookie: vi.fn(),
  deleteCookie: vi.fn(),
}))
