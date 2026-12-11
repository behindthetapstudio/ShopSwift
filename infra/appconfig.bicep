// Episode 5: App Configuration on the Free tier (1,000 requests a day) with one feature flag.
param location string = resourceGroup().location
param storeName string
param webAppPrincipalId string

resource store 'Microsoft.AppConfiguration/configurationStores@2023-03-01' = {
  name: storeName
  location: location
  sku: { name: 'free' }
  properties: { disableLocalAuth: true }    // identity only, no access keys
}

resource flag 'Microsoft.AppConfiguration/configurationStores/keyValues@2023-03-01' = {
  parent: store
  name: '.appconfig.featureflag~2FFestiveSale'
  properties: {
    contentType: 'application/vnd.microsoft.appconfig.ff+json;charset=utf-8'
    value: '{"id":"FestiveSale","description":"10% off everything","enabled":false}'
  }
}

// App Configuration Data Reader
var reader = '516239f1-63e1-4d78-a4de-a74fb236a071'
resource ra 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: store
  name: guid(store.id, webAppPrincipalId, reader)
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', reader)
    principalId: webAppPrincipalId
    principalType: 'ServicePrincipal'
  }
}

output endpoint string = store.properties.endpoint
