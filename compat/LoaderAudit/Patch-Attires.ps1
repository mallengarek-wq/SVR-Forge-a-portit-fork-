param(
    [string]$GamePath = '',
    [switch]$Restore,
    [switch]$NonInteractive
)
$ErrorActionPreference = 'Stop'
$originalHash = 'f01328afd9ce467a153623ee736f2f0f21612c0a22e3a9ce6b2aceaa830eef06'
$patchedHash = '3f8610005b1468b46285a37f114325c157a50605143778cf70495dc9aa4f5d3a'
function Get-Sha([string]$path) {
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}
$temp = $null
try {
    if (Get-Process -Name 'svr2011' -ErrorAction SilentlyContinue) {
        throw 'Feche o WWE SVR 2011 antes de continuar.'
    }
    if ([string]::IsNullOrWhiteSpace($GamePath)) {
        $GamePath = 'E:\SteamLibrary\steamapps\common\WWE SVR 2011'
        if (-not (Test-Path -LiteralPath (Join-Path $GamePath 'svr2011.exe') -PathType Leaf)) {
            $GamePath = 'E:\SteamLibrary\steamapps\common\WWE 2011'
        }
        if (-not (Test-Path -LiteralPath (Join-Path $GamePath 'svr2011.exe') -PathType Leaf)) {
            if ($NonInteractive) { throw 'Pasta do jogo nao encontrada.' }
            $GamePath = (Read-Host 'Caminho da pasta que contem svr2011.exe').Trim('"')
        }
    }
    $GamePath = [IO.Path]::GetFullPath($GamePath)
    $exe = Join-Path $GamePath 'svr2011.exe'
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Executavel ausente: $exe" }
    $current = Get-Sha $exe
    if ($current -ne $originalHash -and $current -ne $patchedHash) {
        throw "Executavel diferente do build oficial 2.2.6. Nada alterado. SHA-256: $current"
    }
    if (($Restore -and $current -eq $originalHash) -or ((-not $Restore) -and $current -eq $patchedHash)) {
        Write-Host 'O executavel ja esta no estado solicitado.'
        exit 0
    }
    $dir = Join-Path $GamePath 'ForgeBackup_Attires'
    $originalBackup = Join-Path $dir 'svr2011-v2.2.6-original.exe'
    $guid = [Guid]::NewGuid().ToString('N')
    $temp = Join-Path $GamePath ('.forge-attires-' + $guid + '.tmp')
    if ($Restore) {
        if (-not (Test-Path -LiteralPath $originalBackup -PathType Leaf)) { throw 'Backup original nao encontrado.' }
        if ((Get-Sha $originalBackup) -ne $originalHash) { throw 'Backup original invalido.' }
        [IO.File]::Copy($originalBackup, $temp, $false)
        $targetHash = $originalHash
    } else {
        [byte[]]$bytes = [IO.File]::ReadAllBytes($exe)
        if ($bytes.Length -ne 87720448) { throw 'Tamanho do executavel inesperado.' }
        $offsets = @(0x48200CE, 0x48203C0, 0x48457CD)
        foreach ($offset in $offsets) {
            if ($bytes[$offset] -ne 2) { throw "Instrucao original diferente em $offset." }
            $bytes[$offset] = 1
        }
        [IO.File]::WriteAllBytes($temp, $bytes)
        $targetHash = $patchedHash
    }
    if ((Get-Sha $temp) -ne $targetHash) { throw 'Verificacao do novo executavel falhou.' }
    if ((Get-Sha $exe) -ne $current) { throw 'O executavel foi alterado durante a operacao. Feche o launcher.' }
    if (Get-Process -Name 'svr2011' -ErrorAction SilentlyContinue) { throw 'O jogo foi aberto durante a operacao.' }
    [IO.Directory]::CreateDirectory($dir) | Out-Null
    if ($Restore) {
        $backup = Join-Path $dir ('svr2011-antes-da-restauracao-' + $guid + '.exe')
    } elseif (Test-Path -LiteralPath $originalBackup) {
        if ((Get-Sha $originalBackup) -ne $originalHash) { throw 'Backup original existente nao confere; nenhum arquivo substituido.' }
        $backup = Join-Path $dir ('svr2011-antes-do-patch-' + $guid + '.exe')
    } else {
        $backup = $originalBackup
    }
    [IO.File]::Replace($temp, $exe, $backup, $true)
    if ((Get-Sha $exe) -ne $targetHash -or (Get-Sha $backup) -ne $current) {
        throw "Verificacao final falhou. Backup: $backup"
    }
    if ($Restore) { Write-Host 'EXECUTAVEL ORIGINAL RESTAURADO.' -ForegroundColor Green }
    else { Write-Host 'CORRECAO DE ATTIRES APLICADA E VERIFICADA: 3 bytes.' -ForegroundColor Green }
    Write-Host "Backup: $backup"
    Write-Host 'Nenhum save, roster, PAC ou mod foi alterado.'
    exit 0
} catch {
    Write-Host ('OPERACAO INTERROMPIDA: ' + $_.Exception.Message) -ForegroundColor Red
    exit 1
} finally {
    if ($temp -and (Test-Path -LiteralPath $temp -PathType Leaf)) {
        Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue
    }
}
