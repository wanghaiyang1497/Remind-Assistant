# 编译脚本：用 Windows 自带的 .NET Framework 编译器生成单文件 exe（无需安装任何 SDK）
# 用法：powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path $csc)) { $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (!(Test-Path $csc)) { Write-Host "找不到 csc.exe" -ForegroundColor Red; exit 1 }

$sources = Get-ChildItem -Path (Join-Path $root "src") -Filter *.cs | ForEach-Object { $_.FullName }
New-Item -ItemType Directory -Force (Join-Path $root "dist") | Out-Null

$outExe = Join-Path $root "dist\RemindAssistant.exe"
$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/codepage:65001",
    "/out:$outExe",
    "/win32icon:$root\assets\app.ico",
    "/r:System.dll",
    "/r:System.Drawing.dll",
    "/r:System.Windows.Forms.dll",
    "/r:System.Web.Extensions.dll",
    "/resource:$root\assets\pet_idle.png,pet_idle.png",
    "/resource:$root\assets\pet_alert.png,pet_alert.png",
    "/resource:$root\assets\pet_bg.png,pet_bg.png",
    "/resource:$root\assets\pet_sittype2.png,pet_sittype2.png",
    "/resource:$root\assets\pet_sitthink2.png,pet_sitthink2.png",
    "/resource:$root\assets\pet_drink1.png,pet_drink1.png",
    "/resource:$root\assets\pet_stand1.png,pet_stand1.png",
    "/resource:$root\assets\pet_eye1.png,pet_eye1.png",
    "/resource:$root\assets\pet_eye2.png,pet_eye2.png"
) + $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    Write-Host "编译失败" -ForegroundColor Red
    exit 1
}

Write-Host "编译成功" -ForegroundColor Green
Get-Item $outExe | Select-Object FullName, Length
