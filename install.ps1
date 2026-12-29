<#
.SYNOPSIS
    Compila o BudsBar e instala para o usuário atual, sem precisar de administrador.
.EXAMPLE
    .\install.ps1              # compila, instala e abre
    .\install.ps1 -Uninstall   # remove o app, o atalho, a inicialização automática e as preferências
#>
param([switch]$Uninstall)

$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'Programs\BudsBar'
$settings = Join-Path $env:LOCALAPPDATA 'BudsBar'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'BudsBar.lnk'
$exe = Join-Path $target 'BudsBar.exe'

function Stop-App {
    $running = Get-Process BudsBar -ErrorAction SilentlyContinue
    if ($running) {
        $running | Stop-Process -Force
        $running | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
    }
}

if ($Uninstall) {
    Stop-App
    Remove-ItemProperty $runKey -Name BudsBar -ErrorAction SilentlyContinue
    foreach ($path in $shortcut, $target, $settings) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
    }
    Write-Host 'BudsBar removido.'
    return
}

# O SDK pode estar no PATH ou na pasta do usuário (dotnet-install.ps1).
$dotnet = @('dotnet', (Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe')) |
    Where-Object { (Get-Command $_ -ErrorAction SilentlyContinue) -and ((& $_ --list-sdks) -match '^10\.') } |
    Select-Object -First 1
if (-not $dotnet) { throw 'SDK do .NET 10 não encontrado. Baixe em https://dotnet.microsoft.com/download/dotnet/10.0' }

# Um BudsBar aberto a partir de dist\ impediria a compilação de gravar ali.
Stop-App
$dist = Join-Path $PSScriptRoot 'dist'
if (Test-Path -LiteralPath $dist) { Remove-Item -LiteralPath $dist -Recurse -Force }
& $dotnet publish (Join-Path $PSScriptRoot 'src\BudsBar') -c Release -r win-x64 --self-contained -o $dist --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'A compilação falhou.' }

if (Test-Path -LiteralPath $target) { Remove-Item -LiteralPath $target -Recurse -Force }
Copy-Item -LiteralPath $dist -Destination $target -Recurse

$link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
$link.TargetPath = $exe
$link.Description = 'Controle dos Galaxy Buds4 Pro'
$link.Save()

# Quem já ligou "Iniciar com o Windows" passa a abrir a versão instalada, e não a pasta de compilação.
if (Get-ItemProperty $runKey -Name BudsBar -ErrorAction SilentlyContinue) {
    Set-ItemProperty $runKey -Name BudsBar -Value "`"$exe`""
}

Start-Process $exe
Write-Host "BudsBar instalado em $target. O ícone fica ao lado do relógio."
