#!/usr/bin/env pwsh
<#
.SYNOPSIS
  Optional stage-test deploy of ERP manifests to local Minikube (not production).

.DESCRIPTION
  - Starts Minikube (Docker driver) with enough RAM for SQL Server
  - Installs ingress-nginx, cert-manager, Dapr via Helm
  - Applies deploy/k8s/overlays/minikube (or minikube-core) with dev secrets
  - Builds service images into Minikube's Docker daemon

.EXAMPLE
  .\scripts\deploy-minikube-stage.ps1

.EXAMPLE
  .\scripts\deploy-minikube-stage.ps1 -Profile Core -SkipBuild

.EXAMPLE
  .\scripts\deploy-minikube-stage.ps1 -Teardown
#>
[CmdletBinding()]
param(
    [ValidateSet('Full', 'Core')]
    [string] $Profile = 'Full',

    [switch] $Teardown,
    [switch] $ResetSqlData,
    [switch] $SkipMinikubeStart,
    [switch] $SkipHelm,
    [switch] $SkipBuild,
    [switch] $SkipApply,
    [switch] $SkipWait,
    [switch] $NoPortForward,

    [string] $MinikubeProfile = 'minikube',
    [int] $MinikubeMemoryMb = 6144,
    [int] $MinikubeCpus = 4,
    [string] $ImageTag = 'minikube-stage',
    [string[]] $Services,

    [int] $SqlReadyTimeoutSec = 600,
    [int] $AppReadyTimeoutSec = 900
)

$ErrorActionPreference = 'Stop'

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$OverlayFull = Join-Path $RepoRoot 'deploy/k8s/overlays/minikube'
$OverlayCore = Join-Path $RepoRoot 'deploy/k8s/overlays/minikube-core'
$DaprComponentsDir = Join-Path $RepoRoot 'deploy/k8s/base/dapr/components'

$K8sServicesFull = @(
    'auth-service', 'billing-service', 'inventory-service', 'orders-service',
    'purchasing-service', 'sales-service', 'crm-service', 'projects-service', 'gateway'
)
$K8sServicesCore = @('auth-service', 'gateway')

$ServiceDockerfiles = @{
    'auth-service'      = 'src/MyApp.Auth/MyApp.Auth.API/Dockerfile'
    'billing-service'   = 'src/MyApp.Billing/MyApp.Billing.API/Dockerfile'
    'inventory-service' = 'src/MyApp.Inventory/MyApp.Inventory.API/Dockerfile'
    'orders-service'    = 'src/MyApp.Orders/MyApp.Orders.API/Dockerfile'
    'purchasing-service'= 'src/MyApp.Purchasing/MyApp.Purchasing.API/Dockerfile'
    'sales-service'     = 'src/MyApp.Sales/MyApp.Sales.API/Dockerfile'
    'crm-service'       = 'src/MyApp.Crm/MyApp.Crm.API/Dockerfile'
    'projects-service'  = 'src/MyApp.Projects/MyApp.Projects.API/Dockerfile'
    'gateway'           = 'src/ErpApiGateway/Dockerfile'
}

function Write-Title([string] $Text) {
    Write-Host ""
    Write-Host "=== $Text ===" -ForegroundColor Cyan
}

function Write-Ok([string] $Text) { Write-Host "  OK  $Text" -ForegroundColor Green }
function Write-Warn2([string] $Text) { Write-Host "  !!  $Text" -ForegroundColor Yellow }
function Write-Err([string] $Text) { Write-Host "  XX  $Text" -ForegroundColor Red }

function Assert-Command([string] $Name) {
    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) {
        throw "Required command not found on PATH: $Name"
    }
}

function Invoke-KubectlQuiet {
    param([Parameter(Mandatory)][string[]] $KubectlArgs)
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'SilentlyContinue'
    try {
        return & kubectl @KubectlArgs 2>$null
    }
    finally {
        $ErrorActionPreference = $prev
    }
}

function Invoke-Checked {
    param(
        [scriptblock] $Block,
        [string] $FailureMessage
    )
    & $Block
    if ($LASTEXITCODE -ne 0) {
        throw $FailureMessage
    }
}

function Get-OverlayPath {
    if ($Profile -eq 'Core') { return $OverlayCore }
    return $OverlayFull
}

