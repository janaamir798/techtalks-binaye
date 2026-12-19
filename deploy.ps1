# Builds Binaye and deploys it to Azure App Service.
# Before the first use: az login
# Usage:  .\deploy.ps1 -ResourceGroup <group> -AppName <app>
#         .\deploy.ps1 -BuildOnly      (only creates the package, nothing is uploaded)
param(
    [string]$ResourceGroup,
    [string]$AppName,
    [switch]$BuildOnly
)
$ErrorActionPreference = 'Stop'
if (-not $BuildOnly -and (-not $ResourceGroup -or -not $AppName)) { throw 'Give -ResourceGroup and -AppName, or use -BuildOnly.' }

# Native programs do not stop a PowerShell script when they fail, so check after each one.
function Assert-Success([string]$Step) { if ($LASTEXITCODE -ne 0) { throw "$Step failed." } }

$output = Join-Path $PSScriptRoot 'publish'
$zip = Join-Path $PSScriptRoot 'publish.zip'
if (Test-Path $output) { Remove-Item $output -Recurse -Force }
if (Test-Path $zip) { Remove-Item $zip -Force }

Write-Host '1/4 Building the React app...'
Push-Location (Join-Path $PSScriptRoot 'frontend')
try {
    npm ci --no-fund --no-audit; Assert-Success 'npm ci'
    npm run build; Assert-Success 'The React build'
} finally { Pop-Location }

Write-Host '2/4 Publishing the API...'
dotnet publish (Join-Path $PSScriptRoot 'backend\Binaye.Api') -c Release -o $output --nologo; Assert-Success 'dotnet publish'

Write-Host '3/4 Packing both together (the React app goes into wwwroot)...'
Copy-Item (Join-Path $PSScriptRoot 'frontend\dist') (Join-Path $output 'wwwroot') -Recurse
# Development settings and local receipt photos never leave this computer.
Remove-Item (Join-Path $output 'appsettings.Development.json') -ErrorAction SilentlyContinue
# tar writes "/" in paths. Compress-Archive of Windows PowerShell 5.1 writes "\", which breaks on Linux.
tar.exe -a -c -f $zip -C $output *; Assert-Success 'Creating the zip file'

if ($BuildOnly) { Write-Host "Package ready: $zip"; return }

Write-Host '4/4 Uploading to Azure...'
az webapp deploy --resource-group $ResourceGroup --name $AppName --src-path $zip --type zip; Assert-Success 'The upload'
Write-Host "Done: https://$AppName.azurewebsites.net"
