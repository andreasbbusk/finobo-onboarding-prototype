#Requires -Version 7
#Requires -Modules Microsoft.Graph.Authentication, Microsoft.Graph.Applications, ExchangeOnlineManagement

<#
.SYNOPSIS
Grants the API's Graph identity the Graph app roles and the Exchange calendar scope meeting booking needs.

.DESCRIPTION
Run by a Global Administrator after platform.bicep has created the identity. It reads before each
write, grants only what is missing and never removes a right, so it can be rerun. The runbook is in
bicep/README.md.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('dev', 'staging', 'prod')]
    [string] $Environment,

    # A direct member of the group, which the final test expects in scope.
    [Parameter(Mandatory)]
    [string] $BookableMailbox,

    # A mailbox outside the group, which the final test expects out of scope.
    [Parameter(Mandatory)]
    [string] $OutsideMailbox
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# The Graph and Exchange commands are module functions, which ignore the preference above. Assigned
# as a new table so the caller's session keeps its own defaults.
$PSDefaultParameterValues = @{ '*:ErrorAction' = 'Stop' }
$InformationPreference = 'Continue'

# Must match graphIdentity in bicep/modules/naming.bicep.
$identityName = "id-$Environment-platform-graph"
# Pinned, since a wrong group would be granted before the final test stops the run. Exchange refuses
# a second scope with the same filter, so environments on one group share its scope.
$consultantGroupId, $scopeName = @{
    dev     = 'b8ce379b-e231-4195-bde1-ff275caa2c2f', 'scope-platform-developers'
    staging = 'b8ce379b-e231-4195-bde1-ff275caa2c2f', 'scope-platform-developers'
    prod    = 'd8dfe8fc-e2d1-47f5-b998-d173e7babcc5', 'scope-platform-customer-consultants'
}[$Environment]
$calendarRole = 'Application Calendars.ReadWrite'
$graphAppRoles = 'GroupMember.ReadBasic.All', 'User.ReadBasic.All', 'ProfilePhoto.Read.All'
$microsoftGraphAppId = '00000003-0000-0000-c000-000000000000'
# The group types Exchange's MemberOfGroup filter can resolve.
$scopeableGroupTypes = 'GroupMailbox', 'MailUniversalSecurityGroup', 'MailUniversalDistributionGroup'

function Get-GraphIdentity {
    $identities = @(Get-MgServicePrincipal -Filter "displayName eq '$identityName'" -All |
            Where-Object ServicePrincipalType -eq 'ManagedIdentity')
    if ($identities.Count -ne 1) {
        throw "Expected one managed identity named $identityName in Entra, found $($identities.Count). Deploy platform.bicep first."
    }
    $identities[0]
}

function Get-ConsultantGroup {
    $group = Get-Recipient -Filter "ExternalDirectoryObjectId -eq '$consultantGroupId'" -RecipientTypeDetails $scopeableGroupTypes
    if (-not $group) {
        throw "Exchange cannot resolve $consultantGroupId as a Microsoft 365 group, a mail-enabled security group or a distribution list, the only group types a MemberOfGroup scope can use."
    }
    $group
}

function Get-MissingGraphAppRole($Identity, $GraphServicePrincipal) {
    $assignedRoleIds = @(Get-MgServicePrincipalAppRoleAssignment -ServicePrincipalId $Identity.Id -All |
            Where-Object ResourceId -eq $GraphServicePrincipal.Id | ForEach-Object AppRoleId)
    $assignedRoleNames = @($GraphServicePrincipal.AppRoles | Where-Object Id -in $assignedRoleIds | ForEach-Object Value)
    # Exchange adds an Entra grant to its scoped one, so an Entra calendar role opens every mailbox.
    $calendarRolesInEntra = @($assignedRoleNames -like 'Calendars.*')
    if ($calendarRolesInEntra) {
        throw "$identityName holds $($calendarRolesInEntra -join ', ') in Entra, which makes the Exchange scope meaningless. Remove it first."
    }
    foreach ($roleName in $graphAppRoles) {
        $role = $GraphServicePrincipal.AppRoles | Where-Object { $_.Value -eq $roleName -and $_.AllowedMemberTypes -contains 'Application' }
        if (-not $role) {
            throw "Microsoft Graph offers no application role named $roleName."
        }
        if ($assignedRoleNames -contains $roleName) {
            Write-Information "Graph: $roleName already granted"
        }
        else {
            $role
        }
    }
}

function Get-ConsultantScope([string] $Filter) {
    $scope = Get-ManagementScope | Where-Object Name -eq $scopeName
    if (-not $scope) {
        return $null
    }
    # Any other filter either repoints the scope, taking access away, or widens it to other mailboxes.
    if ($scope.RecipientFilter -ne $Filter) {
        throw "$scopeName filters on $($scope.RecipientFilter), not on $Filter alone. Every environment on that group shares this scope, so find out why its filter differs before changing it by hand with Set-ManagementScope."
    }
    Write-Information "Exchange: $scopeName already exists"
    $scope
}

