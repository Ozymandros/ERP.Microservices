# Minikube stage-test overlay

Non-production local Kubernetes profile for smoke-testing manifests, Dapr, SQL bootstrap, and gateway routing.

**Not for production.** Stage credentials live only in **`stage-dev-secrets.yaml`** (gitignored). On first deploy, [`deploy-minikube-stage.ps1`](../../../scripts/deploy-minikube-stage.ps1) generates that file with random fixture passwords. Template: [`stage-dev-secrets.example.yaml`](stage-dev-secrets.example.yaml) (placeholders only — safe to commit). Do not commit `stage-dev-secrets.yaml`.

## Quick start

From repository root:

```powershell
.\scripts\deploy-minikube-stage.ps1
```

Core subset (faster — auth + gateway + platform + SQL):

```powershell
.\scripts\deploy-minikube-stage.ps1 -Profile Core
```

Teardown (recommended):

```powershell
.\scripts\teardown-minikube-stage.ps1
```

Destroy the Minikube VM as well:

```powershell
.\scripts\teardown-minikube-stage.ps1 -DeleteMinikube -Wait -Force
```

Shortcut (delegates to teardown script):

```powershell
.\scripts\deploy-minikube-stage.ps1 -Teardown
```

## Secrets (local only)

| File | In git? |
|------|---------|
| `stage-dev-secrets.example.yaml` | Yes — structure and placeholder values |
| `stage-dev-secrets.yaml` | **No** — listed in `.gitignore` |

First `.\scripts\deploy-minikube-stage.ps1` run creates `stage-dev-secrets.yaml` with random dev passwords. To rotate: delete that file and deploy again (recreates DB/Redis credentials in the file only — you may need to reset SQL/Redis in the cluster if passwords drift).

Manual `kubectl apply -k` without the script: copy the example and replace every `replace-with-...` value, or run the deploy script once with `-SkipBuild -SkipHelm` after Minikube is up.

## Prerequisites

- [Minikube](https://minikube.sigs.k8s.io/docs/start/) (Docker driver recommended on Windows)
- kubectl, Helm 3, Docker
- ~12 GB RAM allocated to Minikube (`-MinikubeMemoryMb` default: 12288)
- Optional: [Dapr CLI](https://docs.dapr.io/getting-started/install-dapr-cli/)

## After deploy

1. Add hosts entry (run as Administrator if needed):

   ```text
   <minikube-ip> gateway.local
   ```

   The script prints the IP from `minikube ip`.

2. Open gateway (HTTPS, self-signed cert): `https://gateway.local/health`

3. Monitoring UIs — started automatically by `deploy-minikube-stage.ps1` (unless `-NoPortForward`):

   | Service | URL |
   |---------|-----|
   | Aspire dashboard | http://localhost:18888 |
   | Grafana | http://localhost:3000 (admin + password in `stage-dev-secrets.yaml`, `grafana-secrets`) |
   | Prometheus | http://localhost:9090 |

   Manual port-forwards:

   ```powershell
   kubectl port-forward -n myapp-platform svc/aspire-dashboard 18888:18888
   kubectl port-forward -n myapp-platform svc/grafana 3000:3000
   kubectl port-forward -n myapp-platform svc/prometheus 9090:9090
   ```

   See [docs/operations/MONITORING.md](../../../../docs/operations/MONITORING.md).

## What this overlay changes

| Item | Change |
|------|--------|
| SQL Server | Lower CPU/RAM via `overlays/minikube/sql` patch (base manifest keeps prod-sized defaults) |
| Images | `myapp-<service>:minikube-stage` (built into Minikube Docker) |
| Secrets / ConfigMap | Local `stage-dev-secrets.yaml` (generated or copy from `.example.yaml`) + `app-config` |
| Redis secret | Duplicated in `myapp-platform` and `myapp-apps` (Dapr + Redis pod) |

## Omitted by design

- Audit / Agentic services (not in `deploy/k8s/base/apps` yet)
- External Secrets Operator, backups, production TLS
- Real GHCR image pulls (local build only unless `-SkipBuild`)
