/** Canonical brand identity metadata. The single source of truth for company
 * naming and logo alt text across all Finobo apps. */
export interface BrandMetadata {
  companyName: string
  legalName: string
  logoAlt: string
  supportEmail: string
}

export const BRAND = {
  companyName: 'Finobo',
  legalName: 'Finobo ApS',
  logoAlt: 'Finobo logo',
  supportEmail: 'support@finobo.dk',
} satisfies BrandMetadata
