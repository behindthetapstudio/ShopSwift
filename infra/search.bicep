// Episode 14: Azure AI Search, Free tier (one free service per subscription).
param location string = resourceGroup().location
param serviceName string
param catalogPrincipalId string

resource search 'Microsoft.Search/searchServices@2024-06-01-preview' = {
  name: serviceName
  location: location
  sku: { name: 'free' }
  properties: { authOptions: { aadOrApiKey: { aadAuthFailureMode: 'http401WithBearerChallenge' } } }   // allow Entra ID tokens
}

// Search Index Data Contributor + Search Service Contributor (to create the index)
var roles = [ '8ebe5a00-799e-43f5-93ac-243d3dce84a7', '7ca78c08-252a-4471-8644-bb5ff32d4ba0' ]
resource ra 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for r in roles: {
  scope: search
  name: guid(search.id, catalogPrincipalId, r)
  properties: { roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', r), principalId: catalogPrincipalId, principalType: 'ServicePrincipal' }
}]

output endpoint string = 'https://${search.name}.search.windows.net'