function Get-ServicesToBuild {
    $catalog = if ($Profile -eq 'Core') { $K8sServicesCore } else { $K8sServicesFull }
    if ($Services -and $Services.Count -gt 0) {
        $catalog = $Services | ForEach-Object { $_.Trim() }
        foreach ($s in $catalog) {
            if (-not $ServiceDockerfiles.ContainsKey($s)) {
                throw "Unknown service '$s'. Valid: $($ServiceDockerfiles.Keys -join ', ')"
            }
        }
    }
    return $catalog
}

function Install-HelmRelease {
    param(
        [string] $Release,
        [string] $Chart,
        [string] $Namespace,
        [string[]] $Set = @()
    )
    $helmArgs = @(
        'upgrade', '--install', $Release, $Chart,
        '--namespace', $Namespace,
        '--create-namespace',
        '--wait', '--timeout', '10m'
    )
    foreach ($s in $Set) {
        $helmArgs += '--set', $s
    }

    Write-Host "  helm $($helmArgs -join ' ')" -ForegroundColor DarkGray
    helm @helmArgs
    if ($LASTEXITCODE -ne 0) { throw "Helm install failed: $Release" }
}

function Use-MinikubeDockerEnv {
    $envLines = minikube -p $MinikubeProfile docker-env --shell powershell 2>&1
    if ($LASTEXITCODE -ne 0) { throw "minikube docker-env failed: $envLines" }
    foreach ($line in $envLines) {
        if ($line -match '^\s*#\s*') { continue }
        if ($line -match '^\s*$') { continue }
        Invoke-Expression $line
    }
}

function Build-StageImages {
    param([string[]] $Names)

    Write-Title "Build images (tag: $ImageTag)"
    Push-Location $RepoRoot
    try {
        $env:DOCKER_BUILDKIT = '1'
        Use-MinikubeDockerEnv

        $base = docker images myapp-microservices-base:10.0 --format '{{.Repository}}:{{.Tag}}' 2>$null
        if (-not ($base -match 'myapp-microservices-base:10.0')) {
            Write-Host "  Building shared base image..." -ForegroundColor Yellow
            docker build -f docker/microservices-base.Dockerfile -t myapp-microservices-base:10.0 .
            if ($LASTEXITCODE -ne 0) { throw 'Base image build failed' }
        }
        else {
            Write-Ok 'Base image myapp-microservices-base:10.0 already present'
        }

        foreach ($name in $Names) {
            $dockerfile = $ServiceDockerfiles[$name]
            $image = "myapp-$name`:$ImageTag"
            Write-Host "  Building $image ..." -ForegroundColor Yellow
            docker build -f $dockerfile -t $image .
            if ($LASTEXITCODE -ne 0) { throw "Docker build failed for $name" }
            Write-Ok $image
        }
    }
    finally {
        Pop-Location
    }
}

function Wait-SqlReady {
    Write-Title "Wait for SQL Server"
    $namespace = 'myapp-apps'
    $label = 'app.kubernetes.io/name=sqlserver'
    $deadline = (Get-Date).AddSeconds($SqlReadyTimeoutSec)
    $podName = $null

    while ((Get-Date) -lt $deadline) {
        $podName = Invoke-KubectlQuiet -KubectlArgs @(
            'get', 'pod', '-n', $namespace, '-l', $label,
            '-o', 'jsonpath={.items[0].metadata.name}'
        )
        if ($podName) { break }
        Write-Host '  Waiting for sqlserver pod to be created...' -ForegroundColor DarkGray
        Start-Sleep -Seconds 5
    }
    if (-not $podName) {
        throw "SQL Server pod was not created within ${SqlReadyTimeoutSec}s. Check: kubectl get sts,pvc -n $namespace"
    }

    while ((Get-Date) -lt $deadline) {
        $phase = Invoke-KubectlQuiet -KubectlArgs @(
            'get', 'pod', $podName, '-n', $namespace,
            '-o', 'jsonpath={.status.phase}'
        )
        $ready = Invoke-KubectlQuiet -KubectlArgs @(
            'get', 'pod', $podName, '-n', $namespace,
            '-o', 'jsonpath={.status.containerStatuses[0].ready}'
        )
        if ($phase -eq 'Running' -and $ready -eq 'true') {
            Write-Ok "SQL Server pod is ready ($podName)"
            return
        }

        $waiting = Invoke-KubectlQuiet -KubectlArgs @(
            'get', 'pod', $podName, '-n', $namespace,
            '-o', 'jsonpath={.status.containerStatuses[0].state.waiting.reason}'
        )
        $suffix = if ($waiting) { " waiting=$waiting" } else { '' }
        Write-Host "  $podName phase=$phase ready=$ready$suffix" -ForegroundColor DarkGray
        Start-Sleep -Seconds 10
    }

    throw "SQL Server not ready within ${SqlReadyTimeoutSec}s. Check: kubectl describe pod -n $namespace $podName"
}

