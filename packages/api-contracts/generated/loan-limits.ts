/**
 * Generated from ../../apps/api/openapi.json by scripts/emit-loan-limits.ts.
 * Do not edit manually — the next generation overwrites this file.
 */

/** Most loans of each category a request may carry, as `x-max-loans-per-category` publishes them. */
export const MAX_LOANS_PER_CATEGORY = {
  banklaan: 2,
  car: 2,
  consumer: 2,
  family: 2,
  realkredit: 3,
  student: 2,
} as const
