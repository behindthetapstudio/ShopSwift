#!/bin/bash
# Episode 17: deploy ALL of ShopSwift to Azure with one command, end to end.
#
#   ./scripts/deploy-all.sh            # deploy everything (about 20-25 minutes)
#   ./scripts/deploy-all.sh cleanup    # delete everything
#
# Needs: Azure CLI (az login done), .NET 10 SDK, zip, curl, psql, and go-sqlcmd ("sqlcmd" with Entra support).
# Optional: export ENTRA_INSTANCE, ENTRA_TENANT_ID, ENTRA_CLIENT_ID first to switch on customer sign-in (Ep 6).
#
# Costs: almost everything here is a free tier or free offer. Not free: Key Vault and Service Bus operations
# (paise for a demo) and the Logic App's HTTP actions beyond the free 4,000. Run cleanup when you're done.
set -euo pipefail

RG=${RG:-rg-shopswift-dev}
LOCATION=${LOCATION:-centralindia}
SUFFIX=$(az account show --query id -o tsv | cut -c1-8)
WEB=app-shopswift-$SUFFIX
CATALOG=app-shopswift-catalog-$SUFFIX
ORDERS=app-shopswift-orders-$SUFFIX
FUNC=func-shopswift-$SUFFIX
step() { echo; echo "━━━ $1 ━━━"; }
bicep() { local f=$1; shift; az deployment group create -g $RG -f infra/$f.bicep -p "$@" --query properties.outputs -o json; }
out() { echo "$1" | python3 -c "import sys,json; print(json.load(sys.stdin)['$2']['value'])"; }

if [[ "${1:-}" == "cleanup" ]]; then
  az group delete -n $RG --yes --no-wait
  echo "Deleting $RG in the background. Key Vault stays soft-deleted for 7 days (no cost)."
  exit 0
fi

ME_ID=$(az ad signed-in-user show --query id -o tsv)
ME_UPN=$(az ad signed-in-user show --query userPrincipalName -o tsv)

step "1/12 Resource group + monitoring"
az group create -n $RG -l $LOCATION --tags project=shopswift env=dev -o none
az monitor log-analytics workspace create -g $RG -n log-shopswift -o none
APPI=$(az monitor app-insights component create -g $RG -a appi-shopswift -l $LOCATION \
       --workspace log-shopswift --query connectionString -o tsv)

step "2/12 App Service: one free F1 plan, three apps, each with its own identity"
az appservice plan create -g $RG -n plan-shopswift --is-linux --sku F1 -o none
for app in $WEB $CATALOG $ORDERS; do
  az webapp create -g $RG -p plan-shopswift -n $app --runtime "DOTNETCORE:10.0" -o none
  az webapp update -g $RG -n $app --https-only true -o none
  az webapp config set -g $RG -n $app --web-sockets-enabled true --ftps-state Disabled --min-tls-version 1.2 -o none
done
WEB_ID=$(az webapp identity assign -g $RG -n $WEB --query principalId -o tsv)
CATALOG_ID=$(az webapp identity assign -g $RG -n $CATALOG --query principalId -o tsv)
ORDERS_ID=$(az webapp identity assign -g $RG -n $ORDERS --query principalId -o tsv)

step "3/12 Blob Storage (Ep 3), Key Vault (Ep 4), App Configuration (Ep 5)"
STO=$(bicep storage accountName=stshopswift$SUFFIX webAppPrincipalId=$WEB_ID)
KV=$(bicep keyvault vaultName=kv-shopswift-$SUFFIX webAppPrincipalId=$WEB_ID)
APPCS=$(bicep appconfig storeName=appcs-shopswift-$SUFFIX webAppPrincipalId=$WEB_ID)
az role assignment create --assignee $ME_ID --role "Key Vault Secrets Officer" \
  --scope $(az keyvault show -n kv-shopswift-$SUFFIX --query id -o tsv) -o none
sleep 30
az keyvault secret set --vault-name kv-shopswift-$SUFFIX -n "Payments--ApiKey" --value "demo-$(openssl rand -hex 8)" -o none