function Wait-BootstrapJob {
    Write-Title "Wait for database bootstrap job"
    $job = 'sql-bootstrap-databases'
    $deadline = (Get-Date).AddSeconds(300)
    while ((Get-Date) -lt $deadline) {
        $succeeded = Invoke-KubectlQuiet -KubectlArgs @(
            'get', 'job', $job, '-n', 'myapp-apps', '-o', 'jsonpath={.status.succeeded}'
        )
        $failed = Invoke-KubectlQuiet -KubectlArgs @(
            'get', 'job', $job, '-n', 'myapp-apps', '-o', 'jsonpath={.status.failed}'
        )
        if ($succeeded -eq '1') {
            Write-Ok 'Bootstrap job completed'
            return
        }
        if ($failed -and [int]$failed -ge 1) {
            Invoke-KubectlQuiet -KubectlArgs @('logs', '-n', 'myapp-apps', "job/$job", '--tail=80') | Out-Host
            throw 'Bootstrap job failed - see logs above'
        }
        Start-Sleep -Seconds 5
    }
    Write-Warn2 'Bootstrap job still running; apps may retry migrations until DBs exist'
}

function Restart-BuiltDeployments {
    param([string[]] $Names)

    if ($Names.Count -eq 0) { return }

    Write-Title 'Restart deployments (pick up rebuilt :minikube-stage images)'
    foreach ($name in $Names) {
        Write-Host "  rollout restart deployment/$name ..." -ForegroundColor Yellow
        kubectl rollout restart "deployment/$name" -n myapp-apps
        if ($LASTEXITCODE -ne 0) { throw "rollout restart failed: $name" }
    }

    foreach ($name in $Names) {
        Write-Host "  Waiting for deployment/$name ..." -ForegroundColor DarkGray
        kubectl rollout status "deployment/$name" -n myapp-apps --timeout="${AppReadyTimeoutSec}s"
        if ($LASTEXITCODE -ne 0) { throw "rollout status failed: $name" }
        Write-Ok "$name restarted"
    }
}

function Wait-AppDeployments {
    param([string[]] $Names)
    Write-Title "Wait for application deployments"
    $deadline = (Get-Date).AddSeconds($AppReadyTimeoutSec)
    foreach ($name in $Names) {
        while ((Get-Date) -lt $deadline) {
            $ready = Invoke-KubectlQuiet -KubectlArgs @(
                'get', 'deploy', $name, '-n', 'myapp-apps', '-o', 'jsonpath={.status.readyReplicas}'
            )
            $desired = Invoke-KubectlQuiet -KubectlArgs @(
                'get', 'deploy', $name, '-n', 'myapp-apps', '-o', 'jsonpath={.spec.replicas}'
            )
            if ($ready -eq $desired -and $ready -eq '1') {
                Write-Ok "$name ready"
                break
            }
            Write-Host "  $name ready=$ready/$desired ..." -ForegroundColor DarkGray
            Start-Sleep -Seconds 8
        }
    }
}

function Wait-AspireDashboard {
    Write-Title "Wait for Aspire dashboard (myapp-platform)"
    $deadline = (Get-Date).AddSeconds([Math]::Min($AppReadyTimeoutSec, 300))
    while ((Get-Date) -lt $deadline) {
        $ready = Invoke-KubectlQuiet -KubectlArgs @(
            'get', 'deploy', 'aspire-dashboard', '-n', 'myapp-platform',
            '-o', 'jsonpath={.status.readyReplicas}'
        )
        if ($ready -eq '1') {
            Write-Ok 'aspire-dashboard ready'
            return
        }
        Write-Host "  aspire-dashboard ready=$ready/1 ..." -ForegroundColor DarkGray
        Start-Sleep -Seconds 5
    }
    Write-Warn2 'aspire-dashboard not ready yet; OTEL may buffer until it is'
}

function Wait-PlatformDeployment {
    param(
        [Parameter(Mandatory)][string] $Name
    )
    $deadline = (Get-Date).AddSeconds([Math]::Min($AppReadyTimeoutSec, 300))
    while ((Get-Date) -lt $deadline) {
        $ready = Invoke-KubectlQuiet -KubectlArgs @(
            'get', 'deploy', $Name, '-n', 'myapp-platform',
            '-o', 'jsonpath={.status.readyReplicas}'
        )
        if ($ready -eq '1') {
            Write-Ok "$Name ready"
            return
        }
        Write-Host "  $Name ready=$ready/1 ..." -ForegroundColor DarkGray
        Start-Sleep -Seconds 5
    }
    Write-Warn2 "$Name not ready yet; metrics may be delayed"
}

