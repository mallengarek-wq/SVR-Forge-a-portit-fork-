# Build only a developer preview; never overwrite the existing editor or game files.
[CmdletBinding()]
param([switch]$RequireCustomEditor)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root 'app/PortIT.csproj'
[xml]$xml = Get-Content -Raw $project
$version = $xml.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK first.' }
$dist = Join-Path $root "forge-build/SvR-Forge-$version-win-x64"
if (Test-Path $dist) { throw "Output already exists: $dist. Move or remove it yourself before rebuilding." }
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:DebugType=none -o $dist
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
if ($RequireCustomEditor) {
    & (Join-Path $PSScriptRoot 'check_editor_compatibility.ps1') -Folder $dist
} else {
    Write-Warning 'Experimental upstream build: NOT a replacement for the custom V18.3 editor.'
}
$bad = Get-ChildItem $dist -Recurse -File | Where-Object {
    $_.Name -like 'oo2core*' -or $_.Name -eq 'relay.local.txt' -or $_.Extension -in '.pac','.cak','.mcd','.mdl','.tex','.utoc','.ucas','.uasset','.uexp','.pak','.svrmod'
}
if ($bad) { throw "Refusing to package restricted files: $($bad.Name -join ', ')" }
Copy-Item (Join-Path $root 'LICENSE'),(Join-Path $root 'THIRD-PARTY-NOTICES.md'),(Join-Path $root 'README.md') $dist
New-Item -ItemType Directory -Force (Join-Path $dist 'docs') | Out-Null
Copy-Item (Join-Path $root 'docs/FORGE_LAYOUT.md') (Join-Path $dist 'docs')
$zip = "$dist.zip"
if (Test-Path $zip) { throw "ZIP already exists: $zip" }
Compress-Archive -Path (Join-Path $dist '*') -DestinationPath $zip -CompressionLevel Optimal
(Get-FileHash $zip -Algorithm SHA256).Hash | Set-Content "$zip.sha256"
Write-Host "Developer preview: $zip"
