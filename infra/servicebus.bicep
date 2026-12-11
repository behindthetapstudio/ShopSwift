// Episode 10: Service Bus Basic tier (queues only, billed per million operations: a demo costs paise).
param location string = resourceGroup().location
param namespaceName string
param senderPrincipalId string      // Orders service identity
param receiverPrincipalId string    // Notifications function identity (Episode 11)

resource ns 'Microsoft.ServiceBus/namespaces@2022-10-01-preview' = {
  name: namespaceName
  location: location
  sku: { name: 'Basic', tier: 'Basic' }
  properties: { disableLocalAuth: true, minimumTlsVersion: '1.2' }
}

resource q 'Microsoft.ServiceBus/namespaces/queues@2022-10-01-preview' = {
  parent: ns
  name: 'order-placed'
  properties: {
    maxDeliveryCount: 5                  // after 5 failed attempts a message goes to the dead-letter queue
    lockDuration: 'PT1M'
    defaultMessageTimeToLive: 'P7D'
    deadLetteringOnMessageExpiration: true
  }
}

var sender = '69a216fc-b8fb-44d8-bc22-1f3c2cd27a39'     // Azure Service Bus Data Sender
var receiver = '4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0'   // Azure Service Bus Data Receiver

resource raSend 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  scope: q
  name: guid(q.id, senderPrincipalId, sender)
  properties: { roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', sender), principalId: senderPrincipalId, principalType: 'ServicePrincipal' }
}
resource raRecv 'Microsoft.Authorization/roleAssignments@2022-04-01' = if (!empty(receiverPrincipalId)) {
  scope: q
  name: guid(q.id, receiverPrincipalId, receiver)
  properties: { roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', receiver), principalId: receiverPrincipalId, principalType: 'ServicePrincipal' }
}

output fullyQualifiedNamespace string = '${ns.name}.servicebus.windows.net'
