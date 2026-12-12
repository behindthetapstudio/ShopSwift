#!/bin/bash
# ShopSwift end to end on Azure, step by step:  ./scripts/azure-live.sh <step>
# Steps: rg data nosql secrets (pg) messaging search compute roles dbusers deploy functions events gateway admin aks info delete
# Every name gets a random suffix (saved in .live.env) so you can run the steps one at a time.
set -euo pipefail
cd "$(dirname "$0")/.."
[ -f .live.env ] || echo "SUF=$(tr -dc a-z0-9 </dev/urandom | head -c 5)" > .live.env
source .live.env
LOC=${LOC:-centralindia}; RG=rg-shopswift-live
WEB=app-ss-web-$SUF; CAT=app-ss-catalog-$SUF; ORD=app-ss-orders-$SUF; FN=func-ss-$SUF
SQL=sql-ss-$SUF; PG=pg-shopswift-$SUF; COS=cosmos-ss-$SUF; ST=stss$SUF; KV=kv-ss-$SUF; AC=appcs-ss-$SUF
SB=sbns-ss-$SUF; SRCH=srch-ss-$SUF; APIM=apim-ss-$SUF; SWA=swa-ss-$SUF; AI=appi-ss-$SUF
say() { printf '\n\e[1;36m▶ %s\e[0m\n' "$*"; }
ok()  { printf '\e[32m✔ %s\e[0m\n' "$*"; }
me()  { az ad signed-in-user show --query id -o tsv; }
pid() { az webapp identity show -g $RG -n $1 --query principalId -o tsv; }
role(){ az role assignment create --assignee-object-id $1 --assignee-principal-type ServicePrincipal --role "$2" --scope $3 -o none; ok "$2 → $4"; }
az config set extension.use_dynamic_install=yes_without_prompt core.only_show_errors=true -o none 2>/dev/null

case "${1:-}" in
rg)
  say "Resource group + Application Insights"
  az group create -n $RG -l $LOC --tags project=shopswift -o none && ok "$RG in $LOC"
  az monitor log-analytics workspace create -g $RG -n log-ss-$SUF -l $LOC -o none
  az monitor app-insights component create -g $RG -a $AI -l $LOC --workspace log-ss-$SUF -o none && ok "$AI" ;;
data)
  say "Azure SQL (free offer) for Orders"
  az sql server create -g $RG -n $SQL -l $LOC --enable-ad-only-auth --external-admin-principal-type User \
     --external-admin-name "ShopSwift admin" --external-admin-sid $(me) -o none && ok "$SQL (Entra ID only, no SQL passwords)"
  az sql server firewall-rule create -g $RG -s $SQL -n AllowAzure --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0 -o none
  az sql db create -g $RG -s $SQL -n orders -e GeneralPurpose -f Gen5 -c 2 --compute-model Serverless \
     --use-free-limit --free-limit-exhaustion-behavior AutoPause -o none && ok "database 'orders' (free limit, auto-pause)"
  ;;
nosql)
  say "Cosmos DB (free tier) for carts"
  az cosmosdb create -g $RG -n $COS --enable-free-tier true --locations regionName=$LOC -o none && ok "$COS (free tier)"
  az cosmosdb sql database create -g $RG -a $COS -n shopswift --throughput 400 -o none
  az cosmosdb sql container create -g $RG -a $COS -d shopswift -n carts -p /id --ttl -1 -o none && ok "container 'carts' (/id, TTL on)"
  say "Blob Storage for product photos"
  az storage account create -g $RG -n $ST -l $LOC --sku Standard_LRS --allow-blob-public-access true -o none && ok "$ST"
  az storage container create --account-name $ST -n products --public-access blob --auth-mode key -o none && ok "container 'products'" ;;
