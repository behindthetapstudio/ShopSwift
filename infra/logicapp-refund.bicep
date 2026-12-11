// Episode 13: refund requests as a Logic App (Consumption: the first 4,000 built-in actions a month are free).
// Small refunds are approved automatically; bigger ones wait for a person (the episode adds an Outlook
// "Send approval email" step in the designer, which needs you to sign in to your mailbox once).
param location string = resourceGroup().location
param ordersApiUrl string            // e.g. https://app-shopswift-orders-xxxx.azurewebsites.net
param autoApproveBelow int = 2000    // rupees

resource la 'Microsoft.Logic/workflows@2019-05-01' = {
  name: 'la-shopswift-refunds'
  location: location
  properties: {
    state: 'Enabled'
    definition: {
      '$schema': 'https://schema.management.azure.com/providers/Microsoft.Logic/schemas/2016-06-01/workflowdefinition.json#'
      contentVersion: '1.0.0.0'
      triggers: {
        refund_requested: {
          type: 'Request'
          kind: 'Http'
          inputs: {
            method: 'POST'
            schema: {
              type: 'object'
              properties: { orderId: { type: 'integer' }, amount: { type: 'number' }, reason: { type: 'string' } }
              required: [ 'orderId', 'amount' ]
            }
          }
        }
      }
      actions: {
        small_refund: {
          type: 'If'
          expression: { and: [ { lessOrEquals: [ '@triggerBody()?[\'amount\']', autoApproveBelow ] } ] }
          actions: {
            mark_refunded: {
              type: 'Http'
              inputs: {
                method: 'PATCH'
                uri: '${ordersApiUrl}/orders/@{triggerBody()?[\'orderId\']}/status'
                body: { status: 'Refunded' }
              }
            }
            reply_approved: {
              type: 'Response'
              runAfter: { mark_refunded: [ 'Succeeded' ] }
              inputs: { statusCode: 200, body: { decision: 'approved' } }
            }
          }
          else: {
            actions: {
              reply_pending: {
                type: 'Response'
                inputs: { statusCode: 202, body: { decision: 'waiting for approval' } }
              }
            }
          }
        }
      }
    }
  }
}

output triggerUrl string = listCallbackUrl('${la.id}/triggers/refund_requested', '2019-05-01').value
