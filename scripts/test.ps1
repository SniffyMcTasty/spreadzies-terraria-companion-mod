. "$PSScriptRoot/sdk.ps1"
Push-Location (Split-Path $PSScriptRoot)
try {
    New-Item -ItemType Directory -Force artifacts | Out-Null
    dotnet run --project verify -- artifacts/samples.json
    CheckExit
    $python = if (Test-Path .venv/Scripts/python.exe) { '.venv/Scripts/python.exe' } else { 'python' }
    & $python scripts/contract.py
    CheckExit
} finally { Pop-Location }

