import { X } from 'lucide-react'
import { AnimatePresence, motion, type Transition, type Variants } from 'motion/react'
import {
  type KeyboardEvent,
  type MouseEvent as ReactMouseEvent,
  type ReactNode,
  useEffect,
  useRef,
  useState,
} from 'react'
import { Input, type InputProps } from '../Input/Input'
import { easeOutStrong, settle, softExit } from '../../utils/motion'
import { PENDING_DELAY_MS, useDelayed } from '../../utils/use-delayed'

const quick: Transition = { duration: 0.15, ease: easeOutStrong }

// Opens in place, as the keyboard rises on a phone: a height animation then would relayout every
// frame alongside it. Closing folds the height away, so what sits under the list follows it up.
const listMotion: Variants = {
  hidden: { opacity: 0, y: -4 },
  visible: { opacity: 1, y: 0, transition: quick },
  exit: { opacity: 0, height: 0, transition: softExit },
}

type ForwardedInputProps = Pick<
  InputProps,
  'autoFocus' | 'aria-describedby' | 'placeholder' | 'startAdornment' | 'hasError'
>

export interface ComboboxProps<T> extends ForwardedInputProps {
  id: string
  labelledBy: string
  clearLabel: string
  inputValue: string
  onInputValueChange: (value: string) => void
  items: readonly T[]
  itemKey: (item: T) => string
  renderItem: (item: T) => ReactNode
  onSelect: (item: T) => void
  loading?: boolean
  loadingFallback?: ReactNode
  pending?: boolean
  pendingFallback?: ReactNode
  statusMessage?: string
  /** Shown above the rows, inside the list. */
  listNote?: ReactNode
  onEscape?: () => void
}

