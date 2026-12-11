#!/bin/bash
# Episode 4: create the vault, give yourself "Key Vault Secrets Officer" to add a secret, point the app at it.
set -euo pipefail
RG=rg-shopswift-dev
SUB_SHORT=$(az account show --query id -o tsv | cut -c1-8)
VAULT=kv-shopswift-$SUB_SHORT
APP=app-shopswift-$SUB_SHORT
APP_PRINCIPAL=$(az webapp identity assign -g $RG -n $APP --query principalId -o tsv)

URI=$(az deployment group create -g $RG -f infra/keyvault.bicep -p vaultName=$VAULT webAppPrincipalId=$APP_PRINCIPAL \
      --query properties.outputs.vaultUri.value -o tsv)
ME=$(az ad signed-in-user show --query id -o tsv)
az role assignment create --assignee $ME --role "Key Vault Secrets Officer" --scope $(az keyvault show -n $VAULT --query id -o tsv) -o none
sleep 30   # role assignments take a moment to apply
az keyvault secret set --vault-name $VAULT -n "Payments--ApiKey" --value "demo-$(openssl rand -hex 8)" -o none
az webapp config appsettings set -g $RG -n $APP --settings KeyVault__Uri=$URI -o none
echo "Vault ready: $URI"
