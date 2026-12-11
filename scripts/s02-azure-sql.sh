#!/bin/bash
# Episode 2: create the free Azure SQL database and connect the app to it without passwords.
set -euo pipefail
RG=rg-shopswift-dev
LOCATION=${LOCATION:-centralindia}
SUB_SHORT=$(az account show --query id -o tsv | cut -c1-8)
SERVER=sql-shopswift-$SUB_SHORT
ME_ID=$(az ad signed-in-user show --query id -o tsv)
ME_UPN=$(az ad signed-in-user show --query userPrincipalName -o tsv)

az group create -n $RG -l $LOCATION --tags project=shopswift env=dev -o none
az deployment group create -g $RG -f infra/sql.bicep \
  -p serverName=$SERVER adminObjectId=$ME_ID adminLogin=$ME_UPN \
  --query properties.outputs.connectionString.value -o tsv

# Let your laptop reach the server for local testing
MY_IP=$(curl -s https://api.ipify.org)
az sql server firewall-rule create -g $RG -s $SERVER -n my-laptop --start-ip-address $MY_IP --end-ip-address $MY_IP -o none
echo "Run locally against Azure SQL:"
echo "  dotnet run --Database:Provider=SqlServer --ConnectionStrings:Shop=\"<the connection string above>\""
