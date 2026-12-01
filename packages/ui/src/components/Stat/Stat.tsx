import type * as React from 'react'
import { cn } from '../../utils/cn'

/** Stat — display a key metric or value with optional label and trend. */

export interface StatProps extends React.HTMLAttributes<HTMLDivElement> {
  label: string
  value: React.ReactNode
  /** Optional trend: positive = sage (done). Negative = destructive, never coral. */
  trend?: { label: string; positive: boolean }
  description?: string
}

function Stat({ className, label, value, trend, description, ...props }: StatProps) {
  return (
    <div className={cn('flex flex-col gap-1', className)} {...props}>
      <p className="text-xs font-semibold text-muted-foreground">{label}</p>
      <p className="font-heading font-bold text-h2 text-foreground leading-none tabular-nums">
        {value}
      </p>
      {trend && (
        <p className="flex items-center gap-1 text-xs font-semibold">
          {/* Direction is carried by the arrow as well as the colour, so the
              trend still reads without colour vision (WCAG 1.4.1). */}
          <span aria-hidden="true" className={trend.positive ? 'text-success' : 'text-destructive'}>
            {trend.positive ? '▲' : '▼'}
          </span>
          <span className={trend.positive ? 'text-success' : 'text-destructive'}>
            {trend.label}
          </span>
        </p>
      )}
      {description && <p className="text-xs text-foreground">{description}</p>}
    </div>
  )
}

export { Stat }