secrets)
  say "Key Vault (RBAC) + a secret"
  az keyvault create -g $RG -n $KV -l $LOC --enable-rbac-authorization true -o none && ok "$KV"
  az role assignment create --assignee $(me) --role "Key Vault Secrets Officer" --scope $(az keyvault show -n $KV --query id -o tsv) -o none && ok "Key Vault Secrets Officer → you"
  sleep 30
  az keyvault secret set --vault-name $KV -n Payments--ApiKey --value "pk_test_$(tr -dc a-z0-9 </dev/urandom | head -c 24)" -o none && ok "secret Payments--ApiKey (value never printed)"
  say "App Configuration (free) + feature flag"
  az appconfig create -g $RG -n $AC -l $LOC --sku Free -o none && ok "$AC"
  az appconfig feature set -n $AC --feature FestiveSale --description "10% off everything" --yes -o none && ok "flag FestiveSale (off)" ;;
messaging)
  say "Service Bus (Basic) + queue"
  az servicebus namespace create -g $RG -n $SB -l $LOC --sku Basic --disable-local-auth true -o none && ok "$SB"
  az servicebus queue create -g $RG --namespace-name $SB -n order-placed --max-delivery-count 5 -o none && ok "queue order-placed" ;;
search)
  say "Azure AI Search (free)"
  az search service create -g $RG -n $SRCH -l $LOC --sku free --auth-options aadOrApiKey --aad-auth-failure-mode http401WithBearerChallenge -o none && ok "$SRCH" ;;
compute)
  say "App Service plan (S1, for slots) + 3 web apps"
  az appservice plan create -g $RG -n plan-ss-$SUF -l $LOC --is-linux --sku S1 -o none && ok "plan-ss-$SUF (S1 Linux)"
  for a in $WEB $CAT $ORD; do
    az webapp create -g $RG -p plan-ss-$SUF -n $a --runtime "DOTNETCORE:10.0" --assign-identity '[system]' -o none && ok "$a"
  done
  az webapp deployment slot create -g $RG -n $WEB --slot staging --configuration-source $WEB -o none && ok "$WEB/staging slot"
  az webapp identity assign -g $RG -n $WEB --slot staging -o none
  CONN=$(az monitor app-insights component show -g $RG -a $AI --query connectionString -o tsv)
  # Slow first boots on a shared S1: give containers 20 minutes, keep SQLite files in the writable /home folder
  for a in $WEB $CAT $ORD; do az webapp config appsettings set -g $RG -n $a -o none --settings WEBSITES_CONTAINER_START_TIME_LIMIT=1200 WEBSITES_PORT=8080; done
  az webapp config appsettings set -g $RG -n $WEB --slot staging -o none --settings WEBSITES_CONTAINER_START_TIME_LIMIT=1200 WEBSITES_PORT=8080
  az webapp config set -g $RG -n $WEB --web-sockets-enabled true --always-on true -o none
  az webapp config set -g $RG -n $WEB --slot staging --web-sockets-enabled true -o none
  az webapp config appsettings set -g $RG -n $CAT -o none --settings APPLICATIONINSIGHTS_CONNECTION_STRING="$CONN" \
        Search__Endpoint=https://$SRCH.search.windows.net "ConnectionStrings__Catalog=Data Source=/home/catalog.db"
  az webapp config appsettings set -g $RG -n $ORD -o none --settings APPLICATIONINSIGHTS_CONNECTION_STRING="$CONN" \
     "ConnectionStrings__Orders=Server=$SQL.database.windows.net;Database=orders;Authentication=Active Directory Default;Encrypt=True" \
     Services__Catalog=https://$CAT.azurewebsites.net ServiceBus__Namespace=$SB.servicebus.windows.net
  for s in "" "--slot staging"; do
  az webapp config appsettings set -g $RG -n $WEB $s -o none --settings APPLICATIONINSIGHTS_CONNECTION_STRING="$CONN" \
     KeyVault__Uri=https://$KV.vault.azure.net/ AppConfig__Endpoint=https://$AC.azconfig.io \
     Cosmos__Endpoint=https://$COS.documents.azure.com:443/ "ConnectionStrings__Shop=Data Source=/home/shopswift.db" Storage__BlobUrl=https://$ST.blob.core.windows.net \
     Services__Catalog=https://$CAT.azurewebsites.net Services__Orders=https://$ORD.azurewebsites.net
  done; ok "app settings: endpoints only, no secrets" ;;
