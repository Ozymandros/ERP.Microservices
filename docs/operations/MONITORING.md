# Monitoring (Kubernetes)

Metrics, traces, and dashboards for ERP workloads on Kubernetes (Minikube, EKS, OKE). Azure Container Apps continue to use Application Insights + Log Analytics; local Aspire (`dotnet run` from AppHost) uses the built-in Aspire dashboard only.

## Architecture

```text
Microservices / Gateway / Dapr
    │ OTLP gRPC :4317
    ▼
otel-collector (myapp-platform)
    ├─ metrics ──► Prometheus (:9090, OTLP receiver)
    ├─ traces ───► Aspire Dashboard (ApiKey)
    └─ logs ─────► Aspire Dashboard (ApiKey)

Grafana (:3000) ──► Prometheus (PromQL)
```

Manifests live under [`deploy/k8s/base/platform/`](../../deploy/k8s/base/platform/):

| Component | Purpose |
|-----------|---------|
| `otel-collector.yaml` | OTLP ingress; fan-out |
| `prometheus.yaml` | Longer-retention metrics |
| `grafana.yaml` | Dashboards + datasource provisioning |
| `aspire-dashboard.yaml` | Live traces/logs UI |

## What runs where

| Environment | Metrics | Traces / logs |
|-------------|---------|---------------|
| Local Aspire (`src/AppHost`) | Aspire dashboard | Aspire dashboard |
| Kubernetes (this doc) | Prometheus + Grafana | Aspire dashboard |
| Azure ACA (`azd up`) | App Insights | App Insights / Log Analytics |

## Prerequisites

Before `kubectl apply -k deploy/k8s/base/platform`:

| Secret | Namespace | Keys |
|--------|-----------|------|
| `aspire-secrets` | `myapp-platform` | `otlp-key` (and optional `otlp-header`) |
| `grafana-secrets` | `myapp-platform` | `admin-password` |

Contracts: [`deploy/k8s/contracts/`](../../deploy/k8s/contracts/) (`secret-keys.aspire-secrets.yaml`, `secret-keys.grafana-secrets.yaml`).

Minikube stage: `.\scripts\deploy-minikube-stage.ps1` generates `stage-dev-secrets.yaml` (gitignored) including `grafana-secrets`.

## Deploy order

Same as existing k8s docs:

1. Namespaces + secrets
2. `kubectl apply -k deploy/k8s/base/platform`
3. Dapr components, SQL, apps overlays

## Access (ClusterIP)

All UIs are internal. Use port-forward from your workstation:

```powershell
kubectl port-forward -n myapp-platform svc/grafana 3000:3000
kubectl port-forward -n myapp-platform svc/prometheus 9090:9090
kubectl port-forward -n myapp-platform svc/aspire-dashboard 18888:18888
```

Minikube: deploy script starts these forwards unless `-NoPortForward`.

- **Grafana:** http://localhost:3000 — user `admin`, password from `grafana-secrets`
- **Prometheus:** http://localhost:9090 — check **Status → TSDB** and query `up`
- **Aspire:** http://localhost:18888 — traces/logs after hitting the gateway

## Application configuration

Apps export OTLP via shared `AddServiceDefaults` (no code change required for this stack). Kubernetes sets:

```text
OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector.myapp-platform.svc.cluster.local:4317
```

Dapr tracing targets the same collector (`deploy/k8s/base/dapr/components/dapr-config.yaml`).

## Starter dashboard

Grafana provisions **ERP ASP.NET / OpenTelemetry** (`uid: erp-aspnet-otel`) with:

- HTTP request rate by `service_name`
- HTTP duration p95
- `up` targets (Prometheus + collector scrape)

After traffic via the gateway, allow 1–2 scrape intervals for panels to populate.

## AWS / OCI (OpenTofu)

Cluster provisioning stays in `deploy/aws/tofu` and `deploy/oci/tofu`. Monitoring is included when you apply shared k8s overlays (`deploy/aws/k8s/overlays/*` → `deploy/k8s/overlays/dev|prod`).

Create `aspire-secrets` and `grafana-secrets` in `myapp-platform` before platform apply (manual secrets or External Secrets on prod overlays).

**Sizing:** Prometheus, Grafana, and the collector add roughly 500Mi–1Gi RAM beyond app workloads. Free-Tier EKS (`t3.small`) may need [`deploy/k8s/overlays/minikube/patch-prometheus-resources.yaml`](../../deploy/k8s/overlays/minikube/patch-prometheus-resources.yaml) / [`patch-grafana-resources.yaml`](../../deploy/k8s/overlays/minikube/patch-grafana-resources.yaml) as a reference for smaller requests, or larger node types.

## Troubleshooting

| Symptom | Check |
|---------|--------|
| Empty Grafana | Collector and Prometheus pods ready; generate traffic; verify `otel-collector` deployment |
| Aspire traces empty | `aspire-secrets.otlp-key` matches dashboard; collector logs |
| Collector crash loop | ConfigMap syntax; Aspire dashboard reachable on `4317` |
| Prometheus Pending PVC | Storage class on cloud cluster; for lab, adjust PVC or use emptyDir patch |
| Metrics missing in Prom | Prometheus started with `--web.enable-otlp-receiver`; collector metrics pipeline |

```powershell
kubectl get deploy -n myapp-platform
kubectl logs deploy/otel-collector -n myapp-platform --tail=80
kubectl logs deploy/prometheus -n myapp-platform --tail=50
```

## Out of scope

- Azure Monitor managed Prometheus / Azure Managed Grafana
- Prometheus/Grafana containers in AppHost for local `dotnet run`
- `kube-prometheus-stack` (node-exporter, Alertmanager)
- Public Grafana ingress / SSO

## Related

- [`deploy/k8s/README.md`](../../deploy/k8s/README.md)
- [`deploy/k8s/overlays/minikube/README.md`](../../deploy/k8s/overlays/minikube/README.md)
- [`deploy/aws/k8s/README.md`](../../deploy/aws/k8s/README.md)