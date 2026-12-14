param([string]$Origin='http://127.0.0.1:5173',[int]$Port=18765)
. "$PSScriptRoot/sdk.ps1"
Push-Location (Split-Path $PSScriptRoot)
try { dotnet run --project verify -- serve $Origin $Port; CheckExit } finally { Pop-Location }