step "4/12 Databases: Azure SQL for Orders (Ep 2), PostgreSQL for Catalog (Ep 8), Cosmos DB for carts (Ep 9)"
SQL=$(bicep sql serverName=sql-shopswift-$SUFFIX adminObjectId=$ME_ID adminLogin=$ME_UPN)
PG=$(bicep postgres serverName=psql-shopswift-$SUFFIX adminObjectId=$ME_ID adminName=$ME_UPN)
COSMOS=$(bicep cosmos accountName=cosmos-shopswift-$SUFFIX webAppPrincipalId=$WEB_ID)
MY_IP=$(curl -s https://api.ipify.org)
az sql server firewall-rule create -g $RG -s sql-shopswift-$SUFFIX -n deployer --start-ip-address $MY_IP --end-ip-address $MY_IP -o none
az postgres flexible-server firewall-rule create -g $RG -n psql-shopswift-$SUFFIX -r deployer --start-ip-address $MY_IP --end-ip-address $MY_IP -o none
# Database users for the apps' managed identities (no passwords anywhere)
sqlcmd -S sql-shopswift-$SUFFIX.database.windows.net -d shopswift --authentication-method ActiveDirectoryDefault -Q "
  IF USER_ID('$ORDERS') IS NULL CREATE USER [$ORDERS] FROM EXTERNAL PROVIDER;
  ALTER ROLE db_datareader ADD MEMBER [$ORDERS]; ALTER ROLE db_datawriter ADD MEMBER [$ORDERS]; ALTER ROLE db_ddladmin ADD MEMBER [$ORDERS];"
PGHOST=$(out "$PG" host)
export PGPASSWORD=$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)
psql "host=$PGHOST dbname=postgres user=$ME_UPN sslmode=require" -c \
  "SELECT * FROM pgaadauth_create_principal('$CATALOG', false, false);" || true   # already exists on re-runs
psql "host=$PGHOST dbname=catalog user=$ME_UPN sslmode=require" -c "GRANT ALL ON SCHEMA public TO \"$CATALOG\";"

step "5/12 Messaging: Service Bus queue (Ep 10) + Function App (Ep 11-13)"
az storage account create -g $RG -n stfuncshop$SUFFIX --sku Standard_LRS -o none
az functionapp create -g $RG -n $FUNC --storage-account stfuncshop$SUFFIX --flexconsumption-location $LOCATION \
  --runtime dotnet-isolated --runtime-version 10.0 --app-insights appi-shopswift -o none
FUNC_ID=$(az functionapp identity assign -g $RG -n $FUNC --query principalId -o tsv)
SB=$(bicep servicebus namespaceName=sbns-shopswift-$SUFFIX senderPrincipalId=$ORDERS_ID receiverPrincipalId=$FUNC_ID)
az role assignment create --assignee $FUNC_ID --role "Storage Blob Data Contributor" \
  --scope $(az storage account show -g $RG -n stshopswift$SUFFIX --query id -o tsv) -o none

step "6/12 Search (Ep 14)"
SEARCH=$(bicep search serviceName=srch-shopswift-$SUFFIX catalogPrincipalId=$CATALOG_ID)

step "7/12 App settings: every service learns where everything is"
WEB_URL=https://$WEB.azurewebsites.net; CATALOG_URL=https://$CATALOG.azurewebsites.net; ORDERS_URL=https://$ORDERS.azurewebsites.net
az webapp config appsettings set -g $RG -n $CATALOG -o none --settings \
  "ConnectionStrings__Catalog=Host=$PGHOST;Database=catalog;Username=$CATALOG;Ssl Mode=Require" \
  Search__Endpoint=$(out "$SEARCH" endpoint) APPLICATIONINSIGHTS_CONNECTION_STRING="$APPI"
az webapp config appsettings set -g $RG -n $ORDERS -o none --settings \
  "ConnectionStrings__Orders=$(out "$SQL" connectionString)" Services__Catalog=$CATALOG_URL \
  ServiceBus__Namespace=$(out "$SB" fullyQualifiedNamespace) APPLICATIONINSIGHTS_CONNECTION_STRING="$APPI"
