import { queryOptions } from '@tanstack/react-query'
import { getDashboardDataAction } from './dashboard.actions'

export const dashboardQueryOptions = () =>
  queryOptions({
    queryKey: ['dashboard'] as const,
    queryFn: () => getDashboardDataAction(),
  })
