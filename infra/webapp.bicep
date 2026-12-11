// Episode 7: the web app on App Service, with a "staging" deployment slot.
// Slots need the Standard (S1) tier or higher. F1 Free has no slots, so this episode runs S1 for about
// an hour on the free-account credit and then scales back to F1 (or deletes the resource group).
param location string = resourceGroup().location
param appName string
@allowed(['F1', 'S1'])
param sku string = 'S1'

resource plan 'Microsoft.Web/serverfarms@2024-04-01' = {
  name: 'plan-${appName}'
  location: location
  kind: 'linux'
  sku: { name: sku }
  properties: { reserved: true }
}

var siteConfig = {
  linuxFxVersion: 'DOTNETCORE|10.0'
  healthCheckPath: '/health'
  ftpsState: 'Disabled'
  minTlsVersion: '1.2'
  webSocketsEnabled: true          // Blazor Server uses WebSockets
}

resource site 'Microsoft.Web/sites@2024-04-01' = {
  name: appName
  location: location
  identity: { type: 'SystemAssigned' }
  properties: { serverFarmId: plan.id, httpsOnly: true, siteConfig: union(siteConfig, { alwaysOn: sku != 'F1' }) }
}

resource staging 'Microsoft.Web/sites/slots@2024-04-01' = if (sku != 'F1') {
  parent: site
  name: 'staging'
  location: location
  identity: { type: 'SystemAssigned' }
  properties: { serverFarmId: plan.id, httpsOnly: true, siteConfig: union(siteConfig, { alwaysOn: true }) }
}

output url string = 'https://${site.properties.defaultHostName}'
output principalId string = site.identity.principalId
