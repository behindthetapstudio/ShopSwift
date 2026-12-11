// Episode 3: a storage account for product images + the app's managed identity allowed to write blobs.
param location string = resourceGroup().location
param accountName string            // 3-24 lowercase letters/digits, globally unique
param webAppPrincipalId string      // the web app's system-assigned identity

resource st 'Microsoft.Storage/storageAccounts@2023-05-01' = {
  name: accountName
  location: location
  sku: { name: 'Standard_LRS' }      // cheapest redundancy; first 5 GB free for 12 months on a free account
  kind: 'StorageV2'
  properties: {
    allowBlobPublicAccess: true      // only the "products" container is public, and only for reading blobs
    allowSharedKeyAccess: false      // no account keys: identity only
    minimumTlsVersion: 'TLS1_2'
  }
}

// Storage Blob Data Contributor
var blobContributor = 'ba92f5b4-2d11-453d-a403-e96b0029c9fe'
resource ra 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: st
  name: guid(st.id, webAppPrincipalId, blobContributor)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', blobContributor)
    principalId: webAppPrincipalId
    principalType: 'ServicePrincipal'
  }
}

output blobUrl string = st.properties.primaryEndpoints.blob