function Wait-MonitoringPlatform {
    Wait-PlatformDeployment -Name 'otel-collector'
    Wait-PlatformDeployment -Name 'prometheus'
    Wait-PlatformDeployment -Name 'grafana'
}

function Start-MonitoringPortForward {
    param(
        [Parameter(Mandatory)][string] $Service,
        [Parameter(Mandatory)][int] $LocalPort,
        [Parameter(Mandatory)][int] $RemotePort,
        [string] $LogSubdir
    )

    $listening = Get-NetTCPConnection -LocalPort $LocalPort -State Listen -ErrorAction SilentlyContinue
    if ($listening) {
        Write-Ok "localhost:$LocalPort already listening ($Service port-forward may be running)"
        return $true
    }

    $svc = Invoke-KubectlQuiet -KubectlArgs @(
        'get', 'svc', $Service, '-n', 'myapp-platform', '-o', 'name'
    )
    if (-not $svc) {
        Write-Warn2 "$Service Service not found in myapp-platform; skip port-forward"
        return $false
    }

    Write-Host "  Starting kubectl port-forward svc/$Service ${LocalPort}:${RemotePort} ..." -ForegroundColor Yellow
    $logDir = Join-Path $env:TEMP $LogSubdir
    New-Item -ItemType Directory -Force -Path $logDir | Out-Null
    Start-Process -FilePath kubectl -ArgumentList @(
        'port-forward', '-n', 'myapp-platform', "svc/$Service", "${LocalPort}:${RemotePort}"
    ) -WindowStyle Hidden -RedirectStandardOutput (Join-Path $logDir 'stdout.log') -RedirectStandardError (Join-Path $logDir 'stderr.log') | Out-Null

    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 500
        $ready = Get-NetTCPConnection -LocalPort $LocalPort -State Listen -ErrorAction SilentlyContinue
        if ($ready) {
            Write-Ok "$Service reachable at http://localhost:${LocalPort}/"
            return $true
        }
    }
    Write-Warn2 "$Service port-forward started; if UI fails, check $logDir"
    return $false
}

function Start-GatewayPortForward {
    param([int] $LocalPort = 8080)

    $listening = Get-NetTCPConnection -LocalPort $LocalPort -State Listen -ErrorAction SilentlyContinue
    if ($listening) {
        Write-Ok "localhost:$LocalPort already listening (port-forward may be running)"
        return $true
    }

    Write-Host "  Starting kubectl port-forward svc/gateway ${LocalPort}:8080 ..." -ForegroundColor Yellow
    $logDir = Join-Path $env:TEMP 'myapp-gateway-portforward'
    New-Item -ItemType Directory -Force -Path $logDir | Out-Null
    $stdoutLog = Join-Path $logDir 'stdout.log'
    $stderrLog = Join-Path $logDir 'stderr.log'
    Start-Process -FilePath kubectl -ArgumentList @(
        'port-forward', '-n', 'myapp-apps', 'svc/gateway', "${LocalPort}:8080"
    ) -WindowStyle Hidden -RedirectStandardOutput $stdoutLog -RedirectStandardError $stderrLog | Out-Null

    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 500
        try {
            $response = Invoke-WebRequest -Uri "http://127.0.0.1:${LocalPort}/health" -UseBasicParsing -TimeoutSec 2
            if ($response.StatusCode -eq 200) {
                Write-Ok "Gateway reachable at http://localhost:${LocalPort}/health"
                return $true
            }
        }
        catch {
            # port-forward still starting
        }
    }

    Write-Warn2 "Port-forward started; if /health fails, wait a few seconds or check $logDir"
    return $false
}

