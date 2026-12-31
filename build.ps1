param(
  [string]$OutExe = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root "src"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe not found: $csc" }

$refs = @(
  "/r:System.dll",
  "/r:System.Core.dll",
  "/r:System.Drawing.dll",
  "/r:System.Management.dll",
  "/r:System.Web.Extensions.dll",
  "/r:System.Windows.Forms.dll"
)
$defines = @()

$winmd = $null
$kitsDir = "C:\Program Files (x86)\Windows Kits\10\UnionMetadata"
if (Test-Path -LiteralPath $kitsDir) {
  $found = Get-ChildItem -LiteralPath $kitsDir -Directory | Where-Object { $_.Name -match '^\d+\.' } | Sort-Object Name -Descending | ForEach-Object {
    Join-Path $_.FullName "Windows.winmd"
  } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
  if ($found) { $winmd = $found }
}
$rt = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll"
$sr = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll"

if ($winmd -and (Test-Path -LiteralPath $rt) -and (Test-Path -LiteralPath $sr)) {
  $defines += "/d:HAVE_WINRT"
  $refs += "/r:`"$winmd`""
  $refs += "/r:`"$rt`""
  $refs += "/r:`"$sr`""
  Write-Output "HAVE_WINRT=True ($winmd)"
} else {
  Write-Output "HAVE_WINRT=False (compiling without SMTC media metadata)"
}

if ([string]::IsNullOrEmpty($OutExe)) { $OutExe = Join-Path $root "WinHaBridge.exe" }
$srcs = @(
  (Join-Path $srcDir "WinHaBridge.cs"),
  (Join-Path $srcDir "HardwareAutoDetect.cs"),
  (Join-Path $srcDir "SystemHostBridge.cs"),
  (Join-Path $srcDir "CommandManager.cs")
)
$cmdArgs = @("/nologo", "/target:winexe", "/optimize+", "/codepage:65001", "/out:$OutExe")
$icoPath = Join-Path $root "brand\app.ico"
if (Test-Path -LiteralPath $icoPath) {
  $cmdArgs += "/win32icon:$icoPath"
  Write-Output "WIN32_ICON=$icoPath"
}
$cmdArgs += $defines + $refs + $srcs
& $csc @cmdArgs
Write-Output "CSC_EXIT=$LASTEXITCODE"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output "OUT_EXE=$OutExe ($((Get-Item -LiteralPath $OutExe).Length) bytes)"
