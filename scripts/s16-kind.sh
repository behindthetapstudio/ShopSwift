#!/bin/bash
# Episode 16, free route: run all of ShopSwift on a local Kubernetes cluster with kind + a local registry.
set -euo pipefail
docker run -d --restart=always -p 5001:5000 --name kind-registry registry:2 2>/dev/null || true
kind create cluster --name shopswift 2>/dev/null || true
docker network connect kind kind-registry 2>/dev/null || true
for s in web:ShopSwift.Web catalog:ShopSwift.Catalog.Api orders:ShopSwift.Orders.Api; do
  name=${s%%:*}; proj=${s##*:}
  docker build -f src/$proj/Dockerfile -t localhost:5001/shopswift-$name:latest .
  docker push localhost:5001/shopswift-$name:latest
done
sed 's#REGISTRY#localhost:5001#g' k8s/shopswift.yaml | kubectl apply -f -
kubectl -n shopswift rollout status deploy/web
kubectl -n shopswift port-forward svc/web 8080:80
