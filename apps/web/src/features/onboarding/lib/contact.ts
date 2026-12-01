import type {
  Attribution,
  BookMeetingRequest,
  ContactConsentInput,
  VerifyOtpLead,
} from '@finobo/api-contracts/generated/client'
import {
  ContactInput,
  SendOtpRequest,
  verifyOtpRequestCodeMax,
} from '@finobo/api-contracts/generated/zod'
import { DANISH_PHONE_E164_REGEX, normalizeDanishPhone } from '@finobo/api-contracts/shared'
import { z } from 'zod'

export const SMS_CODE_LENGTH = verifyOtpRequestCodeMax

export const contactDraftSchema = z.object({
  firstName: z.string(),
  lastName: z.string(),
  email: z.string(),
  consent: z.boolean(),
  /** The local number as typed, spaces allowed; see localPhoneDigits. Normalize before sending. */
  phone: z.string(),
})

export type ContactDraft = z.infer<typeof contactDraftSchema>

export const BLANK_CONTACT: ContactDraft = {
  firstName: '',
  lastName: '',
  email: '',
  consent: false,
  phone: '',
}

const verifiedPhoneSchema = SendOtpRequest.shape.phone

/**
 * Keeps typed input to 8 local digits; spaces stay, since every send normalizes. A pasted
 * or autofilled number with +45, 0045 or 45 collapses to its 8 digits; input starting
 * with + or 0 is left for validation.
 */
export function localPhoneDigits(input: string) {
  const e164 = normalizeDanishPhone(input)
  const prefixed = input.replace(/\D/g, '').length > 8
  if (prefixed && DANISH_PHONE_E164_REGEX.test(e164)) return e164.slice(3)
  if (/^\s*[+0]/.test(input)) return input
  let digits = 0
  return input.replace(/[^\d ]/g, '').replace(/\d/g, (d) => (++digits > 8 ? '' : d))
}

export function isPhoneValid(phone: string) {
  return verifiedPhoneSchema.safeParse(normalizeDanishPhone(phone)).success
}

export const phoneProofSchema = z.discriminatedUnion('status', [
  z.object({ status: z.literal('none') }),
  z.object({ status: z.literal('sent'), phone: verifiedPhoneSchema, expiresAt: z.number() }),
  z.object({ status: z.literal('verified'), phone: verifiedPhoneSchema, expiresAt: z.number() }),
])

/** The server's SMS state as the client last saw it: a code sent, or the number it proved. */
export type PhoneProof = z.infer<typeof phoneProofSchema>

/** Epoch ms for an API lifetime in seconds. */
export function expiresAt(expiresInSeconds: number) {
  return Date.now() + expiresInSeconds * 1000
}

/** Whether the SMS code proved the number now in the form, and the proof cookie still lives. */
export function isPhoneVerified(contact: ContactDraft, proof: PhoneProof, now = Date.now()) {
  return (
    proof.status === 'verified' &&
    proof.phone === normalizeDanishPhone(contact.phone) &&
    proof.expiresAt > now
  )
}

/** Whether a code went to the number now in the form. Expired still counts: the view offers a resend. */
export function isCodePending(contact: ContactDraft, proof: PhoneProof) {
  return proof.status === 'sent' && proof.phone === normalizeDanishPhone(contact.phone)
}

export function isCodeExpired(proof: PhoneProof, now = Date.now()) {
  return proof.status === 'sent' && proof.expiresAt <= now
}

/** `+4512345678` as `+45 12 34 56 78`, with no-break spaces so the number never wraps. */
export function formatPhone(e164: string) {
  const pairs = e164.slice(3).match(/\d{2}/g) ?? []
  return [e164.slice(0, 3), ...pairs].join('\u00a0')
}

type NameField = 'firstName' | 'lastName' | 'email' | 'consent'

const nameSchema = ContactInput.pick({ firstName: true, lastName: true, email: true })

export function trimmedName({ firstName, lastName, email }: ContactDraft) {
  return { firstName: firstName.trim(), lastName: lastName.trim(), email: email.trim() }
}

/** The name view's fields that keep it from continuing, in form order. */
export function nameGaps(contact: ContactDraft): NameField[] {
  const parsed = nameSchema.safeParse(trimmedName(contact))
  const fields: NameField[] = ['firstName', 'lastName', 'email']
  const invalid = fields.filter((field) => parsed.error?.issues.some((i) => i.path[0] === field))
  return contact.consent ? invalid : [...invalid, 'consent']
}

/**
 * The consent decisions the contact step took, sent with the lead and with the calculation.
 *
 * The one Paper checkbox grants both, as the old onboarding did (PLAT-557, MMM). Flagged for legal
 * to confirm one checkbox may carry marketing consent; the calculation reaches HubSpot only with it.
 */
export const CONTACT_CONSENTS: ContactConsentInput[] = [
  { consentType: 'customer_service_communication', granted: true },
  { consentType: 'marketing_information', granted: true },
]

export function toLead(contact: ContactDraft, attribution: Attribution): VerifyOtpLead {
  return { contact: { ...trimmedName(contact), consents: CONTACT_CONSENTS }, attribution }
}

export function toMeetingRequest(contact: ContactDraft, startsAt: string): BookMeetingRequest {
  return { ...trimmedName(contact), startsAt, consents: CONTACT_CONSENTS }
}