roles)
  say "Managed identities get exactly the access they need"
  for s in "" staging; do
    W=$( [ -z "$s" ] && pid $WEB || az webapp identity show -g $RG -n $WEB --slot staging --query principalId -o tsv )
    role $W "Key Vault Secrets User" $(az keyvault show -n $KV --query id -o tsv) "web${s:+/$s}"
    role $W "App Configuration Data Reader" $(az appconfig show -n $AC --query id -o tsv) "web${s:+/$s}"
    role $W "Storage Blob Data Contributor" $(az storage account show -n $ST --query id -o tsv) "web${s:+/$s}"
    az cosmosdb sql role assignment create -g $RG -a $COS --role-definition-id 00000000-0000-0000-0000-000000000002 \
       --principal-id $W --scope "/" -o none && ok "Cosmos DB Data Contributor → web${s:+/$s}"
  done
  role $(pid $ORD) "Azure Service Bus Data Sender" $(az servicebus queue show -g $RG --namespace-name $SB -n order-placed --query id -o tsv) "orders"
  SID=$(az search service show -g $RG -n $SRCH --query id -o tsv)
  role $(pid $CAT) "Search Index Data Contributor" $SID "catalog"; role $(pid $CAT) "Search Service Contributor" $SID "catalog" ;;
dbusers)
  say "Database users for the managed identities (no passwords)"
  command -v sqlcmd >/dev/null || { mkdir -p ~/bin; curl -sSL https://github.com/microsoft/go-sqlcmd/releases/latest/download/sqlcmd-linux-amd64.tar.bz2 | tar -xj -C ~/bin; export PATH=~/bin:$PATH; }
  az sql server firewall-rule create -g $RG -s $SQL -n cloudshell --start-ip-address $(curl -s https://api.ipify.org) --end-ip-address $(curl -s https://api.ipify.org) -o none
  sqlcmd -S $SQL.database.windows.net -d orders --authentication-method ActiveDirectoryDefault -Q \
    "CREATE USER [$ORD] FROM EXTERNAL PROVIDER; ALTER ROLE db_owner ADD MEMBER [$ORD];" && ok "SQL user $ORD"
  ;;
pg)
  # Optional: PostgreSQL for Catalog. Free-trial subscriptions often can't create Flexible Server
  # (SkuNotAvailable in every region we tried); without it Catalog keeps SQLite on the App Service disk.
  say "PostgreSQL Flexible Server (B1ms) for Catalog"
  # The CLI's postgres commands crash in this CLI version, so PostgreSQL comes from our Bicep file
  az deployment group create -g $RG -n postgres -f infra/postgres.bicep -p location=${PGLOC:-southeastasia} serverName=$PG adminObjectId=$(me) \
     adminName="ShopSwift admin" -o none && ok "$PG (Entra-only auth, admin, database 'catalog')"
  az postgres flexible-server firewall-rule create -g $RG -n $PG -r cloudshell --start-ip-address $(curl -s https://api.ipify.org) -o none
  export PGPASSWORD=$(az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv)
  psql "host=$PG.postgres.database.azure.com dbname=postgres user='ShopSwift admin' sslmode=require" -qc \
    "select * from pgaadauth_create_principal('$CAT', false, false);" -c "GRANT ALL ON DATABASE catalog TO \"$CAT\";" >/dev/null
  psql "host=$PG.postgres.database.azure.com dbname=catalog user='ShopSwift admin' sslmode=require" -qc "GRANT ALL ON SCHEMA public TO \"$CAT\";" && ok "PostgreSQL role $CAT"
  az webapp config appsettings set -g $RG -n $CAT -o none --settings \
     "ConnectionStrings__Catalog=Host=$PG.postgres.database.azure.com;Database=catalog;Username=$CAT;Ssl Mode=Require" ;;
deploy)
  say "Publish and deploy the three services"
  for p in Catalog.Api:$CAT Orders.Api:$ORD; do
    d=${p%%:*}; a=${p##*:}
    dotnet publish src/ShopSwift.$d -c Release -o /tmp/pub/$d --nologo -v q && (cd /tmp/pub/$d && zip -qr /tmp/pub/$d.zip .)
    az webapp deploy -g $RG -n $a --src-path /tmp/pub/$d.zip --type zip --async true -o none && ok "$a deployed"
  done
  dotnet publish src/ShopSwift.Web -c Release -o /tmp/pub/Web --nologo -v q && (cd /tmp/pub/Web && zip -qr /tmp/pub/Web.zip .)
  az webapp deploy -g $RG -n $WEB --slot staging --src-path /tmp/pub/Web.zip --type zip --async true -o none && ok "web → staging slot" ;;
smoke)
  say "Smoke test the staging slot, then swap"
  for i in $(seq 30); do curl -fs https://$WEB-staging.azurewebsites.net/health && break; sleep 5; done; echo
  curl -s https://$WEB-staging.azurewebsites.net/api/info; echo
  az webapp deployment slot swap -g $RG -n $WEB --slot staging --target-slot production -o none && ok "swapped into production"
  curl -s https://$WEB.azurewebsites.net/api/info; echo
  curl -s -X POST https://$CAT.azurewebsites.net/search/reindex; echo ;;
functions)
  say "Function app (Flex Consumption) for the saga + thumbnails"
  az functionapp create -g $RG -n $FN -s $ST --flexconsumption-location $LOC --runtime dotnet-isolated --runtime-version 10.0 \
     --assign-identity '[system]' -o none && ok "$FN"
  F=$(az functionapp identity show -g $RG -n $FN --query principalId -o tsv)
  role $F "Azure Service Bus Data Receiver" $(az servicebus queue show -g $RG --namespace-name $SB -n order-placed --query id -o tsv) "functions"
  role $F "Storage Blob Data Contributor" $(az storage account show -n $ST --query id -o tsv) "functions"
  az functionapp config appsettings set -g $RG -n $FN -o none --settings ServiceBus__fullyQualifiedNamespace=$SB.servicebus.windows.net \
     Services__Catalog=https://$CAT.azurewebsites.net Services__Orders=https://$ORD.azurewebsites.net Storage__BlobUrl=https://$ST.blob.core.windows.net \
     APPLICATIONINSIGHTS_CONNECTION_STRING="$(az monitor app-insights component show -g $RG -a $AI --query connectionString -o tsv)"
  dotnet publish src/ShopSwift.Notifications -c Release -o /tmp/pub/Fn --nologo -v q && (cd /tmp/pub/Fn && zip -qr /tmp/pub/Fn.zip .)
  az functionapp deployment source config-zip -g $RG -n $FN --src /tmp/pub/Fn.zip -o none && ok "functions deployed"
  az functionapp function list -g $RG -n $FN --query "[].name" -o tsv | sed 's#.*/#  • #' ;;
