// Episode 9: Cosmos DB with the free tier (first 1000 RU/s and 25 GB free, one free-tier account per subscription).
param location string = resourceGroup().location
param accountName string
param webAppPrincipalId string

resource acc 'Microsoft.DocumentDB/databaseAccounts@2024-05-15' = {
  name: accountName
  location: location
  properties: {
    databaseAccountOfferType: 'Standard'
    enableFreeTier: true
    disableLocalAuth: true                         // identity only, no keys
    locations: [ { locationName: location, failoverPriority: 0 } ]
    consistencyPolicy: { defaultConsistencyLevel: 'Session' }
  }
}

resource db 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases@2024-05-15' = {
  parent: acc
  name: 'shopswift'
  properties: { resource: { id: 'shopswift' }, options: { throughput: 400 } }   // shared by containers, inside the free 1000
}

resource carts 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-05-15' = {
  parent: db
  name: 'carts'
  properties: {
    resource: {
      id: 'carts'
      partitionKey: { paths: ['/id'], kind: 'Hash' }
      defaultTtl: -1                                 // on, but each document sets its own ttl
    }
  }
}

// Cosmos DB Built-in Data Contributor (a data-plane role, assigned on the account)
resource ra 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-05-15' = {
  parent: acc
  name: guid(acc.id, webAppPrincipalId, 'data-contributor')
  properties: {
    roleDefinitionId: '${acc.id}/sqlRoleDefinitions/00000000-0000-0000-0000-000000000002'
    principalId: webAppPrincipalId
    scope: acc.id
  }
}

output endpoint string = acc.properties.documentEndpoint
