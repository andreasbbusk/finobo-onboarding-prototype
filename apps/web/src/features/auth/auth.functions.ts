import { login, me, type AuthUser } from '@finobo/api-contracts/generated/client'
import {
  ConfirmEmailChangeRequest,
  ConfirmPasswordResetRequest,
  ConfirmPhoneChangeRequest,
  ForgotPasswordRequest,
  LoginRequest,
  SignUpRequest,
  UpdateEmailRequest,
  UpdatePhoneRequest,
} from '@finobo/api-contracts/generated/zod'
import {
  confirmSignUpFormSchema,
  updatePasswordRequestSchema,
} from '@finobo/api-contracts/overlays'
import type { ApiErrorCode } from '@finobo/api-contracts/shared'
import { ApiError } from '@finobo/api-contracts/client'
import { createServerFn } from '@tanstack/react-start'

import { mapApiError, type MutationResult } from '~/lib/api/action-result'
import { setSessionCookies } from '~/lib/auth/session'
import { verifySession } from '~/lib/auth/verify-session'

import {
  confirmCurrentEmail as confirmCurrent,
  confirmNewEmail,
  startEmailChange,
} from './auth.email-change'
import { changePassword } from './auth.password'
import { confirmPhoneChange as confirmPhone, startPhoneChange } from './auth.phone'
import { confirmRegistration, resendRegistration, startRegistration } from './auth.registration'
import { confirmPasswordReset as confirmReset, startPasswordReset } from './auth.reset'
import { signOutDevice } from './auth.signout'
import { AUTH_ERROR, type AuthErrorCode } from './lib/auth-error-codes'

type AuthActionResult = MutationResult<AuthErrorCode> & {
  user?: AuthUser
}

const AUTH_API_ERRORS: Partial<Record<ApiErrorCode | 'error', AuthErrorCode>> = {
  too_many_requests: AUTH_ERROR.RATE_LIMITED,
  bad_gateway: AUTH_ERROR.SERVICE_UNAVAILABLE,
}

function toError(
  error: unknown,
  fallback: AuthErrorCode,
  overrides?: Partial<Record<ApiErrorCode | 'error', AuthErrorCode>>,
): AuthActionResult {
  if (!(error instanceof ApiError)) throw error
  return { error: mapApiError(error, fallback, { ...AUTH_API_ERRORS, ...overrides }) }
}

export const getUser = createServerFn({ method: 'GET' }).handler(async () => {
  try {
    const { user } = await me()
    return user
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) {
      return null
    }
    throw error
  }
})

export const signInWithPassword = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => LoginRequest.parse(raw))
  .handler(async ({ data }): Promise<AuthActionResult> => {
    try {
      const { user, session } = await login(data)
      setSessionCookies(session)
      return { error: null, user }
    } catch (error) {
      return toError(error, AUTH_ERROR.GENERIC, { unauthorized: AUTH_ERROR.INVALID_CREDENTIALS })
    }
  })

// The flow id is held server-side, so the confirm step names none.
export const signUp = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => SignUpRequest.parse(raw))
  .handler(async ({ data }): Promise<AuthActionResult> => startRegistration(data))

export const confirmSignUp = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => confirmSignUpFormSchema.parse(raw))
  .handler(async ({ data }): Promise<AuthActionResult> => confirmRegistration(data))

// 202 for every address, so neither this handler nor the browser learns whether it has an account.
export const forgotPassword = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => ForgotPasswordRequest.parse(raw))
  .handler(async ({ data }): Promise<AuthActionResult> => startPasswordReset(data))

export const confirmPasswordReset = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => ConfirmPasswordResetRequest.omit({ flowId: true }).parse(raw))
  .handler(async ({ data }): Promise<AuthActionResult> => confirmReset(data))

export const signOut = createServerFn({ method: 'POST' }).handler(async () => signOutDevice())

export const updateEmail = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => UpdateEmailRequest.parse(raw))
  .handler(async ({ data }): Promise<AuthActionResult> => {
    await verifySession()

    return startEmailChange(data)
  })

export const confirmCurrentEmail = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => ConfirmEmailChangeRequest.omit({ flowId: true }).parse(raw))
  .handler(async ({ data }): Promise<AuthActionResult> => {
    await verifySession()

    return confirmCurrent(data)
  })

export const confirmEmailChange = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => ConfirmEmailChangeRequest.omit({ flowId: true }).parse(raw))
  .handler(async ({ data }): Promise<AuthActionResult> => {
    await verifySession()

    return confirmNewEmail(data)
  })

// The flow id goes back to the browser: it is useless without the code texted to the new number.
export const updatePhone = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => UpdatePhoneRequest.parse(raw))
  .handler(async ({ data }) => {
    await verifySession()
    return startPhoneChange(data)
  })

export const confirmPhoneChange = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => ConfirmPhoneChangeRequest.parse(raw))
  .handler(async ({ data }) => {
    await verifySession()
    return confirmPhone(data)
  })

// No session gate: none exists until the code comes back; the cookie's flow id names the registration.
export const verifyEmail = createServerFn({ method: 'POST' }).handler(
  async (): Promise<AuthActionResult> => resendRegistration(),
)

export const updatePassword = createServerFn({ method: 'POST' })
  .validator((raw: unknown) => updatePasswordRequestSchema.parse(raw))
  .handler(async ({ data }): Promise<AuthActionResult> => {
    await verifySession()

    return changePassword(data)
  })
