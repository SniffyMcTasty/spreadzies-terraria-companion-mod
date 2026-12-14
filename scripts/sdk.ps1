$ErrorActionPreference = 'Stop'
$localSdk = if ($env:LOCALAPPDATA) { Join-Path $env:LOCALAPPDATA 'Spreadzies\sdk' }
if (Test-Path "$localSdk\dotnet.exe") {
    $env:DOTNET_ROOT = $localSdk
    $env:PATH = "$localSdk;$env:PATH"
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
function CheckExit { if ($LASTEXITCODE) { throw "Command failed ($LASTEXITCODE)" } }

