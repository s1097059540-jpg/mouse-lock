# MouseLock 构建脚本
# 用法：在仓库根目录运行  powershell -ExecutionPolicy Bypass -File .\build.ps1
# 只用系统自带的 .NET Framework 编译器，不需要安装任何东西。

$ErrorActionPreference = "Stop"

# 仓库根目录（脚本所在目录），不写死盘符
$dir = $PSScriptRoot

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    # 32 位系统回落到 Framework
    $csc = "C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path $csc)) {
    Write-Output "找不到 csc.exe，请确认已安装 .NET Framework 4.x"
    exit 1
}

$outDir = Join-Path $dir "build"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$src = Get-ChildItem (Join-Path $dir "src\*.cs") | Select-Object -ExpandProperty FullName
if (-not $src) {
    Write-Output "src 下没有找到 .cs 文件"
    exit 1
}

$args = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/out:$(Join-Path $outDir 'MouseLock.exe')",
    "/win32icon:$(Join-Path $dir 'app.ico')",
    "/resource:$(Join-Path $dir 'app.ico'),MouseLock.ico"
) + $src

& $csc $args
if ($LASTEXITCODE -ne 0) { Write-Output "BUILD FAIL"; exit 1 }
Write-Output "BUILD OK"
(Get-Item (Join-Path $outDir "MouseLock.exe")).VersionInfo | Format-List ProductName, FileVersion, FileDescription
