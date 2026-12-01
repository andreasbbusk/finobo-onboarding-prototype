/** The per-journey identity. One sequence number from the fake derives every field the API keys a limit or row on. */

export interface Customer {
  firstName: string
  lastName: string
  email: string
  /** The eight digits the customer types; the first is 2, so it is a valid Danish mobile number. */
  phone: string
  /** The same number as inMobile receives it. */
  msisdn: string
  /** Sent as the only `x-forwarded-for` entry on every browser request, so the web forwards it. */
  ip: string
}

/** `seq` stays below 10,000,000, which is what the seven phone digits hold. */
export function customerFor(seq: number): Customer {
  const phone = `2${String(seq).padStart(7, '0')}`
  return {
    firstName: 'E2e',
    lastName: `Kunde ${seq}`,
    email: `e2e-${seq}@example.com`,
    phone,
    msisdn: `45${phone}`,
    ip: `10.${(seq >> 16) & 255}.${(seq >> 8) & 255}.${seq & 255}`,
  }
}
