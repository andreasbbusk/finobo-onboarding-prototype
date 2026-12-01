import { queryOptions } from '@tanstack/react-query'
import { getConsentsAction, getPersonAction } from './profile.actions'

export const personQueryOptions = () =>
  queryOptions({
    queryKey: ['person'] as const,
    queryFn: () => getPersonAction(),
  })

export const consentsQueryOptions = () =>
  queryOptions({
    queryKey: ['consents'] as const,
    queryFn: () => getConsentsAction(),
  })
