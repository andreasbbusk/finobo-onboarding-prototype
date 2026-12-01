import type { DashboardStatsResponse } from '@finobo/api-contracts/generated/client'
import { Card, CardContent, CardHeader, CardTitle, Skeleton, Stat } from '@finobo/ui'
import { useSuspenseQuery } from '@tanstack/react-query'
import { lazy, Suspense } from 'react'
import { dashboardQueryOptions } from '../dashboard.queries'

const TrendChart = lazy(() => import('./TrendChart').then((mod) => ({ default: mod.TrendChart })))

// PLAT-363 replaced the four hard-coded stats with four real per-person figures and
// moved formatting off the wire. This file follows the new shape only as far as
// compiling and rendering it; the labels are still hard-coded English and the
// numbers still use the platform default locale, because slice 12 is what rewires
// this feature (D85 names this file and TrendChart), and how the labels and the
// figures are localised is not decided there.
const STATS: ReadonlyArray<{ key: keyof DashboardStatsResponse; label: string }> = [
  { key: 'total_debt', label: 'Total debt' },
  { key: 'avg_interest_rate', label: 'Average interest rate' },
  { key: 'property_value', label: 'Property value' },
  { key: 'ltv', label: 'Loan to value' },
]

/** An absent source reads as absent rather than as zero — see `dashboardStatsSchema`. */
function readable(value: number | null): string {
  return value === null ? '—' : value.toLocaleString()
}

export function Dashboard() {
  const { data } = useSuspenseQuery(dashboardQueryOptions())

  return (
    <div className="space-y-8">
      <header>
        <h1 className="text-2xl font-bold">Dashboard</h1>
        <p className="text-muted-foreground">A quick look at your finances.</p>
      </header>

      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        {STATS.map(({ key, label }) => (
          <Card key={key}>
            <CardContent className="pt-6">
              <Stat label={label} value={readable(data.stats[key])} />
            </CardContent>
          </Card>
        ))}
      </div>

      <Card>
        <CardHeader>
          <CardTitle>Property value over time</CardTitle>
        </CardHeader>
        <CardContent>
          <Suspense fallback={<Skeleton className="aspect-video max-h-80 min-h-56 w-full" />}>
            <TrendChart data={data.valuations} />
          </Suspense>
        </CardContent>
      </Card>
    </div>
  )
}