function Start-AspireDashboardPortForward {
    param([int] $LocalPort = 18888)

    $listening = Get-NetTCPConnection -LocalPort $LocalPort -State Listen -ErrorAction SilentlyContinue
    if ($listening) {
        Write-Ok "localhost:$LocalPort already listening (Aspire dashboard port-forward may be running)"
        return $true
    }

    $svc = Invoke-KubectlQuiet -KubectlArgs @(
        'get', 'svc', 'aspire-dashboard', '-n', 'myapp-platform', '-o', 'name'
    )
    if (-not $svc) {
        Write-Warn2 'aspire-dashboard Service not found in myapp-platform; skip UI port-forward'
        return $false
    }

    Write-Host "  Starting kubectl port-forward svc/aspire-dashboard ${LocalPort}:18888 ..." -ForegroundColor Yellow
    $logDir = Join-Path $env:TEMP 'myapp-aspire-dashboard-portforward'
    New-Item -ItemType Directory -Force -Path $logDir | Out-Null
    $stdoutLog = Join-Path $logDir 'stdout.log'
    $stderrLog = Join-Path $logDir 'stderr.log'
    Start-Process -FilePath kubectl -ArgumentList @(
        'port-forward', '-n', 'myapp-platform', 'svc/aspire-dashboard', "${LocalPort}:18888"
    ) -WindowStyle Hidden -RedirectStandardOutput $stdoutLog -RedirectStandardError $stderrLog | Out-Null

    $deadline = (Get-Date).AddSeconds(15)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 500
        $ready = Get-NetTCPConnection -LocalPort $LocalPort -State Listen -ErrorAction SilentlyContinue
        if ($ready) {
            Write-Ok "Aspire dashboard reachable at http://localhost:${LocalPort}/"
            return $true
        }
    }

    Write-Warn2 "Aspire dashboard port-forward started; if UI fails, wait a few seconds or check $logDir"
    return $false
}

function Ensure-StageDevSecrets {
    $minikubeDir = Join-Path $RepoRoot 'deploy/k8s/overlays/minikube'
    $secretsPath = Join-Path $minikubeDir 'stage-dev-secrets.yaml'
    $examplePath = Join-Path $minikubeDir 'stage-dev-secrets.example.yaml'

    if (Test-Path -LiteralPath $secretsPath) {
        Write-Ok "Stage secrets present: $secretsPath"
        return $secretsPath
    }

    if (-not (Test-Path -LiteralPath $examplePath)) {
        throw "Missing secrets template: $examplePath"
    }

    Write-Host '  Generating local stage-dev-secrets.yaml (gitignored)...' -ForegroundColor Yellow

    $redisPwd = 'Redis_' + [guid]::NewGuid().ToString('N')
    $sqlPwd = 'Sql_' + [guid]::NewGuid().ToString('N')
    $jwtSecret = 'minikube-jwt-' + [guid]::NewGuid().ToString('N')
    $otlpKey = 'minikube-otlp-' + [guid]::NewGuid().ToString('N')
    $otlpHeader = "x-otlp-api-key=$otlpKey"
    $grafanaAdminPwd = 'Grafana_' + [guid]::NewGuid().ToString('N')
    $redisConn = "redis-master.myapp-platform.svc.cluster.local:6379,password=$redisPwd,defaultDatabase=0,abortConnect=false,connectRetry=5,connectTimeout=5000,syncTimeout=5000"

    function New-SqlConnectionString([string] $Database) {
        return "Server=sqlserver,1433;Database=$Database;User Id=sqladmin;Password=$sqlPwd;TrustServerCertificate=True;Encrypt=False;ConnectRetryCount=10;ConnectRetryInterval=5;"
    }

    $sqlAuth = New-SqlConnectionString 'AuthDb'
    $sqlBilling = New-SqlConnectionString 'BillingDb'
    $sqlInventory = New-SqlConnectionString 'InventoryDb'
    $sqlOrders = New-SqlConnectionString 'OrdersDb'
    $sqlPurchasing = New-SqlConnectionString 'PurchasingDb'
    $sqlSales = New-SqlConnectionString 'SalesDb'
    $sqlCrm = New-SqlConnectionString 'CrmDb'
    $sqlProjects = New-SqlConnectionString 'ProjectsDb'

    $yaml = @"
# DEV/STAGE ONLY — auto-generated for local Minikube smoke tests.
# Gitignored — do not commit. Regenerate by deleting this file and re-running deploy-minikube-stage.ps1
---
apiVersion: v1
kind: Secret
metadata:
  name: redis-secrets
  namespace: myapp-platform
type: Opaque
stringData:
  redis-password: "$redisPwd"
---
apiVersion: v1
kind: Secret
metadata:
  name: redis-secrets
  namespace: myapp-apps
type: Opaque
stringData:
  redis-password: "$redisPwd"
---
apiVersion: v1
kind: Secret
metadata:
  name: sql-secrets
  namespace: myapp-apps
type: Opaque
stringData:
  sa-password: "$sqlPwd"
  sqladmin-password: "$sqlPwd"
---
apiVersion: v1
kind: Secret
metadata:
  name: aspire-secrets
  namespace: myapp-platform
type: Opaque
stringData:
  otlp-key: "$otlpKey"
  otlp-header: "$otlpHeader"
---
apiVersion: v1
kind: Secret
metadata:
  name: grafana-secrets
  namespace: myapp-platform
type: Opaque
stringData:
  admin-password: "$grafanaAdminPwd"
---
apiVersion: v1
kind: Secret
metadata:
  name: app-secrets
  namespace: myapp-apps
type: Opaque
stringData:
  jwt-secret-key: "$jwtSecret"
  otlp-api-key: "$otlpKey"
  otlp-header: "$otlpHeader"
  redis-connection: "$redisConn"
  sql-connection-authdb: "$sqlAuth"
  sql-connection-billingdb: "$sqlBilling"
  sql-connection-inventorydb: "$sqlInventory"
  sql-connection-ordersdb: "$sqlOrders"
  sql-connection-purchasingdb: "$sqlPurchasing"
  sql-connection-salesdb: "$sqlSales"
  sql-connection-crmdb: "$sqlCrm"
  sql-connection-projectsdb: "$sqlProjects"
"@

    $utf8NoBom = New-Object System.Text.UTF8Encoding $false
    [System.IO.File]::WriteAllText($secretsPath, $yaml, $utf8NoBom)
    Write-Ok "Generated $secretsPath (not committed to git)"
    return $secretsPath
}

