# 在内存中编译 Cutout.cs 并执行抠图（避免依赖可执行文件落地）
param(
    [Parameter(Mandatory=$true)][string]$Src,
    [Parameter(Mandatory=$true)][string]$Out,
    [int]$TargetH = 480
)
$ErrorActionPreference = "Stop"
try {
    $code = Get-Content -Raw (Join-Path $PSScriptRoot "Cutout.cs")
    Add-Type -TypeDefinition $code -ReferencedAssemblies System.Drawing
    [Cutout]::Process($Src, $Out, $TargetH)
    Write-Host "OK -> $Out"
} catch {
    Write-Host ("ERR: " + $_.Exception.GetType().FullName + " | " + $_.Exception.Message)
    Write-Host $_.ScriptStackTrace
    if ($_.Exception.InnerException) { Write-Host ("INNER: " + $_.Exception.InnerException.Message) }
    exit 1
}
