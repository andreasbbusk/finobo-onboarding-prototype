import { queryOptions } from '@tanstack/react-query'
import { getUserAction } from './auth.actions'

export const authQueryOptions = () =>
  queryOptions({
    queryKey: ['auth', 'user'] as const,
    queryFn: () => getUserAction(),
    staleTime: 1000 * 30,
  })