function Grant-GraphAppRole($Identity, $GraphServicePrincipal, $Role) {
    New-MgServicePrincipalAppRoleAssignment -ServicePrincipalId $Identity.Id -PrincipalId $Identity.Id -ResourceId $GraphServicePrincipal.Id -AppRoleId $Role.Id | Out-Null
    Write-Information "Graph: granted $($Role.Value)"
}

function Add-ExchangeServicePrincipal($Identity) {
    if (Get-ServicePrincipal | Where-Object AppId -eq $Identity.AppId) {
        Write-Information "Exchange: service principal already registered"
        return
    }
    New-ServicePrincipal -AppId $Identity.AppId -ObjectId $Identity.Id -DisplayName $identityName | Out-Null
    Write-Information "Exchange: registered the service principal"
}

function Add-ConsultantScope([string] $Filter) {
    New-ManagementScope -Name $scopeName -RecipientRestrictionFilter $Filter | Out-Null
    Write-Information "Exchange: created $scopeName"
}

# Test-ServicePrincipalAuthorization is the documented read of an app's grants and their scopes,
# but its answer for an app with none is not documented, so it is asked only once one exists.
function Test-CalendarRoleOnScope($Identity) {
    $calendarAssignments = @(Get-ManagementRoleAssignment -Role $calendarRole | Where-Object RoleAssigneeName -eq $Identity.Id)
    if (-not $calendarAssignments) {
        return $false
    }
    $grants = @(Test-ServicePrincipalAuthorization -Identity $Identity.Id)
    [bool]($grants | Where-Object { $_.RoleName -eq $calendarRole -and $_.AllowedResourceScope -eq $scopeName })
}

function Grant-CalendarRole($Identity) {
    if (Test-CalendarRoleOnScope -Identity $Identity) {
        Write-Information "Exchange: $calendarRole already granted on $scopeName"
        return
    }
    New-ManagementRoleAssignment -App $Identity.Id -Role $calendarRole -CustomResourceScope $scopeName | Out-Null
    Write-Information "Exchange: granted $calendarRole on $scopeName"
}

function Get-MailboxGrant($Identity, [string] $Mailbox) {
    $grants = @(Test-ServicePrincipalAuthorization -Identity $Identity.Id -Resource $Mailbox)
    Write-Information "Exchange: what $identityName may do in $Mailbox"
    $grants | Format-Table InScope, RoleName, AllowedResourceScope, ScopeType | Out-Host
    $grants
}

function Assert-CalendarScope($Identity) {
    $bookableGrants = @(Get-MailboxGrant -Identity $Identity -Mailbox $BookableMailbox)
    $bookableCalendarGrant = $bookableGrants |
        Where-Object { $_.RoleName -eq $calendarRole -and $_.AllowedResourceScope -eq $scopeName -and "$($_.InScope)" -eq 'True' }
    if (-not $bookableCalendarGrant) {
        throw "$BookableMailbox is not in $scopeName for $calendarRole. It must be a direct member of the group."
    }
    $outsideGrants = @(Get-MailboxGrant -Identity $Identity -Mailbox $OutsideMailbox)
    if ($outsideGrants | Where-Object { "$($_.InScope)" -eq 'True' }) {
        throw "$identityName can reach $OutsideMailbox, which is outside the group. The rows above show through which grant."
    }
}

try {
    Connect-MgGraph -Scopes 'Application.Read.All', 'AppRoleAssignment.ReadWrite.All' -NoWelcome
    Connect-ExchangeOnline -ShowBanner:$false

    $identity = Get-GraphIdentity
    $graphServicePrincipal = Get-MgServicePrincipal -Filter "appId eq '$microsoftGraphAppId'"
    $missingGraphRoles = @(Get-MissingGraphAppRole -Identity $identity -GraphServicePrincipal $graphServicePrincipal)
    $group = Get-ConsultantGroup
    # OPATH escapes a quote inside a quoted value by doubling it.
    $groupDn = $group.DistinguishedName -replace "'", "''"
    $scopeFilter = "MemberOfGroup -eq '$groupDn'"
    $scope = Get-ConsultantScope -Filter $scopeFilter

    # Writes start only after every read that can stop the run, so a run stopped by one changes nothing.
    foreach ($role in $missingGraphRoles) {
        Grant-GraphAppRole -Identity $identity -GraphServicePrincipal $graphServicePrincipal -Role $role
    }
    Add-ExchangeServicePrincipal $identity
    if (-not $scope) {
        Add-ConsultantScope -Filter $scopeFilter
    }
    Grant-CalendarRole $identity

    Assert-CalendarScope -Identity $identity
}
finally {
    # A failed disconnect must not replace the error that ended the run.
    Disconnect-ExchangeOnline -Confirm:$false -ErrorAction SilentlyContinue
    Disconnect-MgGraph -ErrorAction SilentlyContinue | Out-Null
}
