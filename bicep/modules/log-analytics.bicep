param name string
param location string
param tags object

@description('The API container app whose console lines `ApiLogs` returns.')
param apiContainerAppName string

@description('Retention beyond 31 days is billed. 30 keeps every environment inside the included allowance until someone decides an audit requirement says otherwise.')
@minValue(30)
@maxValue(730)
param retentionInDays int = 30

@description('The complete set the workspaces contract enumerates.')
type WorkspaceSkuName = 'CapacityReservation' | 'Free' | 'LACluster' | 'PerGB2018' | 'PerNode' | 'Premium' | 'Standalone' | 'Standard'

// PerGB2018 is the current pay-as-you-go SKU. Union-typed because the property is an open string in
// the resource contract, unlike Key Vault's sku.name which the type index does check.
var skuName WorkspaceSkuName = 'PerGB2018'

resource workspace 'Microsoft.OperationalInsights/workspaces@2025-07-01' = {
  name: name
  location: location
  tags: tags
  properties: {
    sku: {
      name: skuName
    }
    retentionInDays: retentionInDays
    features: {
      // Data stays queryable for the retention window even after the workspace is detached, so a
      // post-mortem outlives the environment it is about.
      immediatePurgeDataOn30Days: false
    }
  }
}

resource apiLogs 'Microsoft.OperationalInsights/workspaces/savedSearches@2025-07-01' = {
  parent: workspace
  name: 'ApiLogs'
  properties: {
    // ARM rejects etag at the top level (Azure/bicep-types-az#1499); without it a redeploy
    // cannot overwrite the search.
    #disable-next-line BCP037
    etag: '*'
    category: 'Finobo'
    displayName: 'ApiLogs'
    functionAlias: 'ApiLogs'
    version: 2
    // Multi-line strings do not interpolate, hence the placeholder.
    query: replace('''
      ContainerAppConsoleLogs
      | where ContainerAppName == '__API_APP__'
      | extend Entry = iff(Log startswith '{', parse_json(Log), dynamic(null))
      | extend Scopes = iff(array_length(Entry.Scopes) > 0, Entry.Scopes, dynamic([{}]))
      | mv-apply Scope = Scopes on (
          summarize
              ScopeTraceId = take_anyif(tostring(Scope.TraceId), isnotempty(tostring(Scope.TraceId))),
              ScopeRequestId = take_anyif(tostring(Scope.RequestId), isnotempty(tostring(Scope.RequestId)))
        )
      | project
          TimeGenerated,
          Level = tostring(Entry.LogLevel),
          Category = tostring(Entry.Category),
          Message = iff(isnotempty(tostring(Entry.Message)), tostring(Entry.Message), Log),
          RequestId = coalesce(tostring(Entry.State.RequestId), ScopeRequestId),
          TraceId = ScopeTraceId,
          Exception = tostring(Entry.Exception),
          RevisionName,
          ReplicaName = ContainerGroupName,
          Raw = Entry
    ''', '__API_APP__', apiContainerAppName)
  }
}

output id string = workspace.id
output name string = workspace.name
