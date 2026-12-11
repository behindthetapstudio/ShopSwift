// Episode 13: send BlobCreated events from the storage account to the MakeThumbnail function.
param storageAccountName string
param functionAppName string

resource st 'Microsoft.Storage/storageAccounts@2023-05-01' existing = { name: storageAccountName }
resource fn 'Microsoft.Web/sites@2024-04-01' existing = { name: functionAppName }

resource topic 'Microsoft.EventGrid/systemTopics@2024-06-01-preview' = {
  name: '${storageAccountName}-events'
  location: resourceGroup().location
  properties: { source: st.id, topicType: 'Microsoft.Storage.StorageAccounts' }
}

resource sub 'Microsoft.EventGrid/systemTopics/eventSubscriptions@2024-06-01-preview' = {
  parent: topic
  name: 'new-product-images'
  properties: {
    destination: {
      endpointType: 'AzureFunction'
      properties: { resourceId: '${fn.id}/functions/MakeThumbnail' }
    }
    filter: {
      includedEventTypes: [ 'Microsoft.Storage.BlobCreated' ]
      subjectBeginsWith: '/blobServices/default/containers/products/'
    }
  }
}