function Show-AccessInfo {
    param(
        [bool] $PortForwardActive = $false,
        [bool] $AspireDashboardPortForwardActive = $false,
        [bool] $GrafanaPortForwardActive = $false,
        [bool] $PrometheusPortForwardActive = $false
    )

    Write-Title 'Stage-test access'
    $ip = minikube -p $MinikubeProfile ip 2>$null
    if ($LASTEXITCODE -ne 0) { $ip = '<minikube-ip>' }

    if ($PortForwardActive) {
        Write-Host @"

  Gateway (direct — port-forward running):
    http://localhost:8080/health
    http://localhost:8080/scalar/          (unified API docs)
    http://localhost:8080/auth/api/...   (via Ocelot routes)

"@ -ForegroundColor Green
    }
    else {
        Write-Host @"

  Gateway is ClusterIP-only inside the cluster — localhost:8080 is NOT open until you port-forward:
    kubectl port-forward -n myapp-apps svc/gateway 8080:8080
    http://localhost:8080/health

  Or re-run deploy without -NoPortForward to start port-forward automatically.

"@ -ForegroundColor Yellow
    }

    if ($AspireDashboardPortForwardActive) {
        Write-Host @"

  Aspire dashboard UI (port-forward running):
    http://localhost:18888/

"@ -ForegroundColor Green
    }
    else {
        Write-Host @"

  Aspire dashboard UI:
    kubectl port-forward -n myapp-platform svc/aspire-dashboard 18888:18888
    kubectl port-forward -n myapp-platform svc/aspire-dashboard 4317:4317
    kubectl port-forward -n myapp-platform svc/aspire-dashboard 4318:4318
    http://localhost:18888/

"@ -ForegroundColor Yellow
    }

    if ($GrafanaPortForwardActive) {
        Write-Host @"

  Grafana (port-forward running):
    http://localhost:3000/
    Login: admin + password from deploy/k8s/overlays/minikube/stage-dev-secrets.yaml (grafana-secrets)

"@ -ForegroundColor Green
    }
    else {
        Write-Host @"

  Grafana:
    kubectl port-forward -n myapp-platform svc/grafana 3000:3000
    http://localhost:3000/

"@ -ForegroundColor Yellow
    }

    if ($PrometheusPortForwardActive) {
        Write-Host @"

  Prometheus (port-forward running):
    http://localhost:9090/

"@ -ForegroundColor Green
    }
    else {
        Write-Host @"

  Prometheus:
    kubectl port-forward -n myapp-platform svc/prometheus 9090:9090
    http://localhost:9090/

"@ -ForegroundColor Yellow
    }

    Write-Host @"

  Gateway via ingress (HTTPS, self-signed cert):
    1. Add to hosts file:  $ip    gateway.local
    2. In another terminal: minikube tunnel -p $MinikubeProfile
    3. Open: https://gateway.local/health

  Useful commands:
    kubectl get pods -n myapp-apps
    kubectl get pods -n myapp-platform
    dapr list -k
    minikube dashboard

  DEV secrets (local, gitignored) - deploy/k8s/overlays/minikube/stage-dev-secrets.yaml

"@ -ForegroundColor Gray
}

