param([switch]$Install, [string]$Game = $env:TML_HOME, [string]$Data = $env:TML_DATA)
. "$PSScriptRoot/sdk.ps1"
$root = Split-Path $PSScriptRoot
$name = 'SpreadziesTerrariaCompanion'
if (!$Game) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam').SteamPath
    $libraries = @(Select-String '^\s*"path"\s+"([^"]+)"' "$steam\steamapps\libraryfolders.vdf" | ForEach-Object {
        Join-Path ($_.Matches[0].Groups[1].Value.Replace('\\','\')) 'steamapps\common\tModLoader'
    } | Where-Object { Test-Path "$_\tMLMod.targets" })
    if ($libraries.Count -ne 1) { throw 'Set TML_HOME to the installed stable tModLoader directory.' }
    $Game = $libraries[0]
}
$env:TML_HOME = (Resolve-Path $Game).Path
if (!$Data) { $Data = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'My Games\Terraria\tModLoader' }
$mods = Join-Path $Data 'Mods'
function AssertClosed {
    if (Get-CimInstance Win32_Process | Where-Object {
        $_.Name -match '^(Terraria|tModLoader.*)\.exe$' -or
        ($_.Name -eq 'dotnet.exe' -and $_.CommandLine -match 'tModLoader\.dll')
    }) { throw 'Close Terraria and tModLoader before installing. No running process was stopped.' }
}
if ($Install) {
    AssertClosed
    if (!(Test-Path $mods -PathType Container)) { throw 'Set TML_DATA to the existing tModLoader profile containing Mods.' }
}
Push-Location $root
try {
    $version = (Select-String '^version = ([0-9.]+)$' "$name/build.txt").Matches[0].Groups[1].Value
    $stage = Join-Path $root ("artifacts\stage-" + [guid]::NewGuid().ToString('N'))
    New-Item -Type Directory -Path "$stage\Mods" -Force | Out-Null
    dotnet build $name -c Release "-p:CompanionStage=$stage"
    CheckExit
    $package = "$stage\Mods\$name.tmod"
    if (!(Test-Path $package)) { throw 'No staged tmod package produced.' }
    . "$PSScriptRoot/package.ps1"
    Test-Package $package $name $version
    $out = "$root\artifacts\$name-$version.tmod"
    $hash = (Get-FileHash $package).Hash
    Copy-Item -LiteralPath $package -Destination $out -Force
    if ((Get-FileHash $out).Hash -ne $hash) { throw 'Package copy failed integrity verification.' }
    "$hash  $(Split-Path $out -Leaf)" | Set-Content "$out.sha256" -Encoding ascii
    $commit = git rev-parse --verify HEAD 2>$null
    if (!$commit) { $commit = 'unborn' }
    if (git status --porcelain) { $commit += ' + local changes' }
    "$commit / $((Get-Item "$Game\tModLoader.dll").VersionInfo.ProductVersion)" | Set-Content "$out.source"
    Write-Host "$out SHA256 $hash"
    if ($Install) {
        AssertClosed
        $dest = Join-Path $mods "$name.tmod"
        if ((Test-Path $dest) -and ((Get-Item $dest).Attributes -band [IO.FileAttributes]::ReparsePoint) -and (Get-Item $dest).LinkType) { throw 'Refusing a linked package.' }
        Copy-Item -LiteralPath $out -Destination $dest -Force
        if ((Get-FileHash $dest).Hash -ne $hash) { throw 'Installed package hash mismatch.' }
        Write-Host "Installed $dest"
    }
} finally { Pop-Location }



