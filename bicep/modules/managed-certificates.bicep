// A container app's custom hostname and its free managed certificate. One copy for every app, so
// the router, the API and the web app cannot bind a hostname in different ways.

@description('The complete set the containerApps contract enumerates.')
type CustomDomainBindingType = 'Auto' | 'Disabled' | 'SniEnabled'

@export()
@description('A custom hostname on the ingress, in the containerApps contract\'s shape.')
type CustomDomain = {
  name: string
  bindingType: CustomDomainBindingType

  @description('A certificate in the app\'s environment. SniEnabled needs one.')
  certificateId: string?
}

@export()
@description('A free managed certificate for one of the app\'s custom hostnames.')
type ManagedCertificate = {
  @description('The certificate\'s name inside the Container Apps environment.')
  name: string

  hostname: string
}

@export()
@description('One deployment of a container app.')
type ContainerAppPass = {
  customDomains: CustomDomain[]
  managedCertificates: ManagedCertificate[]
}

func boundCustomDomains(customHostname string, managedEnvironmentId string, certificateName string) CustomDomain[] => [
  {
    name: customHostname
    bindingType: 'SniEnabled'
    certificateId: '${managedEnvironmentId}/managedCertificates/${certificateName}'
  }
]

// Container Apps issues a certificate only for a hostname an app carries, so a first bind deploys
// twice: unbound, then bound. A hostname already bound is never unbound, which would take TLS off it.
@export()
@description('The deployments of an app, in order, that leave it serving its custom hostname. A blank hostname deploys once, with none.')
func containerAppPasses(
  customHostname string,
  certificateBoundHostnames string[],
  managedEnvironmentId string,
  certificateName string
) ContainerAppPass[] =>
  empty(customHostname)
    ? [{ customDomains: [], managedCertificates: [] }]
    : contains(certificateBoundHostnames, customHostname)
        ? [
            {
              customDomains: boundCustomDomains(customHostname, managedEnvironmentId, certificateName)
              managedCertificates: []
            }
          ]
        : [
            {
              customDomains: [{ name: customHostname, bindingType: 'Disabled' }]
              managedCertificates: [{ name: certificateName, hostname: customHostname }]
            }
            {
              customDomains: boundCustomDomains(customHostname, managedEnvironmentId, certificateName)
              managedCertificates: []
            }
          ]

param managedEnvironmentId string
param location string
param tags object
param managedCertificates ManagedCertificate[]

@description('The complete set the managedCertificates contract enumerates.')
type DomainControlValidation = 'CNAME' | 'HTTP' | 'TXT'

// CNAME is the method for a subdomain; an apex domain would need HTTP.
var domainControlValidation DomainControlValidation = 'CNAME'

resource managedEnvironment 'Microsoft.App/managedEnvironments@2026-01-01' existing = {
  name: last(split(managedEnvironmentId, '/'))
}

resource issuedCertificates 'Microsoft.App/managedEnvironments/managedCertificates@2026-01-01' = [
  for certificate in managedCertificates: {
    parent: managedEnvironment
    name: certificate.name
    location: location
    tags: tags
    properties: {
      subjectName: certificate.hostname
      domainControlValidation: domainControlValidation
    }
  }
]
