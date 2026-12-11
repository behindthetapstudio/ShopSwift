#!/bin/bash
# Episode 16, free route: run all of ShopSwift on a local Kubernetes cluster with kind.
# Images are built locally and loaded straight into the cluster's node: no registry needed.
set -euo pipefail
kind create cluster --name shopswift 2>/dev/null || true
for s in web:ShopSwift.Web catalog:ShopSwift.Catalog.Api orders:ShopSwift.Orders.Api; do
  name=${s%%:*}; proj=${s##*:}
  docker build -f src/$proj/Dockerfile -t shopswift-$name:local .
  kind load docker-image shopswift-$name:local --name shopswift
done
# REGISTRY/shopswift-x:latest  ->  shopswift-x:local, and never try to pull it
sed -e 's#REGISTRY/\(shopswift-[a-z]*\):latest#\1:local#g' -e 's#image: \(shopswift-.*:local\)#image: \1\n          imagePullPolicy: Never#' k8s/shopswift.yaml | kubectl apply -f -
kubectl -n shopswift rollout status deploy/web
echo "Open http://localhost:8080"
kubectl -n shopswift port-forward svc/web 8080:80
