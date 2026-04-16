$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $repoRoot '.dotnet\dotnet.exe'
$apiProject = Join-Path $repoRoot 'src\WorkTracker.Api\WorkTracker.Api.csproj'
$apiProjectRelative = 'src\WorkTracker.Api\WorkTracker.Api.csproj'
$clientExe = Join-Path $PSScriptRoot 'WorkTracker.Client.exe'

if (-not (Test-Path -LiteralPath $dotnet)) {
    throw "No se encontro .dotnet\dotnet.exe en el repositorio."
}

if (-not (Test-Path -LiteralPath $apiProject)) {
    throw "No se encontro el proyecto de la API."
}

if (-not (Test-Path -LiteralPath $clientExe)) {
    throw "No se encontro WorkTracker.Client.exe en dist."
}

$env:DOTNET_CLI_HOME = $repoRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:NUGET_PACKAGES = Join-Path $repoRoot '.nuget\packages'

$apiProcess = Start-Process -FilePath $dotnet `
    -ArgumentList @('run', '--project', $apiProjectRelative, '--no-build') `
    -WorkingDirectory $repoRoot `
    -PassThru

try {
    $ready = $false
    for ($i = 0; $i -lt 30; $i++) {
        try {
            Invoke-RestMethod -Uri 'http://localhost:5000/' -Method Get -TimeoutSec 2 | Out-Null
            $ready = $true
            break
        }
        catch {
            Start-Sleep -Milliseconds 500
        }
    }

    if (-not $ready) {
        throw 'La API no inicio a tiempo en http://localhost:5000.'
    }

    $clientProcess = Start-Process -FilePath $clientExe -WorkingDirectory $PSScriptRoot -PassThru
    $clientProcess.WaitForExit()
}
finally {
    if ($apiProcess -and -not $apiProcess.HasExited) {
        Stop-Process -Id $apiProcess.Id -Force
    }
}