export function Combobox<T>({
  id,
  labelledBy,
  clearLabel,
  inputValue,
  onInputValueChange,
  items,
  itemKey,
  renderItem,
  onSelect,
  loading,
  loadingFallback,
  pending,
  pendingFallback,
  statusMessage,
  listNote,
  onEscape,
  ...inputProps
}: ComboboxProps<T>) {
  const [open, setOpen] = useState(false)
  const [activeKey, setActiveKey] = useState<string | null>(null)
  const [pickedKey, setPickedKey] = useState<string | null>(null)
  const inputRef = useRef<HTMLInputElement>(null)
  const rootRef = useRef<HTMLDivElement>(null)

  useEffect(() => {
    if (!open) return
    function onClick(event: MouseEvent) {
      if (event.target instanceof Node && !rootRef.current?.contains(event.target)) setOpen(false)
    }
    document.addEventListener('click', onClick)
    return () => document.removeEventListener('click', onClick)
  }, [open])

  const keys = items.map(itemKey)
  const hasItems = keys.length > 0
  const highlighted = pending ? pickedKey : open ? activeKey : null
  const active = highlighted && keys.includes(highlighted) ? highlighted : null
  const pendingShown = useDelayed(pending === true, PENDING_DELAY_MS)
  const listVisible = pending === true || (open && (hasItems || loading === true))
  const listboxId = listVisible && hasItems ? `${id}-listbox` : undefined
  const optionId = (index: number) => `${id}-option-${index}`

  function change(value: string) {
    onInputValueChange(value)
    setOpen(true)
    setActiveKey(null)
  }

  function select(item: T) {
    if (pending) return
    setPickedKey(itemKey(item))
    setOpen(false)
    onSelect(item)
  }

  function onKeyDown(event: KeyboardEvent<HTMLInputElement>) {
    // An IME owns its keys while composing; Safari sends the committing Enter with isComposing false, hence 229.
    if (event.nativeEvent.isComposing || event.keyCode === 229) return
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault()
      const delta = event.key === 'ArrowDown' ? 1 : -1
      const index = active ? keys.indexOf(active) : delta === 1 ? -1 : 0
      const nextIndex = (index + delta + keys.length) % keys.length
      const next = keys[nextIndex] ?? null
      setOpen(true)
      setActiveKey(next)
      if (next) document.getElementById(optionId(nextIndex))?.scrollIntoView?.({ block: 'nearest' })
      return
    }
    // With one current suggestion showing, Enter means it; a stale list or several wait for a pick.
    const only = open && loading !== true && items.length === 1 ? items[0] : undefined
    const item = active ? items[keys.indexOf(active)] : only
    if (event.key === 'Enter' && item !== undefined) {
      event.preventDefault()
      select(item)
    } else if (event.key === 'Escape' && (listVisible || onEscape)) {
      event.preventDefault()
      setOpen(false)
      onEscape?.()
    }
  }

  return (
    <div ref={rootRef}>
      <div className="relative">
        <Input
          {...inputProps}
          ref={inputRef}
          id={id}
          role="combobox"
          aria-expanded={listboxId !== undefined}
          aria-controls={listboxId}
          aria-autocomplete="list"
          aria-activedescendant={active ? optionId(keys.indexOf(active)) : undefined}
          autoComplete="off"
          enterKeyHint="search"
          spellCheck={false}
          className="pr-12"
          value={inputValue}
          onChange={(event) => change(event.target.value)}
          onKeyDown={onKeyDown}
          onFocus={() => setOpen(true)}
          onBlur={(event) => {
            if (event.relatedTarget) setOpen(false)
          }}
        />
        <AnimatePresence initial={false}>
          {inputValue ? (
            <motion.button
              key="clear"
              type="button"
              aria-label={clearLabel}
              onMouseDown={(event: ReactMouseEvent) => event.preventDefault()}
              onClick={() => {
                change('')
                inputRef.current?.focus()
              }}
              className="absolute top-1/2 right-0.5 flex size-11 -translate-y-1/2 cursor-pointer items-center justify-center rounded-pill text-muted-foreground transition-colors duration-150 hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
              initial={{ opacity: 0, scale: 0.8 }}
              animate={{ opacity: 1, scale: 1, transition: quick }}
              exit={{ opacity: 0, scale: 0.8, transition: softExit }}
            >
              <X size={16} strokeWidth={1.5} aria-hidden />
            </motion.button>
          ) : null}
        </AnimatePresence>
      </div>

      <AnimatePresence initial={false}>
        {listVisible ? (
          <motion.div
            key="list"
            className="-mx-4 -mb-6 overflow-hidden px-4 pb-6"
            initial="hidden"
            animate="visible"
            exit="exit"
            variants={listMotion}
          >
            <div className="pt-3.5">
              <div className="overflow-hidden rounded-2xl border border-input bg-card shadow-card">
                <AnimatePresence mode="popLayout" initial={false}>
                  <motion.div
                    key={hasItems ? 'items' : 'loading'}
                    initial={{ opacity: 0 }}
                    animate={{ opacity: 1, transition: settle }}
                    exit={{ opacity: 0, transition: softExit }}
                  >
                    {hasItems ? listNote : null}
                    {hasItems ? (
                      <ul
                        id={listboxId}
                        role="listbox"
                        aria-labelledby={labelledBy}
                        onMouseLeave={() => setActiveKey(null)}
                        className="flex flex-col p-1"
                      >
                        {items.map((item, index) => {
                          const key = itemKey(item)
                          return (
                            <li
                              key={key}
                              id={optionId(index)}
                              role="option"
                              aria-selected={key === active}
                              onMouseMove={() => setActiveKey(key)}
                              onMouseDown={(event) => event.preventDefault()}
                              onClick={() => select(item)}
                              className="group flex min-h-touch cursor-pointer items-center gap-2 rounded-sm px-2 py-1.5 text-sm text-foreground first:rounded-t-xl last:rounded-b-xl aria-selected:bg-accent aria-selected:text-accent-foreground"
                            >
                              {renderItem(item)}
                              {pendingShown && key === pickedKey ? (
                                <span className="ml-auto shrink-0">{pendingFallback}</span>
                              ) : null}
                            </li>
                          )
                        })}
                      </ul>
                    ) : (
                      <div aria-hidden className="flex flex-col p-1">
                        {loadingFallback}
                      </div>
                    )}
                  </motion.div>
                </AnimatePresence>
              </div>
            </div>
          </motion.div>
        ) : null}
      </AnimatePresence>

      <p role="status" className="sr-only">
        {open ? statusMessage : null}
      </p>
    </div>
  )
}
