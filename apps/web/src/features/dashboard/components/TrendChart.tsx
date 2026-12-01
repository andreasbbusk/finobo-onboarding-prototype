import type { PropertyValuationResponse } from '@finobo/api-contracts/generated/client'
import { useSyncExternalStore } from 'react'
import {
  CartesianGrid,
  Line,
  LineChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts'

const CHART_MARGIN = { top: 8, right: 8, bottom: 0, left: 8 } as const
const TOOLTIP_CONTENT_STYLE = {
  borderRadius: 'var(--radius-md)',
  border: '1px solid var(--color-border)',
} as const
const ACTIVE_DOT = { r: 5 } as const
const REDUCED_MOTION_QUERY = '(prefers-reduced-motion: reduce)'

function usePrefersReducedMotion(): boolean {
  return useSyncExternalStore(
    (onChange) => {
      const mq = window.matchMedia(REDUCED_MOTION_QUERY)
      mq.addEventListener('change', onChange)
      return () => mq.removeEventListener('change', onChange)
    },
    () => window.matchMedia(REDUCED_MOTION_QUERY).matches,
    () => false,
  )
}

export function TrendChart({ data }: { data: PropertyValuationResponse[] }) {
  const reducedMotion = usePrefersReducedMotion()

  return (
    <div className="aspect-video max-h-80 min-h-56 w-full">
      <ResponsiveContainer width="100%" height="100%">
        <LineChart data={data} margin={CHART_MARGIN}>
          <CartesianGrid strokeDasharray="3 3" stroke="var(--color-border)" />
          <XAxis
            dataKey="created_at"
            tickFormatter={(timestamp: string) => timestamp.slice(0, 10)}
            tickLine={false}
            axisLine={false}
            stroke="var(--color-muted-foreground)"
            fontSize={12}
          />
          <YAxis
            tickLine={false}
            axisLine={false}
            stroke="var(--color-muted-foreground)"
            fontSize={12}
            width={48}
            tickFormatter={(v: number) => `${Math.round(v / 1000)}k`}
          />
          <Tooltip contentStyle={TOOLTIP_CONTENT_STYLE} />
          <Line
            type="monotone"
            dataKey="value"
            stroke="var(--color-primary)"
            strokeWidth={2}
            dot={false}
            activeDot={ACTIVE_DOT}
            isAnimationActive={!reducedMotion}
          />
        </LineChart>
      </ResponsiveContainer>
    </div>
  )
}
