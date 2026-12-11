// Episode 15: one front door for all ShopSwift APIs with API Management, Consumption tier
// (the first 1 million calls a month are free; it scales to zero when idle).
param location string = resourceGroup().location
param apimName string
param publisherEmail string
param catalogUrl string
param ordersUrl string

resource apim 'Microsoft.ApiManagement/service@2024-05-01' = {
  name: apimName
  location: location
  sku: { name: 'Consumption', capacity: 0 }
  properties: { publisherEmail: publisherEmail, publisherName: 'ShopSwift' }
}

resource catalogApi 'Microsoft.ApiManagement/service/apis@2024-05-01' = {
  parent: apim
  name: 'catalog'
  properties: { displayName: 'Catalog', path: 'catalog', serviceUrl: catalogUrl, protocols: ['https'], subscriptionRequired: false }
}

resource catalogGet 'Microsoft.ApiManagement/service/apis/operations@2024-05-01' = {
  parent: catalogApi
  name: 'get-products'
  properties: { displayName: 'List products', method: 'GET', urlTemplate: '/products' }
}

// Public reads are fine, but no one should hammer them: 60 calls per minute per caller IP.
resource catalogPolicy 'Microsoft.ApiManagement/service/apis/policies@2024-05-01' = {
  parent: catalogApi
  name: 'policy'
  properties: {
    format: 'xml'
    value: '<policies><inbound><base /><rate-limit-by-key calls="60" renewal-period="60" counter-key="@(context.Request.IpAddress)" /><cors><allowed-origins><origin>*</origin></allowed-origins><allowed-methods><method>GET</method></allowed-methods></cors></inbound><backend><base /></backend><outbound><base /></outbound><on-error><base /></on-error></policies>'
  }
}

resource ordersApi 'Microsoft.ApiManagement/service/apis@2024-05-01' = {
  parent: apim
  name: 'orders'
  properties: { displayName: 'Orders', path: 'orders', serviceUrl: ordersUrl, protocols: ['https'], subscriptionRequired: true }   // needs a key
}

resource ordersAll 'Microsoft.ApiManagement/service/apis/operations@2024-05-01' = [for m in ['GET', 'POST', 'PATCH']: {
  parent: ordersApi
  name: 'all-${toLower(m)}'
  properties: { displayName: '${m} anything', method: m, urlTemplate: '/*' }
}]

output gateway string = apim.properties.gatewayUrl
