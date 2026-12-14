param(
    [Parameter(ParameterSetName='Local')]
    [string]$Web = (Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'spreadzies-terraria-companion-web'),
    [Parameter(Mandatory, ParameterSetName='SSH')]
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9@._-]*$')]
    [string]$WebHost,
    [Parameter(ParameterSetName='SSH')]
    [string]$TestOrigin = 'https://dev.terraria-companion.spreadzies.click'
)
. "$PSScriptRoot/sdk.ps1"
& "$PSScriptRoot/test.ps1"
& "$PSScriptRoot/build.ps1"

$env:MOD_REPO = Split-Path $PSScriptRoot
if ($WebHost) {
    if ($PSVersionTable.PSVersion -lt [version]'7.4') { throw 'Use PowerShell 7.4 or later for binary SSH transfers.' }
    $stage = New-TemporaryFile
    $scratch = Join-Path ([IO.Path]::GetTempPath()) ('terraria-web-test-' + [guid]::NewGuid().ToString('N'))
    $Web = (New-Item -ItemType Directory -Path $scratch).FullName
}
$originalPath = $env:PATH
$originalOrigin = $env:TEST_ORIGIN
try {
    if ($WebHost) {
        # Export build inputs only. The working checkout and its Git state stay on Ubuntu.
        $export = 'cd ~/code/spreadzies-terraria-companion-web && tar -czf - .core/src/spreadzies_core/static/css/base/tokens.css .core/src/spreadzies_core/static/js/theme.js .core/src/spreadzies_core/static/js/theme-preference.js src scripts templates protocol tests package.json package-lock.json requirements.txt eslint.config.mjs playwright.config.mjs tsconfig.json'
        ssh -o BatchMode=yes $WebHost $export > $stage.FullName
        CheckExit
        tar -xzf $stage.FullName -C $Web
        CheckExit
        python -m venv "$Web/.venv"
        CheckExit
        $env:PATH = "$Web/.venv/Scripts;$env:PATH"
        python -m pip install --quiet -r "$Web/requirements.txt"
        CheckExit
        $env:TEST_ORIGIN = $null
    }
    Push-Location $Web
    try {
        npm ci
        CheckExit
        npm run verify
        CheckExit
        $env:TEST_ORIGIN = if ($WebHost) { $TestOrigin } else { $originalOrigin }
        npm run integration
        CheckExit
    } finally { Pop-Location }
} finally {
    $env:PATH = $originalPath
    $env:TEST_ORIGIN = $originalOrigin
    if ($WebHost) {
        Remove-Item -LiteralPath $stage.FullName
        $resolved = (Resolve-Path -LiteralPath $scratch).Path
        if ([IO.Path]::GetDirectoryName($resolved) -eq ([IO.Path]::GetTempPath()).TrimEnd('\') -and
            [IO.Path]::GetFileName($resolved) -match '^terraria-web-test-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