events)
  say "Event Grid: new photo → MakeThumbnail"
  az eventgrid system-topic create -g $RG -n $ST-events -l $LOC --topic-type Microsoft.Storage.StorageAccounts \
     --source $(az storage account show -n $ST --query id -o tsv) -o none && ok "system topic"
  az eventgrid system-topic event-subscription create -g $RG --system-topic-name $ST-events -n new-product-images \
     --endpoint-type azurefunction --endpoint $(az functionapp show -g $RG -n $FN --query id -o tsv)/functions/MakeThumbnail \
     --included-event-types Microsoft.Storage.BlobCreated --subject-begins-with /blobServices/default/containers/products/ -o none && ok "subscription new-product-images"
  say "Logic App: refund workflow"
  az deployment group create -g $RG -f infra/logicapp-refund.bicep -p ordersApiUrl=https://$ORD.azurewebsites.net -o none && ok "la-shopswift-refunds"
  URL=$(az deployment group show -g $RG -n logicapp-refund --query properties.outputs.triggerUrl.value -o tsv)
  az webapp config appsettings set -g $RG -n $WEB -o none --settings LogicApps__RefundUrl="$URL" && ok "trigger URL stored as an app setting (not printed)" ;;
gateway)
  say "API Management (Consumption)"
  az deployment group create -g $RG -f infra/apim.bicep -p apimName=$APIM publisherEmail=admin@shopswift.example \
     catalogUrl=https://$CAT.azurewebsites.net ordersUrl=https://$ORD.azurewebsites.net -o none 2>/tmp/apim.err && ok "$APIM" || echo "✖ deployment failed (details in /tmp/apim.err)"
  GW=https://$APIM.azure-api.net
  KEY=$(az rest --method post --uri "$(az group show -n $RG --query id -o tsv)/providers/Microsoft.ApiManagement/service/$APIM/subscriptions/shop-web/listSecrets?api-version=2024-05-01" --query primaryKey -o tsv)
  curl -s -o /dev/null -w "GET /catalog/products          → %{http_code}\n" $GW/catalog/products
  curl -s -o /dev/null -w "GET /orders/health (no key)    → %{http_code}\n" $GW/orders/health
  curl -s -o /dev/null -w "GET /orders/health (with key)  → %{http_code}\n" -H "Ocp-Apim-Subscription-Key: $KEY" $GW/orders/health
  printf 'Rate limit, 15 calls with key: '; for i in $(seq 15); do curl -s -o /dev/null -w '%{http_code} ' -H "Ocp-Apim-Subscription-Key: $KEY" $GW/orders/health; done | tr ' ' '\n' | sort | uniq -c | tr '\n' ' '; echo ;;
