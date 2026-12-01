import '@testing-library/jest-dom'

// jsdom does not implement the Pointer Capture API used by Base UI
window.Element.prototype.hasPointerCapture = vi.fn().mockReturnValue(false)
window.Element.prototype.setPointerCapture = vi.fn()
window.Element.prototype.releasePointerCapture = vi.fn()

class ResizeObserverMock {
  observe() {}
  unobserve() {}
  disconnect() {}
}

window.ResizeObserver = ResizeObserverMock
