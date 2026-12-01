const records = new Map<string, string>()

const memorySessionStorage: Storage = {
  getItem: (key) => records.get(key) ?? null,
  setItem: (key, value) => {
    records.set(key, value)
  },
  removeItem: (key) => {
    records.delete(key)
  },
  clear: () => {
    records.clear()
  },
  key: (index) => [...records.keys()][index] ?? null,
  get length() {
    return records.size
  },
}

Object.defineProperty(globalThis, 'sessionStorage', {
  configurable: true,
  value: memorySessionStorage,
})
