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

kube-state-metrics ──┐
node-exporter ───────┼─ scrape ──► Prometheus (:9090)
otel-collector :8888 ┘

Grafana (:3000) ──► Prometheus (PromQL)
```

Manifests live under [`deploy/k8s/base/platform/`](../../deploy/k8s/base/platform/):

| Component | Purpose |
|-----------|---------|
| `otel-collector.yaml` | OTLP ingress; fan-out |
| `prometheus.yaml` | App OTLP + cluster scrape targets |
| `grafana.yaml` | Dashboards + datasource provisioning |
| `aspire-dashboard.yaml` | Live traces/logs UI |

Cluster exporters (Helm, not in kustomize base):

| Helm release | Chart | Scraped as |
|--------------|-------|------------|
| `kube-state-metrics` | `prometheus-community/kube-state-metrics` | `kube-state-metrics:8080` |
| `node-exporter` | `prometheus-community/prometheus-node-exporter` | `node-exporter:9100` |

Use `fullnameOverride` so Service DNS matches `prometheus.yaml`. Minikube stage installs these via `deploy-minikube-stage.ps1`.

## What runs where

| Environment | Metrics | Traces / logs |
|-------------|---------|---------------|
| Local Aspire (`src/AppHost`) | Aspire dashboard | Aspire dashboard |
| Kubernetes (this doc) | Prometheus + Grafana (OTLP apps + cluster exporters) | Aspire dashboard |
| Azure ACA (`azd up`) | App Insights | App Insights / Log Analytics |

## Prerequisites

Before `kubectl apply -k deploy/k8s/base/platform`:

| Secret | Namespace | Keys |
|--------|-----------|------|
| `aspire-secrets` | `myapp-platform` | `otlp-key` (and optional `otlp-header`) |
| `grafana-secrets` | `myapp-platform` | `admin-password` |

Contracts: [`deploy/k8s/contracts/`](../../deploy/k8s/contracts/) (`secret-keys.aspire-secrets.yaml`, `secret-keys.grafana-secrets.yaml`).

Minikube stage: `.\scripts\deploy-minikube-stage.ps1` generates `stage-dev-secrets.yaml` (gitignored) including `grafana-secrets`, then restarts Redis / Aspire / otel-collector so secret env stays in sync.

## Deploy order

1. Namespaces + secrets
2. Helm: ingress, cert-manager, Dapr, **kube-state-metrics**, **node-exporter**
3. `kubectl apply -k deploy/k8s/base/platform`
4. Dapr components, SQL, apps overlays

## Access (ClusterIP)

All UIs are internal. Use port-forward from your workstation:

```powershell
kubectl port-forward -n myapp-platform svc/grafana 3000:3000
kubectl port-forward -n myapp-platform svc/prometheus 9090:9090
kubectl port-forward -n myapp-platform svc/aspire-dashboard 18888:18888
```

Minikube: deploy script starts these forwards unless `-NoPortForward`.

- **Grafana:** http://localhost:3000 — user `admin`, password from `grafana-secrets`
- **Prometheus:** http://localhost:9090 — check **Status → Targets** and query `up`
- **Aspire:** http://localhost:18888 — traces/logs after hitting the gateway

## Application configuration

Apps export OTLP via shared `AddServiceDefaults` (no code change required for this stack). Kubernetes sets:

```text
OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector.myapp-platform.svc.cluster.local:4317
```

Dapr tracing targets the same collector (`deploy/k8s/base/dapr/components/dapr-config.yaml`).

HTTP ASP.NET metrics appear in Prometheus as `http_server_request_duration_seconds_*` (unit suffix from OTLP→Prometheus translation). Allow ~60–90s after traffic for the .NET OTLP metrics export interval.

## Starter dashboards

Grafana provisions under folder **ERP**:

1. **ERP ASP.NET / OpenTelemetry** (`uid: erp-aspnet-otel`)
   - HTTP request rate / p95 by `service_name`
   - `up` scrape targets
2. **ERP Kubernetes cluster** (`uid: erp-k8s-cluster`)
   - Node CPU / memory
   - Running pods by namespace
   - Unavailable deployment replicas
   - Cluster exporter `up`

## AWS / OCI (OpenTofu)

Cluster provisioning stays in `deploy/aws/tofu` and `deploy/oci/tofu`. Monitoring manifests come from shared `deploy/k8s/base/platform`.

Cluster exporters are installed by:

- Minikube: `scripts/deploy-minikube-stage.ps1`
- CI: `.github/actions/install-cluster-metrics-exporters` (used by `deploy-aws-k8s.yml` and `deploy-oci-k8s.yml` on `apply`)
- Manual: `./scripts/install-cluster-metrics-exporters.sh myapp-platform`

OCI CI also applies `deploy/k8s/base/platform` (in addition to `deploy/oci/k8s/platform`) so Prometheus/Grafana/otel match AWS.

Create `aspire-secrets` and `grafana-secrets` in `myapp-platform` before platform apply (manual secrets or External Secrets on prod overlays).

**Sizing:** Prometheus, Grafana, collector, and exporters add roughly 700Mi–1.5Gi RAM beyond app workloads. Free-tier EKS (`t3.small`) may need [`deploy/k8s/overlays/minikube/patch-prometheus-resources.yaml`](../../deploy/k8s/overlays/minikube/patch-prometheus-resources.yaml) / [`patch-grafana-resources.yaml`](../../deploy/k8s/overlays/minikube/patch-grafana-resources.yaml) as a reference for smaller requests, or larger node types.

## Troubleshooting

| Symptom | Check |
|---------|--------|
| Empty Grafana HTTP panels | Metric names must be `http_server_request_duration_seconds_*`; generate traffic; wait ~1m |
| Flat HTTP counters | Collector logs for `otlphttp/prometheus`; restart `otel-collector` + apps |
| Aspire traces 401 | `aspire-secrets.otlp-key` must match dashboard env — restart `aspire-dashboard` and `otel-collector` after secret apply |
| Collector crash loop | ConfigMap syntax (`service.telemetry.metrics.readers`, not deprecated `address`) |
| Cluster metrics missing | Helm releases installed; Prometheus targets `kube-state-metrics` / `node-exporter` UP |
| Prometheus Pending PVC | Storage class on cloud cluster; for lab, adjust PVC or use emptyDir patch |

```powershell
kubectl get deploy,svc -n myapp-platform
kubectl get servicemonitors -A 2>$null
kubectl logs deploy/otel-collector -n myapp-platform --tail=80
kubectl logs deploy/prometheus -n myapp-platform --tail=50
```

In Prometheus UI: **Status → Targets** should list `prometheus`, `otel-collector`, `kube-state-metrics`, `node-exporter`.

## Out of scope

- Azure Monitor managed Prometheus / Azure Managed Grafana
- Prometheus/Grafana containers in AppHost for local `dotnet run`
- Full `kube-prometheus-stack` (Alertmanager, operator CRDs) — this repo uses a thin Prometheus + two Helm exporters instead
- Public Grafana ingress / SSO

## Related

- [`deploy/k8s/README.md`](../../deploy/k8s/README.md)
- [`deploy/k8s/overlays/minikube/README.md`](../../deploy/k8s/overlays/minikube/README.md)
- [`deploy/aws/k8s/README.md`](../../deploy/aws/k8s/README.md)
- [`deploy/oci/k8s/platform/README.md`](../../deploy/oci/k8s/platform/README.md)
