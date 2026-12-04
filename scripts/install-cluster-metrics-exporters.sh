#!/usr/bin/env bash
# Install kube-state-metrics + node-exporter for shared Prometheus scrape targets
# (deploy/k8s/base/platform/prometheus.yaml). Idempotent helm upgrade --install.
set -euo pipefail

NAMESPACE="${1:-myapp-platform}"

helm repo add prometheus-community https://prometheus-community.github.io/helm-charts 2>/dev/null || true
helm repo update prometheus-community

helm upgrade --install kube-state-metrics prometheus-community/kube-state-metrics \
  --namespace "$NAMESPACE" \
  --create-namespace \
  --set fullnameOverride=kube-state-metrics \
  --wait --timeout 5m

helm upgrade --install node-exporter prometheus-community/prometheus-node-exporter \
  --namespace "$NAMESPACE" \
  --create-namespace \
  --set fullnameOverride=node-exporter \
  --wait --timeout 5m

echo "Cluster metrics exporters ready in namespace ${NAMESPACE}"
kubectl get svc -n "$NAMESPACE" kube-state-metrics node-exporter
