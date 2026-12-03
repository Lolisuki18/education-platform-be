<#
.SYNOPSIS
  Generates a typed API client from the committed OpenAPI contract (no running server needed).

.EXAMPLE
  ./scripts/generate-api-client.ps1 -Version v2 -Output ../frontend/src/api/education-platform.d.ts

.NOTES
  The contract is EducationPlatform/tests/IntegrationTests/Contracts/openapi.<version>.json. It is checked by the
  integration tests, so a client generated from it always matches the API that was tested.
  Needs Node.js; the generator (openapi-typescript) is downloaded by npx on first use.
  For Flutter/Dart, point `openapi-generator-cli generate -g dart-dio -i <that file>` at the same contract.
#>
param(
    [ValidateSet('v1', 'v2')] [string] $Version = 'v2',
    [string] $Output = "./api-client/education-platform.$Version.d.ts"
)

$contract = Join-Path $PSScriptRoot "../EducationPlatform/tests/IntegrationTests/Contracts/openapi.$Version.json"
if (-not (Test-Path $contract)) { throw "Contract not found: $contract" }

npx --yes openapi-typescript $contract -o $Output
if ($LASTEXITCODE -ne 0) { throw "openapi-typescript failed" }
Write-Host "Client written to $Output"
