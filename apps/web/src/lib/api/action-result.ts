import type { ApiErrorCode } from '@finobo/api-contracts/shared'
import { ApiError } from '@finobo/api-contracts/client'

/**
 * Shared server-fn result shapes (see apps/web/src/features/AGENTS.md — handlers return
 * stable feature error codes, never raw strings). This module is server-only
 * (it imports ApiError); feature `lib/errors.ts` files stay client-safe.
 */
export type ActionResult<T, C extends string> = { data: T; error: null } | { data: null; error: C }

/** Mutation-only variant — no payload, just success or a feature error code. */
export type MutationResult<C extends string> = { error: C | null }

/**
 * Resolve a caught error to a feature error code via the typed `ApiError.code`
 * (never message text). Non-ApiError values map to the fallback — callers that
 * want unexpected errors to stay loud rethrow before calling this.
 */
export function mapApiError<C extends string>(
  error: unknown,
  fallback: C,
  table: Partial<Record<ApiErrorCode | 'error', C>>,
): C {
  if (error instanceof ApiError) return table[error.code] ?? fallback
  return fallback
}
