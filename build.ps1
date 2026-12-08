# 一键编译 KomanichiPet（使用系统自带 .NET Framework 的 csc.exe，无需 VS / Rust）
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
$fx   = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'

if (-not (Test-Path $csc)) {
    throw "找不到 csc.exe，请确认系统已安装 .NET Framework 4.x：$csc"
}

$assets = Join-Path $root 'assets'
$src    = Join-Path $root 'source'
$exe    = Join-Path $root 'KomanichiPet.exe'

$frames = @('idle', 'blink', 'talk', 'talk_a', 'talk_b', 'surprise')
$resources = $frames | ForEach-Object { "/resource:$assets\$_.png,$_.png" }

& $csc /nologo /target:winexe /platform:anycpu /optimize+ /warn:0 `
    "/out:$exe" "/win32icon:$src\pet.ico" `
    $resources `
    "/r:$wpf\PresentationFramework.dll" "/r:$wpf\PresentationCore.dll" "/r:$wpf\WindowsBase.dll" "/r:$fx\System.Xaml.dll" `
    "$src\Pet.cs"

if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }
Write-Host "编译完成：$exe" -ForegroundColor Green