# --- main ---

Write-Host ''
Write-Host 'ERP Minikube stage-test deploy' -ForegroundColor Cyan
Write-Host 'NOT FOR PRODUCTION - local gitignored stage secrets' -ForegroundColor Yellow
Write-Host ''

if ($Teardown) {
    $teardownScript = Join-Path $PSScriptRoot 'teardown-minikube-stage.ps1'
    & $teardownScript -MinikubeProfile $MinikubeProfile -Force
    exit $LASTEXITCODE
}

Assert-Command minikube
Assert-Command kubectl
Assert-Command helm
Assert-Command docker

$overlay = Get-OverlayPath
$toBuild = Get-ServicesToBuild
$appDeployments = @($toBuild)

if (-not $SkipMinikubeStart) {
    Write-Title "Minikube profile '$MinikubeProfile'"
    $prevEap = $ErrorActionPreference
    $ErrorActionPreference = 'SilentlyContinue'
    $status = minikube status -p $MinikubeProfile -f '{{.Host}}' 2>$null
    $ErrorActionPreference = $prevEap
    if ($status -ne 'Running') {
        Write-Host "  Starting Minikube (memory=${MinikubeMemoryMb}MB cpus=$MinikubeCpus)..." -ForegroundColor Yellow
        minikube start -p $MinikubeProfile `
            --driver=docker `
            --memory=$MinikubeMemoryMb `
            --cpus=$MinikubeCpus `
            --kubernetes-version=stable
        if ($LASTEXITCODE -ne 0) { throw 'minikube start failed' }
    }
    else {
        Write-Ok 'Minikube already running'
    }

    minikube -p $MinikubeProfile update-context | Out-Null
}

if (-not $SkipHelm) {
    Write-Title 'Helm dependencies'
    helm repo add ingress-nginx https://kubernetes.github.io/ingress-nginx 2>$null | Out-Null
    helm repo add jetstack https://charts.jetstack.io 2>$null | Out-Null
    helm repo add dapr https://dapr.github.io/helm-charts/ 2>$null | Out-Null
    helm repo add prometheus-community https://prometheus-community.github.io/helm-charts 2>$null | Out-Null
    helm repo update | Out-Null

    Install-HelmRelease -Release 'ingress-nginx' -Chart 'ingress-nginx/ingress-nginx' -Namespace 'ingress-nginx' -Set @(
        'controller.admissionWebhooks.enabled=false'
    )

    Install-HelmRelease -Release 'cert-manager' -Chart 'jetstack/cert-manager' -Namespace 'cert-manager' -Set @(
        'crds.enabled=true'
    )

    Install-HelmRelease -Release 'dapr' -Chart 'dapr/dapr' -Namespace 'dapr-system'

    # Cluster metrics exporters scraped by deploy/k8s/base/platform/prometheus.yaml
    Install-HelmRelease -Release 'kube-state-metrics' -Chart 'prometheus-community/kube-state-metrics' -Namespace 'myapp-platform' -Set @(
        'fullnameOverride=kube-state-metrics'
    )
    Install-HelmRelease -Release 'node-exporter' -Chart 'prometheus-community/prometheus-node-exporter' -Namespace 'myapp-platform' -Set @(
        'fullnameOverride=node-exporter'
    )
    Write-Ok 'Helm releases ready'
}

if (-not $SkipBuild) {
    Build-StageImages -Names $toBuild
}

