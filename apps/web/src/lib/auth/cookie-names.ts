/**
 * Session cookie names. Plain module so request middleware and server fns can
 * share the same constants without pulling in Start server APIs.
 */
export const ACCESS_TOKEN_COOKIE = 'finobo_at'
export const REFRESH_TOKEN_COOKIE = 'finobo_rt'

/** The open email change's flow id; web-only and httpOnly. */
export const EMAIL_CHANGE_COOKIE = 'finobo_ec'

/** How long the flow id is kept, a little past the code's own validity. */
export const EMAIL_CHANGE_COOKIE_MAX_AGE_SECONDS = 20 * 60

/** The open registration's flow id; web-only, the API reads it from the confirm body. */
export const SIGNUP_COOKIE = 'finobo_su'

/** How long the flow id is kept, a little past the registration's own fifteen minutes. */
export const SIGNUP_COOKIE_MAX_AGE_SECONDS = 20 * 60

/** The open password reset's flow id; httpOnly so only the browser that started it can spend it. */
export const PASSWORD_RESET_COOKIE = 'finobo_pr'

/** How long the flow id is kept, a little past the reset's own fifteen minutes. */
export const PASSWORD_RESET_COOKIE_MAX_AGE_SECONDS = 20 * 60

/** How long the browser keeps the refresh-token cookie (Set-Cookie `Max-Age`, in seconds). */
const SECONDS_PER_DAY = 60 * 60 * 24
export const REFRESH_TOKEN_COOKIE_MAX_AGE_SECONDS = 30 * SECONDS_PER_DAY // 2_592_000 s = 30 days
