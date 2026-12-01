import { z } from 'zod'

/**
 * Every error code the API can emit. `AppException.Code` (apps/api) and
 * `ApiError.code` are both typed against this enum, so clients branch on the
 * stable code — never on message text. Adding a code here is a contract change:
 * coordinate API + consumers in the same PR.
 */
export const API_ERROR_CODES = [
  'bad_request',
  'unauthorized',
  'forbidden',
  'not_found',
  'conflict',
  'too_many_requests',
  'internal_error',
  'bad_gateway',
  'validation_error',
  'in_progress',
  'not_confirmed',
  'service_unavailable',
  'daily_limit_reached',
] as const

export const apiErrorCodeSchema = z.enum(API_ERROR_CODES)

export type ApiErrorCode = z.infer<typeof apiErrorCodeSchema>

/**
 * Envelope every error response uses. Mirrors the shape the API's central error
 * handler emits, so clients can parse failures off a single contract.
 */
export const apiErrorSchema = z.object({
  error: z.object({
    code: apiErrorCodeSchema,
    message: z.string(),
    details: z.unknown().optional(),
  }),
})

export type ApiError = z.infer<typeof apiErrorSchema>

/**
 * `details` on `PATCH /auth/password`'s 401: which password to sign back in with (D67, D69).
 * The spec declares no error responses, so nothing generated carries it.
 */
export const updatePasswordFailureDetailsSchema = z.object({
  passwordChanged: z.boolean(),
})