if (-not $SkipApply) {
    Write-Title 'Ensure local stage secrets'
    $secretsFile = Ensure-StageDevSecrets
    if (-not (Test-Path -LiteralPath $secretsFile)) {
        throw "Stage secrets file missing: $secretsFile"
    }

    Write-Title 'Validate kustomize overlay'
    kubectl kustomize $overlay | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "kustomize validation failed for $overlay" }
    Write-Ok "Overlay OK: $overlay"

    Write-Title 'Create namespaces'
    $namespacesFile = Join-Path $RepoRoot 'deploy/k8s/base/platform/namespaces.yaml'
    kubectl apply -f $namespacesFile
    if ($LASTEXITCODE -ne 0) { throw 'namespaces apply failed' }

    Write-Title 'Apply stage secrets and config (before Redis/SQL)'
    $configFile = Join-Path $RepoRoot 'deploy/k8s/overlays/minikube/app-config.yaml'
    kubectl apply -f $secretsFile
    if ($LASTEXITCODE -ne 0) { throw 'secrets apply failed' }
    kubectl apply -f $configFile
    if ($LASTEXITCODE -ne 0) { throw 'app-config apply failed' }

    Write-Title 'Apply platform + SQL'
    kubectl apply -k (Join-Path $RepoRoot 'deploy/k8s/base/platform')
    if ($LASTEXITCODE -ne 0) { throw 'platform apply failed' }

    # Job pod template is immutable; remove prior run so spec changes take effect.
    kubectl delete job sql-bootstrap-databases -n myapp-apps --ignore-not-found 2>$null | Out-Null
    kubectl apply -k (Join-Path $RepoRoot 'deploy/k8s/overlays/minikube/sql')
    if ($LASTEXITCODE -ne 0) { throw 'sql apply failed' }

    # Secret env vars are only injected at container start. Restart secret consumers
    # after apply so Redis auth, Aspire OTLP API key, and collector headers stay in sync.
    Write-Title 'Restart secret-backed platform workloads'
    $redisExists = Invoke-KubectlQuiet -KubectlArgs @(
        'get', 'deploy', 'redis-master', '-n', 'myapp-platform', '-o', 'name'
    )
    if ($redisExists) {
        kubectl rollout restart deployment/redis-master -n myapp-platform
        if ($LASTEXITCODE -ne 0) { throw 'redis-master restart failed' }
        kubectl rollout status deployment/redis-master -n myapp-platform --timeout=180s
        if ($LASTEXITCODE -ne 0) { throw 'redis-master not ready after restart' }
        Write-Ok 'redis-master restarted with current secrets'
    }
    foreach ($deploy in @('aspire-dashboard', 'otel-collector')) {
        $exists = Invoke-KubectlQuiet -KubectlArgs @(
            'get', 'deploy', $deploy, '-n', 'myapp-platform', '-o', 'name'
        )
        if ($exists) {
            kubectl rollout restart "deployment/$deploy" -n myapp-platform
            if ($LASTEXITCODE -ne 0) { throw "$deploy restart failed" }
            kubectl rollout status "deployment/$deploy" -n myapp-platform --timeout=180s
            if ($LASTEXITCODE -ne 0) { throw "$deploy not ready after restart" }
            Write-Ok "$deploy restarted with current aspire-secrets"
        }
    }

    if (-not $SkipWait) {
        Wait-SqlReady
    }

    Write-Title 'Apply Dapr components'
    Get-ChildItem $DaprComponentsDir -Filter '*.yaml' | ForEach-Object {
        kubectl apply -f $_.FullName
        if ($LASTEXITCODE -ne 0) { throw "Dapr component apply failed: $($_.Name)" }
    }

    Write-Title 'Apply Minikube overlay (apps + secrets + config)'
    kubectl apply -k $overlay
    if ($LASTEXITCODE -ne 0) { throw 'overlay apply failed' }

    if (-not $SkipBuild) {
        Restart-BuiltDeployments -Names $toBuild
    }

    if (-not $SkipWait) {
        Wait-BootstrapJob
        Wait-AspireDashboard
        Wait-MonitoringPlatform
        Wait-AppDeployments -Names $appDeployments
    }
}

$portForwardActive = $false
$aspireDashboardPortForwardActive = $false
$grafanaPortForwardActive = $false
$prometheusPortForwardActive = $false
if (-not $SkipApply -and -not $NoPortForward) {
    Write-Title 'Port-forwards'
    $portForwardActive = [bool](Start-GatewayPortForward)
    $aspireDashboardPortForwardActive = [bool](Start-AspireDashboardPortForward)
    $grafanaPortForwardActive = [bool](Start-MonitoringPortForward -Service 'grafana' -LocalPort 3000 -RemotePort 3000 -LogSubdir 'myapp-grafana-portforward')
    $prometheusPortForwardActive = [bool](Start-MonitoringPortForward -Service 'prometheus' -LocalPort 9090 -RemotePort 9090 -LogSubdir 'myapp-prometheus-portforward')
}

Show-AccessInfo `
    -PortForwardActive $portForwardActive `
    -AspireDashboardPortForwardActive $aspireDashboardPortForwardActive `
    -GrafanaPortForwardActive $grafanaPortForwardActive `
    -PrometheusPortForwardActive $prometheusPortForwardActive
Write-Ok 'Stage-test deploy finished'
