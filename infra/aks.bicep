// Episode 16 (optional, paid): Container Registry + a one-node AKS cluster.
// The AKS control plane on the Free tier costs nothing, but the node VM does. Run it for under an hour on the
// free-account credit and delete the resource group afterwards. The episode also shows the free local route (kind).
param location string = resourceGroup().location
param name string

resource acr 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: replace('acr${name}', '-', '')
  location: location
  sku: { name: 'Basic' }
  properties: { adminUserEnabled: false }
}

resource aks 'Microsoft.ContainerService/managedClusters@2024-05-01' = {
  name: 'aks-${name}'
  location: location
  sku: { name: 'Base', tier: 'Free' }
  identity: { type: 'SystemAssigned' }
  properties: {
    dnsPrefix: name
    agentPoolProfiles: [ { name: 'system', count: 1, vmSize: 'Standard_B2s', mode: 'System', osType: 'Linux' } ]
  }
}

// Let the cluster pull images from the registry (AcrPull)
resource pull 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: acr
  name: guid(acr.id, aks.id, 'acrpull')
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '7f951dda-4ed3-4680-a7ca-43fe172d538d')
    principalId: aks.properties.identityProfile.kubeletidentity.objectId
    principalType: 'ServicePrincipal'
  }
}

output registry string = acr.properties.loginServer
