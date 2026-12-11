// Episode 2: Azure SQL Database using the free offer
// (a serverless General Purpose database with a free monthly allowance; when it's used up the database pauses
//  until next month instead of charging you).
targetScope = 'resourceGroup'

param location string = resourceGroup().location
@description('Unique server name, e.g. sql-shopswift-<yourinitials>')
param serverName string
@description('Object id of the Entra user or group that administers the server (az ad signed-in-user show --query id -o tsv)')
param adminObjectId string
param adminLogin string

resource sql 'Microsoft.Sql/servers@2023-08-01-preview' = {
  name: serverName
  location: location
  properties: {
    administrators: {
      administratorType: 'ActiveDirectory'
      azureADOnlyAuthentication: true       // no SQL passwords at all
      login: adminLogin
      sid: adminObjectId
      tenantId: subscription().tenantId
      principalType: 'User'
    }
    minimalTlsVersion: '1.2'
    publicNetworkAccess: 'Enabled'
  }
}

resource allowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01-preview' = {
  parent: sql
  name: 'AllowAzureServices'
  properties: { startIpAddress: '0.0.0.0', endIpAddress: '0.0.0.0' }
}

resource db 'Microsoft.Sql/servers/databases@2023-08-01-preview' = {
  parent: sql
  name: 'shopswift'
  location: location
  sku: { name: 'GP_S_Gen5_2', tier: 'GeneralPurpose', family: 'Gen5', capacity: 2 }
  properties: {
    useFreeLimit: true
    freeLimitExhaustionBehavior: 'AutoPause'   // never bill: pause when the monthly free amount is used
    autoPauseDelay: 60
  }
}

output connectionString string = 'Server=tcp:${sql.properties.fullyQualifiedDomainName},1433;Database=shopswift;Authentication=Active Directory Default;Encrypt=True;'
