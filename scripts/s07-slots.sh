#!/bin/bash
# Episode 7: create the app on S1 with a staging slot, then show a manual swap and a rollback.
set -euo pipefail
RG=rg-shopswift-dev
SUB_SHORT=$(az account show --query id -o tsv | cut -c1-8)
APP=app-shopswift-$SUB_SHORT
az deployment group create -g $RG -f infra/webapp.bicep -p appName=$APP sku=S1 --query properties.outputs.url.value -o tsv
az webapp config appsettings set -g $RG -n $APP --slot staging --slot-settings ASPNETCORE_ENVIRONMENT=Staging -o none
echo "Swap:      az webapp deployment slot swap -g $RG -n $APP --slot staging --target-slot production"
echo "Clean up:  az webapp deployment slot delete -g $RG -n $APP --slot staging && az appservice plan update -g $RG -n plan-$APP --sku F1"
