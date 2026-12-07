<#
.SYNOPSIS
  Runs a k6 scenario against the development stack, from inside Docker (no local k6 install needed).

.EXAMPLE
  docker compose -f docker-compose.yml -f loadtests/docker-compose.loadtest.yml up --build -d
  ./loadtests/run.ps1 login
  ./loadtests/run.ps1 webhook -Env RATE=100,DURATION=60s
  ./loadtests/run.ps1 checkout -Env VUS=25

.NOTES
  Scenarios: login | webhook | checkout | browse  (loadtests/k6/<name>.js)
  The scenario joins the compose network and talks to http://api:8080 directly.
#>
param(
    [Parameter(Mandatory = $true)][ValidateSet('login', 'webhook', 'checkout', 'browse')] [string] $Scenario,
    [string[]] $Env = @(),
    [string] $Network = 'education-platform_default'
)

$scripts = (Resolve-Path (Join-Path $PSScriptRoot 'k6')).Path
$envArgs = @('-e', 'BASE_URL=http://api:8080')
# Accepts both -Env A=1,B=2 (PowerShell array) and a single "A=1,B=2" string (as a shell passes it)
foreach ($pair in ($Env | ForEach-Object { $_ -split ',' })) { if ($pair) { $envArgs += @('-e', $pair) } }

docker run --rm -i --network $Network -v "${scripts}:/scripts:ro" @envArgs grafana/k6:0.55.0 run "/scripts/$Scenario.js"
exit $LASTEXITCODE
