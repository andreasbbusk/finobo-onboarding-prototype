// Public IPv4 addresses per audience, declared once so the firewalls and ingress rules
// cannot drift apart. One address per entry, because Postgres writes a start-equals-end rule for each.
//
// An address here only gets past the network. Key Vault and Postgres still require an Entra
// sign-in (D93). Prod's database also requires an active PIM assignment (D198), which is why
// the address list can stay in place: it never grants a session on its own.

import { EnvironmentName } from 'naming.bicep'

@export()
@description('Developers\' VPN addresses. Reach the web app, API and Key Vault in every environment, and Postgres in every environment. Prod still requires an active PIM assignment (D198).')
var developerIpAddresses string[] = [
  '9.205.161.246'
]

@export()
@description('Other divisions\' VPN addresses. Reach the web app only.')
var testerIpAddresses string[] = []

// From https://knowledge.digicert.com/alerts/ip-address-domain-validation on 2026-10-13. DigiCert adds
// addresses without notice and nothing warns before a certificate expires: when a renewal fails, add
// the new address and re-run the release (D188). Not exported, so only the guard below adds them.
var digicertValidationIpAddresses string[] = [
  '52.78.185.62'
  '52.197.215.146'
  '216.168.249.9'
  '216.168.240.4'
  '216.168.247.9'
  '202.65.16.4'
  '54.185.245.130'
  '13.58.90.0'
  '52.17.48.104'
  '18.193.239.14'
  '54.227.165.213'
  '54.241.89.140'
]

@description('Each address as the single-address CIDR range an ingress rule takes.')
func ipAddressRanges(ipAddresses string[]) string[] => map(ipAddresses, ipAddress => '${ipAddress}/32')

@export()
@description('An app\'s ingress allowlist, the same in every environment. Prod\'s web app does not call it and is public (D197). Zero rules admit every caller, so an empty list fails the deploy. An app with a managed certificate also admits DigiCert, which issues and renews it.')
func ingressIpAddressRanges(
  environmentName EnvironmentName,
  ipAddresses string[],
  appName string,
  hasManagedCertificate bool
) string[] =>
  empty(ipAddresses)
    ? fail('${appName} has no addresses in modules/allowed-ip-addresses.bicep, which would open it to every caller in ${environmentName}')
    : ipAddressRanges(hasManagedCertificate ? union(ipAddresses, digicertValidationIpAddresses) : ipAddresses)
