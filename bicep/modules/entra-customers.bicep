// The customer tenant each environment trusts. Imported by api.bicep and entra-mail-router.bicep so the two
// cannot name different tenants. No resources: a tenant is created by hand (docs/setup/entra-tenant-setup.md).

type EntraCustomerTenant = {
  instance: string
  tenantId: string
  clientId: string
  domain: string
  nativeClientId: string
}

type EntraCustomerTenantByEnvironment = {
  dev: EntraCustomerTenant
  staging: EntraCustomerTenant
  prod: EntraCustomerTenant
}

@export()
@description('clientId and nativeClientId are the API\'s two registrations.')
var entraCustomers EntraCustomerTenantByEnvironment = {
  dev: {
    instance: 'https://finobocustomersdev.ciamlogin.com/'
    tenantId: '79ec13bb-1404-4534-974b-c2770957ec00'
    clientId: '7f8ceb95-16e8-45b3-9328-e78980664fe6'
    domain: 'finobocustomersdev.onmicrosoft.com'
    nativeClientId: '07f4d424-3dd5-48ca-ba7b-61ef2764fa3a'
  }
  staging: {
    instance: 'https://finobocustomersstaging.ciamlogin.com/'
    tenantId: '3e370297-673a-42a0-9656-40ba764a82f3'
    clientId: '9c2d1d2b-5eb3-4b32-8a84-b0e9520a17ba'
    domain: 'finobocustomersstaging.onmicrosoft.com'
    nativeClientId: 'c422ca50-b40a-4b29-9c00-f1b8723d9b4f'
  }
  prod: {
    instance: 'https://finobocustomersprod.ciamlogin.com/'
    tenantId: 'd8892115-3413-4c09-a1c5-07c648544e4b'
    clientId: 'd284e53b-7fbb-4316-a608-c881d5400836'
    domain: 'finobocustomersprod.onmicrosoft.com'
    nativeClientId: 'a4ecff5f-a884-46d0-bfe1-85d271f7f1f4'
  }
}