admin)
  say "Static Web App: admin stock page"
  az staticwebapp create -g $RG -n $SWA -l eastasia --sku Free -o none && ok "$SWA"
  echo "export const apiBase = 'https://$APIM.azure-api.net';" > src/admin/config.js
  TOKEN=$(az staticwebapp secrets list -g $RG -n $SWA --query properties.apiKey -o tsv)
  npx -y @azure/static-web-apps-cli@latest deploy src/admin --deployment-token "$TOKEN" --env production >/dev/null 2>&1 && ok "admin site deployed"
  echo "https://$(az staticwebapp show -g $RG -n $SWA --query defaultHostname -o tsv)" ;;
aks)
  say "Containers: ACR build + one-node AKS"
  az acr create -g $RG -n acrss$SUF --sku Basic -o none && ok "acrss$SUF"
  for s in web:ShopSwift.Web catalog:ShopSwift.Catalog.Api orders:ShopSwift.Orders.Api; do
    az acr build -r acrss$SUF -t shopswift-${s%%:*}:v1 -f src/${s##*:}/Dockerfile . --no-logs -o none && ok "image shopswift-${s%%:*}:v1"
  done
  az aks create -g $RG -n aks-ss-$SUF -l $LOC --tier free -c 1 -s Standard_B2s --attach-acr acrss$SUF --generate-ssh-keys -o none && ok "aks-ss-$SUF"
  az aks get-credentials -g $RG -n aks-ss-$SUF --overwrite-existing -o none
  sed -e "s#REGISTRY#acrss$SUF.azurecr.io#g; s#:latest#:v1#g" k8s/shopswift.yaml | kubectl apply -f -
  kubectl -n shopswift rollout status deploy/web --timeout=300s
  kubectl -n shopswift get pods,svc ;;
info)
  echo "store:   https://$WEB.azurewebsites.net"
  echo "catalog: https://$CAT.azurewebsites.net   orders: https://$ORD.azurewebsites.net"
  echo "gateway: https://$APIM.azure-api.net" ;;
list)
  az resource list -g $RG --query "[].{name:name, type:type}" -o table | sed 's#Microsoft\.##' ;;
delete)
  say "Delete everything"
  az group delete -n $RG --yes && ok "$RG deleted"
  az keyvault purge -n $KV -l $LOC 2>/dev/null && ok "Key Vault purged (soft delete)" || true
  az rest --method delete --url "/subscriptions/$(az account show --query id -o tsv)/providers/Microsoft.ApiManagement/locations/$LOC/deletedservices/$APIM?api-version=2022-08-01" -o none 2>/dev/null && ok "API Management purged" || true
  az group list --query "[?name=='$RG']" -o table; ok "nothing left" ;;
*) echo "usage: $0 rg|data|secrets|messaging|search|compute|roles|dbusers|deploy|smoke|functions|events|gateway|admin|aks|info|list|delete" ;;
esac