WEB_SETTINGS=(Services__Catalog=$CATALOG_URL Services__Orders=$ORDERS_URL Storage__BlobUrl=$(out "$STO" blobUrl)
  KeyVault__Uri=$(out "$KV" vaultUri) AppConfig__Endpoint=$(out "$APPCS" endpoint) Cosmos__Endpoint=$(out "$COSMOS" endpoint)
  APPLICATIONINSIGHTS_CONNECTION_STRING="$APPI")
if [[ -n "${ENTRA_CLIENT_ID:-}" ]]; then
  WEB_SETTINGS+=(AzureAd__Instance=$ENTRA_INSTANCE AzureAd__TenantId=$ENTRA_TENANT_ID AzureAd__ClientId=$ENTRA_CLIENT_ID)
fi
az webapp config appsettings set -g $RG -n $WEB -o none --settings "${WEB_SETTINGS[@]}"
az functionapp config appsettings set -g $RG -n $FUNC -o none --settings \
  ServiceBus__fullyQualifiedNamespace=$(out "$SB" fullyQualifiedNamespace) \
  Storage__BlobUrl=$(out "$STO" blobUrl) Services__Catalog=$CATALOG_URL Services__Orders=$ORDERS_URL

step "8/12 Build and deploy the code"
rm -rf .deploy && mkdir .deploy
for pair in "$WEB:ShopSwift.Web" "$CATALOG:ShopSwift.Catalog.Api" "$ORDERS:ShopSwift.Orders.Api"; do
  app=${pair%%:*}; proj=${pair##*:}
  dotnet publish src/$proj -c Release -o .deploy/$proj --nologo -v q
  (cd .deploy/$proj && zip -qr ../$proj.zip .)
  az webapp deploy -g $RG -n $app --src-path .deploy/$proj.zip --type zip -o none
done
dotnet publish src/ShopSwift.Notifications -c Release -o .deploy/func --nologo -v q
(cd .deploy/func && zip -qr ../func.zip .)
az functionapp deployment source config-zip -g $RG -n $FUNC --src .deploy/func.zip -o none

step "9/12 Event Grid thumbnails (Ep 13) + Logic App refunds (Ep 13)"
bicep eventgrid storageAccountName=stshopswift$SUFFIX functionAppName=$FUNC > /dev/null
LA=$(bicep logicapp-refund ordersApiUrl=$ORDERS_URL)
az webapp config appsettings set -g $RG -n $WEB -o none --settings "LogicApps__RefundUrl=$(out "$LA" triggerUrl)"

step "10/12 API Management gateway (Ep 15) — Consumption tier, takes a few minutes"
APIM=$(bicep apim apimName=apim-shopswift-$SUFFIX publisherEmail=$ME_UPN catalogUrl=$CATALOG_URL ordersUrl=$ORDERS_URL)
GATEWAY=$(out "$APIM" gateway)

step "11/12 Smoke tests"
for u in $CATALOG_URL $ORDERS_URL $WEB_URL; do
  for i in $(seq 1 20); do curl -sf $u/health > /dev/null && { echo "✔ $u/health"; break; } || sleep 15; done
done
curl -sf -X POST $CATALOG_URL/search/reindex && echo
curl -sf "$CATALOG_URL/search?q=ear%20buds" | head -c 120 && echo
curl -sf $GATEWAY/catalog/products | head -c 120 && echo

step "12/12 Done"
cat <<EOF
  Store        $WEB_URL
  Catalog API  $CATALOG_URL
  Orders API   $ORDERS_URL
  Gateway      $GATEWAY
  Portal       https://portal.azure.com/#@/resource/subscriptions/$(az account show --query id -o tsv)/resourceGroups/$RG

  Optional extras: customer sign-in (Ep 6, set ENTRA_* and re-run), order emails (Ep 11, Communication Services),
  staging slot (Ep 7, needs S1), admin site (Ep 15, Static Web Apps), AKS (Ep 16).

  When you're finished:  ./scripts/deploy-all.sh cleanup
EOF
